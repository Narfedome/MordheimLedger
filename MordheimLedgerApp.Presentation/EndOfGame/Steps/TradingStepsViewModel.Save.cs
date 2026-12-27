using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Écritures du groupe Commerce à Terminer : les décisions et l'Historique ici, l'écriture dans les services de
/// Core.</summary>
public sealed partial class TradingStepsViewModel
{
    /// <summary>Objets rares payés (ils entrent dans la réserve avec ReserveSaveStep), puis personnages recrutés, avec leur
    /// partenaire de duo.</summary>
    private Task ApplyRareItemSearchAsync(List<string> sentences)
    {
        var itemCosts = new List<int>();
        foreach (var entry in RareItemSearchEntries.Where(e => e.IsPurchased))
        {
            itemCosts.Add(entry.EffectiveCost!.Value);
            sentences.Add(string.Format(Loc["HistoryRareItemFoundSentence"], entry.HeroName, entry.SelectedItemDisplayName));
        }

        var paymentLines = AlternativePaymentLines();
        var recruitments = RareItemSearchEntries.Where(e => e.IsRecruited).Select(entry => Recruit(entry, paymentLines, sentences)).ToList();
        return _trading.ApplyRareItemSearchAsync(Warband, itemCosts, recruitments, _catalog.Equipment);
    }

    /// <summary>Chaque Grimoire dont le sort est tiré l'apprend à son guerrier, ou en baisse la difficulté.</summary>
    private async Task ApplyTomeOfMagicAsync(List<string> sentences)
    {
        foreach (var entry in UsedTomes.ToList())
        {
            if (entry.IsNobody)
            {
                sentences.Add(Loc["HistoryTomeUnusedSentence"]);
                continue;
            }
            if (entry is not { SelectedUser: { } user, SelectedList: { } list, ResolvedSpell: { } spell }) continue;

            var outcome = entry.IsArcaneLore
                ? await _spells.LearnSchoolAsync(user.Warrior, list.School, spell)
                : await _spells.LearnAsync(user.Warrior, spell);
            var sentence = outcome == SpellLearningOutcome.DifficultyReduced ? "HistoryTomeDuplicateSentence"
                : entry.IsArcaneLore ? "HistoryTomeLesserMagicSentence"
                : "HistoryTomeSpellSentence";
            sentences.Add(string.Format(Loc[sentence], user.Name, spell.Name));
        }
    }

    /// <summary>Les achats sont débités au plein tarif par leurs propres étapes : l'économie est rendue ensuite.</summary>
    private Task ApplyHaggleSavingsAsync(SaveContext context)
    {
        foreach (var (item, saved) in context.HaggleSavings)
        {
            Warband.Treasury += saved;
            context.Sentences.Add(string.Format(Loc["HistoryHaggleSentence"], saved, item));
        }
        return Task.CompletedTask;
    }

    private PersonaRecruitment Recruit(RareItemSearchEntry entry, Dictionary<RareItemSearchEntry, ReserveLine> paymentLines, List<string> sentences)
    {
        var persona = entry.SelectedCharacter!;
        if (entry.HasWyrdstoneCost)
        {
            sentences.Add(string.Format(Loc["HistoryDramatisPersonaRecruitedWyrdstoneSentence"], entry.HeroName, persona.Name));
            return new PersonaRecruitment(persona, PersonaPayment.Wyrdstone, entry.EffectiveWyrdstoneCostForShards);
        }
        if (!entry.HasHireCost)
        {
            sentences.Add(string.Format(Loc["HistoryDramatisPersonaRecruitedSentence"], entry.HeroName, persona.Name));
            return new PersonaRecruitment(persona, PersonaPayment.None, 0);
        }
        if (paymentLines.TryGetValue(entry, out var payment))
        {
            // L'objet remis quitte la réserve avec ReserveSaveStep.
            sentences.Add(string.Format(Loc["HistoryDramatisPersonaRecruitedWithItemSentence"], entry.HeroName, persona.Name, payment.Item.Name));
            return new PersonaRecruitment(persona, PersonaPayment.None, 0);
        }

        // Or, y compris si l'objet promis est déjà cédé à un autre personnage. Un duo se paie une seule fois.
        var cost = persona.HireCost!.Value;
        sentences.Add(persona.PairedWithDramatisPersona is { } partner
            ? string.Format(Loc["HistoryDramatisPersonaPairRecruitedGoldSentence"], entry.HeroName, persona.Name, partner.Name, cost)
            : string.Format(Loc["HistoryDramatisPersonaRecruitedGoldSentence"], entry.HeroName, persona.Name, cost));
        return new PersonaRecruitment(persona, PersonaPayment.Gold, cost);
    }
}

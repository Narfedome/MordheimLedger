using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;

/// <summary>Écriture de la progression d'un guerrier à Terminer (XP de la bataille, progressions, promotion), partie de
/// l'étape WarriorOutcomes : le groupe Blessures l'appelle pour chaque guerrier juste avant ses Blessures, ce qui garde
/// l'ordre des phrases d'Historique (XP, progressions, blessures). Ce qu'AdvanceDraftProjection projette dans le
/// brouillon, écrit par AdvancementService (Core, testé).</summary>
public sealed class AdvanceWriter(IAdvancementService advancement, IWarbandService warbands, ILocalizer loc)
{
    /// <summary>Renvoie vrai si le guerrier a changé. <paramref name="promotedRowFor"/> donne la ligne d'un Héros promu
    /// (XP et paliers d'Exploration, écrits avec sa promotion : il n'existe en base qu'à partir de là).</summary>
    public async Task<bool> ApplyAsync(WarriorOutcomeRow row, SaveContext context,
        Func<AdvanceRollEntry, Warrior, WarriorOutcomeRow?> promotedRowFor)
    {
        var warrior = row.Warrior;
        var sentences = context.Sentences;
        var changed = false;

        // Un guerrier mort cette bataille ne gagne plus rien : XP ou jets saisis avant qu'un retour à l'étape Blessure ne
        // le fasse mourir sont ignorés.
        if (row.ExperienceGained != 0 && !row.IsDead)
        {
            warrior.Experience += row.ExperienceGained;
            sentences.Add(string.Format(loc["HistoryXpSentence"], warrior.Name, row.ExperienceGained));
            changed = true;
        }

        // Un résultat déjà résolu, sur le guerrier, le promu ou le reste du groupe ; sauvegardé par l'appelant.
        async Task ApplyResolvedAdvanceAsync(Warrior target, AdvanceRollEntry advance)
        {
            sentences.Add(string.Format(loc["HistoryAdvanceSentence"], target.Name, AdvanceText(advance)));
            await advancement.ApplyAdvanceAsync(target, ToAdvanceResult(advance));
        }

        // Paliers de la bataille, puis ceux de l'XP d'Exploration : même application une fois les jets faits.
        foreach (var advance in row.IsDead ? [] : row.AdvanceRolls.Concat(row.ExplorationAdvanceRolls))
        {
            if (!advance.IsResolved) continue;

            // « Ce gars est doué » (10-12) : XP de la partie, copie de l'équipement du groupe, jet immédiat du Héros, modèle
            // retiré du groupe et jet du reste du groupe (AdvancementService) ; l'XP d'Exploration du promu et les paliers
            // qu'elle lui fait franchir, ici.
            if (advance.IsConstitutedPromotion)
            {
                var promoted = advance.PromotedWarriorPreview;
                var heroRoll = advance.NestedHeroRoll;
                var remainderRoll = advance.NestedHenchmanRoll;
                var promotedRow = promotedRowFor(advance, promoted);
                await advancement.PromoteHenchmanAsync(warrior, promoted, ToAdvanceResult(heroRoll),
                    remainderRoll is null ? null : ToAdvanceResult(remainderRoll),
                    promotedRow?.DistributedExplorationExperience ?? 0, context.FinalDraft.ConsumedCopies);
                sentences.Add(string.Format(loc["HistoryPromotionSentence"], warrior.Name, promoted.Name));
                sentences.Add(string.Format(loc["HistoryAdvanceSentence"], promoted.Name, AdvanceText(heroRoll)));
                if (remainderRoll is not null)
                    sentences.Add(string.Format(loc["HistoryAdvanceSentence"], warrior.Name, AdvanceText(remainderRoll)));
                if (promotedRow is not null && promotedRow.HasExplorationMilestone)
                {
                    foreach (var explorationAdvance in promotedRow.ExplorationAdvanceRolls.Where(a => a.IsResolved))
                        await ApplyResolvedAdvanceAsync(promoted, explorationAdvance);
                    await warbands.SaveWarriorAsync(promoted);
                }
                changed = true;
                continue;
            }

            await ApplyResolvedAdvanceAsync(warrior, advance);
            if (advance.ResolvedField is not null) changed = true;
            // Première progression du nouveau chef faite (sort au choix ou jet) : l'option disparaît (1.6).
            if (warrior.HasPendingSuccessorSpell)
            {
                warrior.HasPendingSuccessorSpell = false;
                changed = true;
            }
        }

        return changed;
    }

    private static AdvanceResult ToAdvanceResult(AdvanceRollEntry advance) =>
        new(advance.SelectedSkills.ToList(), advance.HasSpellSelected ? advance.SelectedSpell : null, advance.ResolvedField);

    /// <summary>Résultat d'un jet pour l'Historique (compétence, sort, caractéristique +1, sinon texte de la table).</summary>
    private string AdvanceText(AdvanceRollEntry advance) =>
        advance.SelectedSkills.Count > 0 ? string.Format(loc["EndOfGameAdvanceSkillResultText"], advance.SelectedSkillsText)
        : advance.HasSpellSelected ? string.Format(loc["EndOfGameAdvanceSpellResultText"], advance.SelectedSpell!.Name)
        : advance.ResolvedField is not null ? $"{advance.ResolvedFieldLabel} +1"
        : advance.ResultText;
}

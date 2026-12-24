using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Écritures de Terminer. Aucune ne touche la réserve : ce qu'elle gagne ou perd est dans le brouillon final, écrit une
/// seule fois par ReserveSaveStep. Les coûts viennent de l'aperçu (<see cref="SaveContext.Recruitment"/>), pour débiter
/// exactement ce que l'assistant a affiché.</summary>
public sealed partial class RecruitmentStepsViewModel
{
    public override IEnumerable<SaveStep> SaveSteps =>
    [
        new(SaveStepName.AvailableVeterans, SaveAvailableVeteransAsync),
        new(SaveStepName.Dismissals, SaveDismissalsAsync),
        new(SaveStepName.Recruitment, SaveHeroesAsync),
        new(SaveStepName.HenchmanRecruitment, SaveHenchmenAsync),
    ];

    /// <summary>À figer avant la première écriture : elles changent l'Expérience des groupes et l'équipement des renvoyés, dont le
    /// coût des recrues dépend.</summary>
    public RecruitmentDecisions CurrentDecisions() => new(
        PlanTopUps().Select(plan => new HenchmanTopUpDecision(plan.Key, BreakdownOf(plan.Key, plan.Value).Total)).ToList(), ServedReservePicks());

    /// <summary>Le jet ne sert qu'à cette séquence (livre p. 144) : il n'en reste qu'une phrase d'Historique.</summary>
    private Task SaveAvailableVeteransAsync(SaveContext context)
    {
        if (int.TryParse(VeteranExperienceRoll, out var pool))
            context.Sentences.Add(string.Format(Loc["HistoryAvailableVeteransSentence"], pool));
        return Task.CompletedTask;
    }

    private async Task SaveDismissalsAsync(SaveContext context)
    {
        foreach (var row in _rows.Where(r => r.EffectiveDismissCount > 0))
        {
            // Le service ramène le nombre à l'effectif réel : une promotion vient peut-être d'en retirer une figurine.
            if (!await _rosterChanges.DismissAsync(row.Warrior, row.EffectiveDismissCount)) continue;
            context.Sentences.Add(row.EffectiveDismissCount < row.SurvivingHeadCount
                ? string.Format(Loc["HistoryWarriorPartlyDismissedSentence"], row.Name, row.EffectiveDismissCount, row.SurvivingHeadCount)
                : string.Format(Loc["HistoryWarriorDismissedSentence"], row.Name));
        }
    }

    private async Task SaveHeroesAsync(SaveContext context)
    {
        var totalCost = 0;
        foreach (var hero in RecruitedHeroes)
        {
            await RecruitAsync(hero, hero.Name, headCount: 1, context);
            totalCost += hero.Row.Cost + OutfitCost(hero, context.Recruitment.ServedReservePicks);
        }

        await _rosterChanges.AdjustTreasuryAsync(Warband, -totalCost);
    }

    private async Task SaveHenchmenAsync(SaveContext context)
    {
        var totalCost = 0;
        foreach (var (topUp, cost) in context.Recruitment.TopUps)
        {
            // Les recrues portent l'équipement du groupe, dont les quantités valent pour une figurine : seul l'effectif change.
            await _rosterChanges.TopUpAsync(topUp.Row.Warrior, topUp.AddCount);
            totalCost += cost;
            context.Sentences.Add(string.Format(Loc["HistoryHenchmanTopUpSentence"], topUp.AddCount, topUp.Row.Warrior.Name));
        }

        foreach (var group in NewHenchmanGroups)
        {
            await RecruitAsync(group, group.Name, group.Count, context);
            totalCost += GroupCost(group, context.Recruitment.ServedReservePicks);
        }

        await _rosterChanges.AdjustTreasuryAsync(Warband, -totalCost);
    }

    /// <summary>Équipement enregistré pour une figurine : « Épée x1 » pour un groupe de trois.</summary>
    private async Task RecruitAsync(RecruitSlot recruit, string typedName, int headCount, SaveContext context)
    {
        var archetype = recruit.Row.Archetype;
        var name = typedName.Trim();
        await _rosterChanges.RecruitAsync(Warband.Id, new RecruitDraft(archetype, name, headCount,
            recruit.Equipment.Select(p => (p.Item, p.MaterialRule)).ToList(), recruit.Mutations.ToList()));
        context.Sentences.Add(string.Format(Loc["HistoryRecruitedSentence"], name, archetype.Name));
    }
}

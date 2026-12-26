using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Guerriers que le recrutement change ou crée, au stade AfterRecruitment et dans l'ordre des écritures de Terminer : les
/// étapes d'avant (Vente, Nouveau chef) lisent un stade antérieur, où un renvoi n'est pas encore déduit de l'effectif.</summary>
public sealed partial class RecruitmentStepsViewModel
{
    private void ContributeWarriors(WarbandDraft draft)
    {
        foreach (var row in _rows.Where(r => r.EffectiveDismissCount > 0))
            draft.UpdateWarrior(row.Warrior.Id, w => Dismiss(w, row.EffectiveDismissCount));

        if (NewLeader is { } leader) Lead(draft, DraftIdOf(leader), _roster.ActiveWarriors.Select(w => w.Id));

        var created = 0;
        int? rehiredLeaderId = null;
        foreach (var hero in RecruitedHeroes)
        {
            var id = CreatedWarriorDraftIds.Recruit(created++);
            draft.Warriors.Add(Projected(hero, hero.Name, headCount: 1, id));
            if (hero.Row.Archetype.IsLeader) rehiredLeaderId = id;
        }
        foreach (var topUp in LivingHenchmanTopUps)
            draft.UpdateWarrior(topUp.Row.Warrior.Id, w => w with { HeadCount = w.HeadCount + topUp.AddCount });
        foreach (var group in NewHenchmanGroups)
            draft.Warriors.Add(Projected(group, group.Name, group.Count, CreatedWarriorDraftIds.Recruit(created++)));

        // Le dernier chef recruté garde la tête (LeaderSuccessionRules.RehiredLeaderToKeep).
        if (rehiredLeaderId is { } rehired && LivingLeaders(draft) > 1) Lead(draft, rehired, draft.Warriors.Select(w => w.WarriorId).ToList());
    }

    private int LivingLeaders(WarbandDraft draft) => draft.Warriors.Count(w => w.IsLeader
        && w.Status is not (WarriorStatus.Dead or WarriorStatus.Retired)
        && !IsDeadOnItsRow(w));

    /// <summary>Une mort décidée après les Blessures (Fosse, duel) n'entre dans le brouillon qu'au stade Final : elle se lit sur la
    /// ligne du guerrier, engagé ou promu de la partie.</summary>
    private bool IsDeadOnItsRow(WarriorDraft warrior) => _rows.Any(r => r.IsDead && r.Warrior.Id == warrior.WarriorId)
        || _roster.PromotedHeroRows.Any(r => r.IsDead && _roster.PromotedDraftIdOf(r) == warrior.WarriorId);

    /// <summary>Comme RosterChangeService.DismissAsync : le nombre est ramené à l'effectif du brouillon, dont une promotion a pu retirer
    /// une figurine.</summary>
    private static WarriorDraft Dismiss(WarriorDraft warrior, int count)
    {
        var dismissed = Math.Min(count, warrior.HeadCount);
        if (dismissed <= 0) return warrior;
        return dismissed == warrior.HeadCount
            ? warrior with { Status = WarriorStatus.Retired, Equipment = [] }
            : warrior with { HeadCount = warrior.HeadCount - dismissed };
    }

    /// <summary>Le nouveau chef gagne la règle Chef, les autres guerriers la perdent.</summary>
    private static void Lead(WarbandDraft draft, int leaderId, IEnumerable<int> others)
    {
        foreach (var id in others) draft.UpdateWarrior(id, w => w with { IsLeader = false });
        draft.UpdateWarrior(leaderId, w => w with { IsLeader = true });
    }

    /// <summary>Un promu de la partie n'a pas encore d'Id en base.</summary>
    private int DraftIdOf(Warrior warrior) =>
        _roster.PromotedHeroRows.FirstOrDefault(r => ReferenceEquals(r.Warrior, warrior)) is { } promoted
            ? _roster.PromotedDraftIdOf(promoted)
            : warrior.Id;

    /// <summary>La recrue telle que Terminer la crée, avec l'équipement que Réallouer lui laisse : un exemplaire par figurine.</summary>
    private static WarriorDraft Projected(RecruitSlot recruit, string typedName, int headCount, int draftId) =>
        WarriorDraft.From(recruit.Row.Archetype.ToWarrior(typedName.Trim())) with
        {
            WarriorId = draftId,
            HeadCount = headCount,
            Equipment = recruit.Equipment.Select(p => (p.Item.Id, p.MaterialRule?.Id, 1)).ToList(),
        };
}

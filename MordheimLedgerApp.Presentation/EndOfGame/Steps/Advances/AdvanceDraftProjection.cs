using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;

/// <summary>Ce qu'un jet de Progression résolu change d'un guerrier dans le brouillon, comme
/// AdvancementService.ApplyAdvanceAsync l'écrit : compétences choisies, sort tiré, caractéristique +1.</summary>
public static class AdvanceDraftProjection
{
    public static WarriorDraft Apply(WarriorDraft warrior, AdvanceRollEntry advance)
    {
        var skillIds = warrior.SkillIds.Concat(advance.SelectedSkills.Select(s => s.Id)).ToList();
        var profile = advance.ResolvedField is { } field ? warrior.Profile.With(field, 1) : warrior.Profile;
        var result = warrior with { SkillIds = skillIds, Profile = profile };
        return advance.SelectedSpell is { } spell ? result.WithLearnedSpell(spell.Id) : result;
    }
}

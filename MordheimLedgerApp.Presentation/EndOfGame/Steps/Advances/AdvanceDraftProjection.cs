using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;

/// <summary>Ce qu'un jet de Progression résolu change d'un guerrier dans le brouillon, comme
/// AdvancementService.ApplyAdvanceAsync l'écrit : compétences choisies, sort tiré (un sort déjà connu ne s'ajoute pas,
/// sa difficulté baisse), caractéristique +1.</summary>
public static class AdvanceDraftProjection
{
    public static WarriorDraft Apply(WarriorDraft warrior, AdvanceRollEntry advance)
    {
        var skillIds = warrior.SkillIds.Concat(advance.SelectedSkills.Select(s => s.Id)).ToList();
        var spellIds = advance.HasSpellSelected && !warrior.SpellIds.Contains(advance.SelectedSpell!.Id)
            ? warrior.SpellIds.Append(advance.SelectedSpell.Id).ToList()
            : warrior.SpellIds;
        var profile = advance.ResolvedField is { } field ? warrior.Profile.With(field, 1) : warrior.Profile;
        return warrior with { SkillIds = skillIds, SpellIds = spellIds, Profile = profile };
    }
}

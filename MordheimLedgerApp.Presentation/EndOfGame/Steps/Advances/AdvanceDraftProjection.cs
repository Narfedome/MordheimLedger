using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;

/// <summary>Ce qu'un jet de Progression résolu change d'un guerrier dans le brouillon, comme
/// AdvancementService.ApplyAdvanceAsync l'écrit : compétences choisies, sort tiré (un sort déjà connu ne s'ajoute pas,
/// sa difficulté baisse de 1, cumulable - SpellRules.Learn), caractéristique +1.</summary>
public static class AdvanceDraftProjection
{
    public static WarriorDraft Apply(WarriorDraft warrior, AdvanceRollEntry advance)
    {
        var skillIds = warrior.SkillIds.Concat(advance.SelectedSkills.Select(s => s.Id)).ToList();
        var profile = advance.ResolvedField is { } field ? warrior.Profile.With(field, 1) : warrior.Profile;
        var result = warrior with { SkillIds = skillIds, Profile = profile };
        return advance.SelectedSpell is { } spell ? Learn(result, spell.Id) : result;
    }

    private static WarriorDraft Learn(WarriorDraft warrior, int spellId)
    {
        if (SpellRules.Learn(warrior.SpellIds, spellId) == SpellLearningOutcome.NewSpell)
            return warrior with { SpellIds = warrior.SpellIds.Append(spellId).ToList() };

        var reductions = new Dictionary<int, int>(warrior.SpellDifficultyReductions);
        reductions[spellId] = reductions.GetValueOrDefault(spellId) + 1;
        return warrior with { SpellDifficultyReductions = reductions };
    }
}

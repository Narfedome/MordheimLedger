using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Core.Rules;

/// <summary>
/// Issue d'un guerrier en Fin de partie : paliers d'expérience franchis (bataille puis Exploration),
/// statut qui découle du jet de Blessure, groupe d'Hommes de main anéanti. Utilisé par la ligne de
/// guerrier du wizard (WarriorOutcomeRow).
/// </summary>
public static class WarriorOutcomeRules
{
    /// <summary>Paliers franchis par l'XP gagnée pendant la bataille (chacun donne son propre jet de
    /// progression).</summary>
    public static int MilestonesCrossed(bool isHero, int experienceBefore, int experienceGained) =>
        ExperienceMilestones.MilestonesCrossedCount(isHero, experienceBefore, experienceBefore + experienceGained);

    /// <summary>Paliers franchis par la seule XP d'Exploration, comptés depuis l'XP d'après la bataille :
    /// un palier déjà franchi par la bataille n'est pas recompté.</summary>
    public static int ExplorationMilestonesCrossed(bool isHero, int experienceAfterBattle, int explorationExperience) =>
        ExperienceMilestones.MilestonesCrossedCount(isHero, experienceAfterBattle, experienceAfterBattle + explorationExperience);

    /// <summary>Statut qui découle d'un jet de Blessure (D66 pour un Héros, D6 pour un Homme de main) :
    /// Mort sur un résultat mortel, Actif sinon.</summary>
    public static WarriorStatus StatusAfterRoll(bool isHero, int roll)
    {
        var isDeath = isHero ? SeriousInjuryTable.IsDeath(roll) : HenchmanInjuryTable.IsDeath(roll);
        return isDeath ? WarriorStatus.Dead : WarriorStatus.Active;
    }

    /// <summary>Un groupe d'Hommes de main est anéanti quand toutes ses figurines meurent sur leur jet.</summary>
    public static bool IsGroupWipedOut(int headCount, int figureDeaths) =>
        headCount > 0 && figureDeaths >= headCount;
}

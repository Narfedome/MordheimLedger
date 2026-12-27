using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Une étape de l'assistant : sa vue, et ce dont elle parle quand la même vue revient pour chaque guerrier ou chaque recrue.
/// Deux étapes sont la même si elles parlent des mêmes objets.</summary>
/// <param name="Warrior">Guerrier d'une étape Blessure, Vendu aux Fosses ou Progression.</param>
/// <param name="IsExplorationAdvance">Second passage Progression d'un guerrier, après l'Exploration, pour les paliers que seule
/// son XP fait franchir.</param>
/// <param name="SubRoll">Sous-jet « Blessures multiples » d'un combat de gladiateur ; null pour le jet principal.</param>
/// <param name="RecruitHeroSlot">Héros d'une étape de recrutement.</param>
public sealed record WizardStep(StepKind Kind, WarriorOutcomeRow? Warrior = null, bool IsExplorationAdvance = false,
    InjurySubRollEntry? SubRoll = null, WarriorNameSlot? RecruitHeroSlot = null);

using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Core.Rules;

/// <summary>
/// Héros ennemis capturés par la bande. Un captif tué devient un Zombie qui rejoint le groupe de Zombies vivant : un
/// groupe d'Hommes de main de ce type, ni Mort ni vide (un groupe anéanti dans la même partie garde son dernier effectif,
/// mais il est Mort). Utilisé par l'écriture (PostBattleSequenceService.ApplyCaptivesAsync) et par le brouillon
/// (InjuryStepsViewModel).
/// </summary>
public static class CaptiveRules
{
    public static bool IsLivingZombieGroup(bool isHero, int? warriorArchetypeId, WarriorStatus status, int headCount, int zombieArchetypeId) =>
        !isHero && status != WarriorStatus.Dead && headCount > 0 && warriorArchetypeId == zombieArchetypeId;
}

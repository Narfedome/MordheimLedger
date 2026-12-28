using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Core.Rules;

/// <summary>
/// Guerrier Indisponible (Warrior.SickGamesRemaining) : chaque Fin de partie décompte une partie ; quand il n'en reste
/// plus, il redevient Actif et perd ses blessures temporaires. Utilisé par l'écriture
/// (PostBattleSequenceService.ApplySicknessAsync) et par le brouillon (InjuryStepsViewModel).
/// </summary>
public static class SicknessRules
{
    public static int GamesRemainingAfterGame(int sickGamesRemaining) => Math.Max(0, sickGamesRemaining - 1);

    /// <summary>Puits raté : « must miss the next game ». Un Héros déjà absent plus longtemps le reste, sa prochaine partie est déjà
    /// manquée.</summary>
    public static int GamesRemainingAfterWell(int sickGamesRemaining) => Math.Max(1, sickGamesRemaining);

    /// <summary>La Fin de partie peut se jouer dès qu'un guerrier est encore dans la bande, même si tous sont Indisponibles : c'est elle
    /// qui décompte leurs absences.</summary>
    public static bool CanPlayEndOfGame(IEnumerable<WarriorStatus> statuses) =>
        statuses.Any(s => s is WarriorStatus.Active or WarriorStatus.Sick);

    public static bool RecoversAfterGame(int sickGamesRemaining) => GamesRemainingAfterGame(sickGamesRemaining) == 0;
}

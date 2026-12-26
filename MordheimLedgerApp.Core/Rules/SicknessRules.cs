namespace MordheimLedgerApp.Core.Rules;

/// <summary>
/// Guerrier Indisponible (Warrior.SickGamesRemaining) : chaque Fin de partie décompte une partie ; quand il n'en reste
/// plus, il redevient Actif et perd ses blessures temporaires. Utilisé par l'écriture
/// (PostBattleSequenceService.ApplySicknessAsync) et par le brouillon (InjuryStepsViewModel).
/// </summary>
public static class SicknessRules
{
    public static int GamesRemainingAfterGame(int sickGamesRemaining) => Math.Max(0, sickGamesRemaining - 1);

    public static bool RecoversAfterGame(int sickGamesRemaining) => GamesRemainingAfterGame(sickGamesRemaining) == 0;
}

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Résultat de la partie pour la bande de ce joueur.</summary>
public enum GameOutcome
{
    Victory,
    Defeat,
    Draw,
}

/// <summary>Vainqueur de la partie connectée (recette 2.0) : chaque joueur déclare le vainqueur de son côté ; l'app signale
/// un désaccord (message ambre, jamais bloquant) sans trancher - le joueur décide.</summary>
public static class GameResultAgreement
{
    /// <summary>Mon résultat contredit le vainqueur qu'un autre joueur a déclaré (null = match nul).</summary>
    public static bool Contradicts(string me, GameOutcome mine, string? theirWinner) => mine switch
    {
        GameOutcome.Victory => theirWinner != me,
        GameOutcome.Draw => theirWinner is not null,
        _ => theirWinner is null || theirWinner == me,
    };

    /// <summary>Autres joueurs dont le vainqueur déclaré contredit mon résultat, avec ce vainqueur.</summary>
    public static IReadOnlyList<(string PlayerId, string? Winner)> Contradictions(string me, GameOutcome mine,
        IReadOnlyDictionary<string, string?> choices) =>
        choices.Where(c => c.Key != me && Contradicts(me, mine, c.Value)).Select(c => (c.Key, c.Value)).ToList();
}

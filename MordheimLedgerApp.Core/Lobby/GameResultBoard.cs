using System.Text.Json;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Vainqueur déclaré par chaque joueur de la partie connectée. Le premier choix est proposé à tous ; les suivants
/// servent à signaler un désaccord (GameResultAgreement). Gardé par un invité avec son ticket : l'hôte ne renvoie pas ce
/// qui avait déjà été reçu, une appli relancée l'aurait donc oublié.</summary>
public sealed class GameResultBoard
{
    /// <summary>Un choix : joueur, et vainqueur qu'il déclare (null = match nul).</summary>
    public sealed record Choice(string PlayerId, string? Winner);

    private sealed record Kept(string Me, List<Choice> Choices, Choice? First);

    private readonly Dictionary<string, string?> _choices = new(StringComparer.Ordinal);

    /// <summary>Premier choix de la partie, null tant que personne n'a choisi.</summary>
    public Choice? First { get; private set; }

    /// <summary>Dernier vainqueur déclaré par chaque joueur.</summary>
    public IReadOnlyDictionary<string, string?> Choices => _choices;

    public void Declare(string playerId, string? winner)
    {
        First ??= new Choice(playerId, winner);
        _choices[playerId] = winner;
    }

    /// <param name="me">Joueur de cet appareil : un résultat gardé pour une autre partie n'est pas repris.</param>
    public string ToJson(string me) =>
        JsonSerializer.Serialize(new Kept(me, _choices.Select(c => new Choice(c.Key, c.Value)).ToList(), First), LobbyProtocol.Options);

    /// <summary>Choix gardés pour ce joueur ; vide s'il n'y en a pas ou s'ils sont illisibles.</summary>
    public static GameResultBoard FromJson(string? json, string me)
    {
        var board = new GameResultBoard();
        if (string.IsNullOrWhiteSpace(json)) return board;
        try
        {
            if (JsonSerializer.Deserialize<Kept>(json, LobbyProtocol.Options) is not { Choices: { } choices } kept || kept.Me != me) return board;
            foreach (var choice in choices)
                if (choice?.PlayerId is not null) board._choices[choice.PlayerId] = choice.Winner;
            if (kept.First?.PlayerId is not null) board.First = kept.First;
        }
        catch (JsonException)
        {
            // Illisible : la partie continue sans vainqueur gardé.
        }
        return board;
    }
}

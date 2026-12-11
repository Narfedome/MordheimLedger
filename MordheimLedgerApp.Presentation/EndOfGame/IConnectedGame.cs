namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Un adversaire de la partie connectée : son nom et les clés du catalogue (« o:… »/« s:… ») des Dramatis
/// Personae que sa bande aligne.</summary>
public sealed record ConnectedOpponent(string PlayerName, IReadOnlySet<string> DramatisPersonaKeys);

/// <summary>Partie connectée vue par la Fin de partie (v2, lot 4b). Hors partie connectée, <see cref="IsActive"/> est
/// faux et rien ne change.</summary>
public interface IConnectedGame
{
    /// <summary>Partie connectée commencée avec la bande de cette Fin de partie.</summary>
    bool IsActive { get; }

    IReadOnlyList<ConnectedOpponent> Opponents { get; }

    /// <summary>L'état de la partie connectée a changé (joueurs, paquets, messages).</summary>
    event EventHandler? Changed;
}

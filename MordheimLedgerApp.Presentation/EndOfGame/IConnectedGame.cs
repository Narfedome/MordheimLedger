using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Un adversaire de la partie connectée : son nom et les clés du catalogue (« o:… »/« s:… ») des Dramatis
/// Personae que sa bande aligne.</summary>
public sealed record ConnectedOpponent(string PlayerName, IReadOnlySet<string> DramatisPersonaKeys);

/// <summary>Un joueur de la partie connectée qui a engagé une bande, ce joueur compris.</summary>
public sealed record ConnectedPlayer(string Id, string Name, string WarbandName);

/// <summary>Vainqueur proposé à tous (null = match nul) et joueur qui l'a choisi.</summary>
public sealed record GameResult(string? WinnerPlayerId, string ChosenBy);

/// <summary>Partie connectée vue par la Fin de partie (v2, lot 4b). Hors partie connectée, <see cref="IsActive"/> est
/// faux et rien ne change.</summary>
public interface IConnectedGame
{
    /// <summary>Partie connectée commencée avec la bande de cette Fin de partie.</summary>
    bool IsActive { get; }

    IReadOnlyList<ConnectedOpponent> Opponents { get; }

    /// <summary>Identifiant de ce joueur, null hors partie connectée.</summary>
    string? LocalPlayerId { get; }

    /// <summary>Joueurs qui ont engagé une bande, ce joueur compris, dans l'ordre de la partie.</summary>
    IReadOnlyList<ConnectedPlayer> Players { get; }

    /// <summary>Nom d'un joueur de la partie, « ? » s'il est inconnu.</summary>
    string PlayerNameOf(string playerId);

    /// <summary>Premier vainqueur proposé par un joueur, null tant que personne n'a choisi.</summary>
    GameResult? SharedResult { get; }

    /// <summary>Propose le vainqueur à tous (null = match nul), seulement si personne ne l'a fait avant ; le lobby note
    /// lui-même qui l'a choisi.</summary>
    Task ProposeResultAsync(string? winnerPlayerId);

    /// <summary>Dernier vainqueur déclaré par chaque joueur (ce joueur compris, null = match nul), pour signaler un
    /// désaccord.</summary>
    IReadOnlyDictionary<string, string?> ResultChoices { get; }

    // --- Captifs négociés d'un appareil à l'autre (Core.Lobby.CaptureLedger) ---------------------------------------

    /// <summary>Échange en cours sur un guerrier de ce joueur capturé par un adversaire, null s'il n'y en a pas.</summary>
    Capture? FindCapture(int warriorId);

    /// <summary>Guerriers adverses capturés par ce joueur.</summary>
    IReadOnlyList<Capture> HeldCaptures { get; }

    /// <summary>Un échange de captif a eu lieu dans cette partie, dans un sens ou dans l'autre, passé à la table compris.</summary>
    bool HasCaptures { get; }

    /// <summary>Échanges qui attendent ce joueur (proposer une rançon, y répondre), par ordre d'arrivée.</summary>
    IReadOnlyList<AwaitingExchange> AwaitingMe();

    /// <summary>Échange portant cet identifiant, dans un sens ou dans l'autre, null s'il a disparu (déclaration retirée).</summary>
    Capture? FindExchange(string captureId);

    /// <summary>Propriétaire : déclare son guerrier capturé par <paramref name="captorPlayerId"/>.</summary>
    Task DeclareCaptureAsync(int warriorId, string captorPlayerId, string warriorName, string roleName, string warbandName);

    /// <summary>Propriétaire : le guerrier n'est plus capturé (jet changé).</summary>
    Task CancelCaptureAsync(int warriorId);

    /// <summary>Capteur : propose une rançon.</summary>
    Task OfferRansomAsync(string captureId, int amount);

    /// <summary>Propriétaire : paie ou refuse la rançon proposée.</summary>
    Task AnswerRansomAsync(string captureId, bool accepted);

    /// <summary>L'un ou l'autre : « Décider à la table ».</summary>
    Task CaptureToTableAsync(string captureId);

    /// <summary>La Fin de partie de cette bande est enregistrée, partie connectée active ou non : il n'y a plus rien à
    /// reprendre pour elle après un relancement de l'appli.</summary>
    void GameSaved();

    /// <summary>La Fin de partie a annoncé la fin de la partie connectée : la fiche ne la redira pas.</summary>
    void EndAnnounced();

    /// <summary>L'état de la partie connectée a changé (joueurs, paquets, messages).</summary>
    event EventHandler? Changed;

    /// <summary>La partie connectée s'est terminée sans que ce joueur la quitte (fermée par l'hôte, ou retour refusé après une
    /// coupure) ; les échanges de captifs en cours sont déjà passés à la table.</summary>
    event EventHandler<LobbyCloseReason>? Ended;
}

using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Ce qu'un refus de reprise dit au joueur : sa place est perdue (retiré ou parti, la raison le dit mieux), la
/// partie est terminée (fermée par l'hôte : « Vos échanges se règlent à la table »), ou l'hôte ne répond pas : la place est
/// peut-être encore là, le ticket est gardé pour réessayer.</summary>
public enum ResumeRefusal
{
    GameEnded,
    PlaceLost,
    HostUnreachable,
}

/// <summary>Où un joueur reprend la partie : la salle d'attente (l'hôte n'a pas commencé), « Avant la partie » (commencée,
/// pas encore validé ici) ou la partie elle-même.</summary>
public enum ResumePoint
{
    WaitingRoom,
    BeforeGame,
    Playing,
}

/// <summary>Reprise d'une partie connectée après un relancement de l'appli (décision 6).</summary>
public static class LobbyResume
{
    /// <summary>Vrai si la liste des bandes propose « Reprendre » pour cette bande : l'appli garde son ticket, la bande
    /// n'est pas archivée, et aucune partie connectée ne tourne déjà sur cet appareil. Que la bande soit « en partie » ne
    /// compte pas : elle ne l'est qu'une fois « Avant la partie » validé, et l'hôte garde la place dès la salle d'attente.</summary>
    public static bool CanResume(LobbyRejoinTicket? ticket, Warband warband, bool connectionActive) =>
        ticket is not null && ticket.IsFor(warband.Id) && !warband.IsArchived && !connectionActive;

    /// <summary>Vrai si entrer dans une partie connectée (rejoindre ou héberger) avec cette bande ferait perdre la reprise
    /// d'une autre bande, dont l'hôte garde la place (décision 3) : à confirmer d'abord. ticketWarband = bande du ticket,
    /// null si elle n'existe plus.</summary>
    public static bool LostByEntering(LobbyRejoinTicket? ticket, Warband? ticketWarband, int enteringWarbandId) =>
        ticketWarband is not null && ticketWarband.Id != enteringWarbandId && CanResume(ticket, ticketWarband, connectionActive: false);

    /// <summary>Où reprend cette bande, selon ce que l'hôte dit au retour (LobbyClient.GameStartedOnArrival).</summary>
    public static ResumePoint Point(bool hostStarted, Warband warband) => (hostStarted, warband.GameInProgress) switch
    {
        (false, _) => ResumePoint.WaitingRoom,
        (true, false) => ResumePoint.BeforeGame,
        (true, true) => ResumePoint.Playing,
    };

    public static ResumeRefusal Refusal(LobbyCloseReason reason) => reason switch
    {
        LobbyCloseReason.Removed or LobbyCloseReason.Left => ResumeRefusal.PlaceLost,
        LobbyCloseReason.ConnectionLost => ResumeRefusal.HostUnreachable,
        _ => ResumeRefusal.GameEnded,
    };
}

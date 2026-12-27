using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Ce qu'un refus de reprise dit au joueur : sa place est perdue (retiré ou parti, la raison le dit mieux), ou la
/// partie est terminée (hôte fermé ou injoignable : « Vos échanges se règlent à la table »).</summary>
public enum ResumeRefusal
{
    GameEnded,
    PlaceLost,
}

/// <summary>Reprise d'une partie connectée après un relancement de l'appli (décision 6).</summary>
public static class LobbyResume
{
    /// <summary>Vrai si la liste des bandes propose « Reprendre » pour cette bande : l'appli garde son ticket, la bande est
    /// « en partie » et non archivée, et aucune partie connectée ne tourne déjà sur cet appareil.</summary>
    public static bool CanResume(LobbyRejoinTicket? ticket, Warband warband, bool connectionActive) =>
        ticket is not null && ticket.IsFor(warband.Id) && warband.GameInProgress && !warband.IsArchived && !connectionActive;

    /// <summary>Vrai si le ticket gardé pour cette bande ne sert plus : sa partie s'est terminée sur cet appareil sans
    /// reprendre la partie connectée. Faux tant qu'une partie connectée tourne : le ticket est le sien, même avant que la
    /// bande soit « en partie ».</summary>
    public static bool IsOver(LobbyRejoinTicket? ticket, Warband warband, bool connectionActive) =>
        ticket is not null && ticket.IsFor(warband.Id) && !warband.GameInProgress && !connectionActive;

    /// <summary>Vrai si entrer dans une partie connectée (rejoindre ou héberger) avec cette bande ferait perdre la reprise
    /// d'une autre bande, dont l'hôte garde la place (décision 3) : à confirmer d'abord. ticketWarband = bande du ticket,
    /// null si elle n'existe plus.</summary>
    public static bool LostByEntering(LobbyRejoinTicket? ticket, Warband? ticketWarband, int enteringWarbandId) =>
        ticketWarband is not null && ticketWarband.Id != enteringWarbandId && CanResume(ticket, ticketWarband, connectionActive: false);

    public static ResumeRefusal Refusal(LobbyCloseReason reason) =>
        reason is LobbyCloseReason.Removed or LobbyCloseReason.Left ? ResumeRefusal.PlaceLost : ResumeRefusal.GameEnded;
}

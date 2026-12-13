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
    public static bool CanResume(LobbyRejoinTicket? ticket, int warbandId, bool gameInProgress, bool isArchived, bool connectionActive) =>
        ticket is not null && ticket.IsFor(warbandId) && gameInProgress && !isArchived && !connectionActive;

    public static ResumeRefusal Refusal(LobbyCloseReason reason) =>
        reason is LobbyCloseReason.Removed or LobbyCloseReason.Left ? ResumeRefusal.PlaceLost : ResumeRefusal.GameEnded;
}

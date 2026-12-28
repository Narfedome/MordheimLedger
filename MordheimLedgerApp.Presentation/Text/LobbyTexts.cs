using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Presentation.Text;

/// <summary>Textes de la partie connectée : raisons de fermeture ou de refus, présence d'un joueur.</summary>
public static class LobbyTexts
{
    /// <summary>Présence d'un joueur : « Connecté » ou « Déconnecté depuis n min » (disconnectedSince :
    /// LobbySession.DisconnectedSince).</summary>
    public static string Presence(ILocalizer loc, LobbyPlayer player, DateTime? disconnectedSince)
    {
        if (player.Connected) return loc["LobbyConnected"];
        var since = disconnectedSince ?? DateTime.UtcNow;
        // Au moins 1 min : le joueur n'est annoncé qu'après un silence de 45 s.
        return string.Format(loc["LobbyDisconnectedSince"], Math.Max(1, (int)(DateTime.UtcNow - since).TotalMinutes));
    }

    /// <summary>Texte de la confirmation « Retirer X ? ». Avant le début, il n'y a pas encore d'échanges.</summary>
    public static string RemoveConfirmKey(bool gameStarted) => gameStarted ? "LobbyRemoveConfirm" : "LobbyRemoveConfirmWaiting";

    /// <summary>Texte d'une reprise refusée parce que la partie est finie. Sans partie commencée pour cette bande, il n'y a pas
    /// d'échanges à régler.</summary>
    public static string ResumeEndedKey(bool gameStarted) => gameStarted ? "LobbyResumeEnded" : "LobbyResumeEndedWaiting";

    /// <param name="reason">Raison de la fin de la partie, ou du refus.</param>
    /// <param name="gameStarted">La partie avait commencé pour ce joueur : sinon, il n'a pas encore d'échanges à régler.</param>
    public static string CloseReasonKey(LobbyCloseReason reason, bool gameStarted) => reason switch
    {
        LobbyCloseReason.WrongCode => "LobbyWrongCode",
        LobbyCloseReason.Full => "LobbyFull",
        LobbyCloseReason.AlreadyStarted => "LobbyAlreadyStarted",
        LobbyCloseReason.HostClosed => "LobbyHostClosed",
        LobbyCloseReason.HostDataReplaced => "LobbyHostDataReplaced",
        LobbyCloseReason.EncryptionUnsupported => "LobbyEncryptionUnsupported",
        LobbyCloseReason.Removed => gameStarted ? "LobbyClosedRemoved" : "LobbyClosedRemovedWaiting",
        LobbyCloseReason.Left => "LobbyClosedLeft",
        _ => "LobbyConnectionLost",
    };
}

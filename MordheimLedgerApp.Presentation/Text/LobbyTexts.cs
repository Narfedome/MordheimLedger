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

    public static string CloseReasonKey(LobbyCloseReason reason) => reason switch
    {
        LobbyCloseReason.WrongCode => "LobbyWrongCode",
        LobbyCloseReason.Full => "LobbyFull",
        LobbyCloseReason.AlreadyStarted => "LobbyAlreadyStarted",
        LobbyCloseReason.HostClosed => "LobbyHostClosed",
        LobbyCloseReason.EncryptionUnsupported => "LobbyEncryptionUnsupported",
        LobbyCloseReason.Removed => "LobbyClosedRemoved",
        LobbyCloseReason.Left => "LobbyClosedLeft",
        _ => "LobbyConnectionLost",
    };
}

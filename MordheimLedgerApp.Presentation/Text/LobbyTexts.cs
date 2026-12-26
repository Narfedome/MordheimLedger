using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Presentation.Text;

/// <summary>Clés de traduction des raisons de fermeture ou de refus d'une partie connectée.</summary>
public static class LobbyTexts
{
    public static string CloseReasonKey(LobbyCloseReason reason) => reason switch
    {
        LobbyCloseReason.WrongCode => "LobbyWrongCode",
        LobbyCloseReason.Full => "LobbyFull",
        LobbyCloseReason.AlreadyStarted => "LobbyAlreadyStarted",
        LobbyCloseReason.HostClosed => "LobbyHostClosed",
        _ => "LobbyConnectionLost",
    };
}

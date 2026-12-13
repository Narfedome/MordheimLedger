namespace MordheimLedgerApp.Services;

/// <summary>Notification « Partie connectée en cours » (décision 15) : sous Android, un service au premier plan garde la
/// connexion pendant la veille et empêche le système de tuer l'appli. Montrée et mise à jour par LobbySession tant
/// qu'une partie connectée est en cours.</summary>
public interface IConnectedGameNotice
{
    /// <summary>Affiche la notification, ou la met à jour si elle l'est déjà.</summary>
    void Show(string hostName, int players);

    void Hide();
}

/// <summary>Hors Android : rien à garder éveillé.</summary>
public sealed class NoConnectedGameNotice : IConnectedGameNotice
{
    public void Show(string hostName, int players)
    {
    }

    public void Hide()
    {
    }
}

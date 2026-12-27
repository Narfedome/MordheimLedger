namespace MordheimLedgerApp.Services;

/// <summary>Notification « Partie connectée en cours » (décision 15) : sous Android, un service au premier plan garde la
/// connexion pendant la veille et empêche le système de tuer l'appli. Montrée et mise à jour par LobbySession tant
/// qu'une partie connectée est en cours.</summary>
public interface IConnectedGameNotice
{
    /// <summary>Demande au joueur le droit d'afficher la notification, une seule fois, et attend sa réponse. À appeler
    /// avant d'entrer dans une partie, jamais pendant un changement de page : la fenêtre du système met l'appli en pause, et
    /// la salle d'attente ouverte à ce moment ne se fermait plus. Un refus ou une erreur n'empêche pas la partie.</summary>
    Task AskPermissionOnceAsync();

    /// <summary>Affiche la notification, ou la met à jour si elle l'est déjà.</summary>
    void Show(string hostName, int players);

    void Hide();
}

/// <summary>Hors Android : rien à garder éveillé.</summary>
public sealed class NoConnectedGameNotice : IConnectedGameNotice
{
    public Task AskPermissionOnceAsync() => Task.CompletedTask;

    public void Show(string hostName, int players)
    {
    }

    public void Hide()
    {
    }
}

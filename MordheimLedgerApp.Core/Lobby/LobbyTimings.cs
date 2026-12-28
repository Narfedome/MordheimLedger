namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Délais de la présence dans une partie connectée.</summary>
/// <param name="PingInterval">Fréquence du signal de présence envoyé par chaque bout.</param>
/// <param name="SilenceTimeout">Silence (aucun octet reçu) au-delà duquel la connexion est tenue pour perdue.</param>
/// <param name="RetryDelay">Attente entre deux essais de reconnexion d'un invité.</param>
public sealed record LobbyTimings(TimeSpan PingInterval, TimeSpan SilenceTimeout, TimeSpan RetryDelay)
{
    /// <summary>Attente d'une connexion à une adresse, pendant une coupure : au-delà, l'hôte n'y est plus (un réseau local
    /// répond en moins d'une seconde), l'essai suivant n'a pas à attendre le délai du système (20 s et plus).</summary>
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(4);

    /// <summary>L'appareil de l'hôte refuse la connexion (plus rien n'écoute : partie fermée pendant la coupure) sans
    /// interruption depuis ce délai, et aucune annonce de la partie n'est entendue : elle est terminée.</summary>
    public TimeSpan HostGoneAfter { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Délais de l'appli : « déconnecté » après 45 s sans nouvelles (décision 2 : 30 s à 1 min).</summary>
    public static LobbyTimings Default { get; } = new(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(3));
}

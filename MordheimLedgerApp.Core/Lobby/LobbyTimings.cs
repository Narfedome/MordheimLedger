namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Délais de la présence dans une partie connectée.</summary>
/// <param name="PingInterval">Fréquence du signal de présence envoyé par chaque bout.</param>
/// <param name="SilenceTimeout">Silence (aucun octet reçu) au-delà duquel la connexion est tenue pour perdue.</param>
/// <param name="RetryDelay">Attente entre deux essais de reconnexion d'un invité.</param>
public sealed record LobbyTimings(TimeSpan PingInterval, TimeSpan SilenceTimeout, TimeSpan RetryDelay)
{
    /// <summary>Délais de l'appli : « déconnecté » après 45 s sans nouvelles (décision 2 : 30 s à 1 min).</summary>
    public static LobbyTimings Default { get; } = new(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(3));
}

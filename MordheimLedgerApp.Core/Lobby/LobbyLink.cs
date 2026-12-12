using System.Net.Sockets;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Une connexion TCP d'une partie connectée, avec l'heure du dernier octet reçu (silence).</summary>
internal sealed class LobbyLink(TcpClient client)
{
    private long _lastHeard = Environment.TickCount64;

    public TcpClient Client { get; } = client;
    public NetworkStream Stream { get; } = client.GetStream();

    public void Heard() => Volatile.Write(ref _lastHeard, Environment.TickCount64);

    /// <summary>Rien reçu depuis timeout. Des octets arrivés mais pas encore lus (lecture retenue par l'envoi d'un long
    /// message à un autre joueur) ne sont pas un silence.</summary>
    public bool SilentFor(TimeSpan timeout)
    {
        if (Environment.TickCount64 - Volatile.Read(ref _lastHeard) <= timeout.TotalMilliseconds) return false;
        try
        {
            return Client.Available == 0;
        }
        catch (Exception ex) when (ex is ObjectDisposedException or SocketException)
        {
            return true;
        }
    }

    /// <summary>Écrit un message ; en cas d'échec, la connexion est fermée et sa boucle de lecture passe à la suite
    /// (reconnexion chez l'invité, place marquée déconnectée chez l'hôte).</summary>
    public async Task WriteAsync(LobbyMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await LobbyProtocol.WriteAsync(Stream, message, cancellationToken);
        }
        catch (Exception)
        {
            Dispose();
        }
    }

    /// <summary>Signal de présence (ping portant le dernier numéro reçu de l'autre bout), si cette connexion est encore
    /// celle en service (current). Un message en cours d'écriture vaut signal : le ping n'attend pas son tour.</summary>
    public async Task PingIfIdleAsync(SemaphoreSlim writeLock, Func<LobbyLink?> current, LobbyOutbox outbox)
    {
        if (!await writeLock.WaitAsync(0)) return;
        try
        {
            if (current() == this) await WriteAsync(new LobbyMessage { Type = "ping", Ack = outbox.LastReceived }, CancellationToken.None);
        }
        finally
        {
            writeLock.Release();
        }
    }

    public void Dispose() => Client.Dispose();
}

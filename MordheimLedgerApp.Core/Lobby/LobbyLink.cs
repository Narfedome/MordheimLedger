using System.Net.Sockets;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Une connexion TCP d'une partie connectée, chiffrée par son propre LobbyCipher (clés propres à cette
/// connexion), avec l'heure du dernier octet reçu (silence).</summary>
internal sealed class LobbyLink
{
    private readonly LobbyCipher _cipher;
    private long _lastHeard = Environment.TickCount64;

    private LobbyLink(TcpClient client, LobbyCipher cipher)
    {
        Client = client;
        Stream = client.GetStream();
        _cipher = cipher;
    }

    private TcpClient Client { get; }
    private NetworkStream Stream { get; }

    /// <summary>Échange de clés sur une connexion qui vient de s'ouvrir, avant tout message (hello compris). En cas
    /// d'échec, la connexion n'est pas fermée : à l'appelant de le faire.</summary>
    public static async Task<LobbyLink> EstablishAsync(TcpClient client, bool isHost, CancellationToken cancellationToken)
    {
        var cipher = await LobbyCipher.HandshakeAsync(client.GetStream(), isHost, cancellationToken);
        return new LobbyLink(client, cipher);
    }

    /// <summary>Ferme une connexion, chiffrée (link) ou pas encore (échange de clés pas fait ou raté).</summary>
    public static void Close(TcpClient client, LobbyLink? link)
    {
        if (link is null) client.Dispose();
        else link.Dispose();
    }

    private void Heard() => Volatile.Write(ref _lastHeard, Environment.TickCount64);

    /// <summary>Message suivant, ou null si la connexion est fermée proprement ; lève si elle est coupée ou si une trame
    /// ne s'ouvre pas.</summary>
    public Task<LobbyMessage?> ReadAsync(CancellationToken cancellationToken) =>
        LobbyProtocol.ReadAsync(Stream, _cipher, cancellationToken, Heard);

    /// <summary>Écrit un message, et lève si l'écriture échoue. Le verrou d'écriture de la connexion est à la charge de
    /// l'appelant (Seal et l'envoi de la trame doivent partir dans l'ordre).</summary>
    public Task SendAsync(LobbyMessage message, CancellationToken cancellationToken) =>
        LobbyProtocol.WriteAsync(Stream, _cipher, message, cancellationToken);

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
    public async Task WriteOrCloseAsync(LobbyMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await SendAsync(message, cancellationToken);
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
            if (current() == this) await WriteOrCloseAsync(new LobbyMessage { Type = "ping", Ack = outbox.LastReceived }, CancellationToken.None);
        }
        finally
        {
            writeLock.Release();
        }
    }

    public void Dispose()
    {
        Client.Dispose();
        _cipher.Dispose();
    }
}

using System.Net.Sockets;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Refus de l'hôte à la connexion (mauvais code ou jeton, partie pleine ou déjà commencée), ou hôte injoignable.</summary>
public sealed class LobbyJoinException(LobbyCloseReason reason, Exception? inner = null) : Exception(reason.ToString(), inner)
{
    public LobbyCloseReason Reason { get; } = reason;
}

/// <summary>Invité d'une partie connectée (v2, lot 4a), voir LobbyHost.
/// Partie résiliente : une coupure (erreur ou silence de plus de SilenceTimeout) ne termine pas la partie ; l'invité
/// retente toutes les RetryDelay, sans limite, de reprendre sa place avec son jeton, jusqu'au retour, à un refus de l'hôte
/// (Closed) ou à LeaveAsync. Ce qu'il envoie pendant la coupure part à son retour.</summary>
public sealed class LobbyClient : ILobbyConnection
{
    private static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LeaveTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LastChanceTimeout = TimeSpan.FromSeconds(3);

    private readonly string _host;
    private readonly int _port;
    private readonly string _code;
    private readonly string _rejoinToken;
    private readonly string _hostName;
    private readonly LobbyTimings _timings;
    private readonly LobbyOutbox _outbox = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private LobbyLink? _link;
    private volatile bool _connected;
    private volatile bool _leaving;

    public string PlayerId { get; }
    public bool IsHost => false;
    public bool IsConnected => _connected;
    public LobbySnapshot State { get; private set; } = LobbySnapshot.Empty;

    /// <summary>De quoi reprendre la place après un relancement de l'appli (WarbandId à 0, voir WithWarband).</summary>
    public LobbyRejoinTicket Ticket => new(_host, _port, _code, PlayerId, _rejoinToken, _hostName, WarbandId: 0);

    public event Action<LobbySnapshot>? StateChanged;
    public event Action<LobbyCloseReason>? Closed;
    public event Action<LobbyEvent>? EventReceived;
    public event Action<bool>? ConnectionChanged;

    private LobbyClient(string host, int port, string code, string playerId, string rejoinToken, string hostName, LobbyTimings timings)
    {
        _host = host;
        _port = port;
        _code = code;
        PlayerId = playerId;
        _rejoinToken = rejoinToken;
        _hostName = hostName;
        _timings = timings;
    }

    /// <summary>Le ticket, avec la bande de l'appli qui joue cette partie.</summary>
    public LobbyRejoinTicket WithWarband(int warbandId) => Ticket with { WarbandId = warbandId };

    public static async Task<LobbyClient> JoinAsync(LobbyAddress address, string playerName, LobbyTimings? timings = null,
        CancellationToken cancellationToken = default)
    {
        var hello = new LobbyMessage { Type = "hello", Token = address.Code, Name = playerName };
        var (link, welcome) = await HandshakeAsync(address.Host, address.Port, hello, JoinTimeout, cancellationToken);
        if (welcome is not { PlayerId: { } playerId, RejoinToken: { } rejoinToken })
        {
            link.Dispose();
            throw new LobbyJoinException(LobbyCloseReason.ConnectionLost);
        }
        var client = new LobbyClient(address.Host, address.Port, address.Code, playerId, rejoinToken, welcome.Name ?? string.Empty,
            timings ?? LobbyTimings.Default);
        await client.StartAsync(link, welcome);
        return client;
    }

    /// <summary>Reprend sa place dans une partie (appli relancée). Lève LobbyJoinException si l'hôte refuse (joueur parti
    /// ou retiré, partie fermée) ou reste injoignable à ce premier essai.</summary>
    public static async Task<LobbyClient> RejoinAsync(LobbyRejoinTicket ticket, LobbyTimings? timings = null,
        CancellationToken cancellationToken = default)
    {
        var hello = RejoinHello(ticket.Code, ticket.PlayerId, ticket.Token, ack: 0);
        var (link, welcome) = await HandshakeAsync(ticket.Host, ticket.Port, hello, JoinTimeout, cancellationToken);
        var client = new LobbyClient(ticket.Host, ticket.Port, ticket.Code, ticket.PlayerId, ticket.Token,
            welcome.Name ?? ticket.HostName, timings ?? LobbyTimings.Default);
        await client.StartAsync(link, welcome);
        return client;
    }

    private static LobbyMessage RejoinHello(string code, string playerId, string rejoinToken, long ack) =>
        new() { Type = "hello", Token = code, PlayerId = playerId, RejoinToken = rejoinToken, Ack = ack };

    /// <summary>Connexion et hello, jusqu'au welcome. LobbyJoinException : refus (raison de l'hôte) ou injoignable
    /// (ConnectionLost) ; OperationCanceledException si cancellationToken est annulé.</summary>
    private static async Task<(LobbyLink Link, LobbyMessage Welcome)> HandshakeAsync(string host, int port, LobbyMessage hello,
        TimeSpan timeout, CancellationToken cancellationToken)
    {
        var client = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            attempt.CancelAfter(timeout);
            await client.ConnectAsync(host, port, attempt.Token);
            var link = new LobbyLink(client);
            await LobbyProtocol.WriteAsync(link.Stream, hello, attempt.Token);
            var reply = await LobbyProtocol.ReadAsync(link.Stream, attempt.Token, link.Heard);
            if (reply is { Type: "welcome" }) return (link, reply);
            throw new LobbyJoinException(reply?.Reason ?? LobbyCloseReason.ConnectionLost);
        }
        catch (LobbyJoinException)
        {
            client.Dispose();
            throw;
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException or InvalidDataException
                                       or System.Text.Json.JsonException)
        {
            client.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
            throw new LobbyJoinException(LobbyCloseReason.ConnectionLost, ex);
        }
    }

    private async Task StartAsync(LobbyLink link, LobbyMessage welcome)
    {
        await AttachAsync(link, welcome.Ack ?? 0);
        _connected = true;
        _ = RunAsync(link);
    }

    public Task SetWarbandAsync(string packageJson, LobbyWarbandSummary summary) =>
        SendKeptAsync(new LobbyMessage { Type = "warband", Package = packageJson, Summary = summary });

    public Task SendEventAsync(string? to, string kind, string payload) =>
        SendKeptAsync(new LobbyMessage { Type = "relay", Event = new LobbyEvent(PlayerId, to, kind, payload) });

    /// <summary>Quitte la partie : l'hôte libère la place. Pendant une coupure, un dernier essai court (LastChanceTimeout)
    /// reprend la place le temps d'annoncer le départ ; hôte injoignable = départ local seulement, sans erreur.</summary>
    public async Task LeaveAsync()
    {
        if (_leaving) return;
        _leaving = true;
        _connected = false;
        var connected = false;
        using (var timeout = new CancellationTokenSource(LeaveTimeout))
        {
            try
            {
                await _writeLock.WaitAsync(timeout.Token);
                try
                {
                    if (_link is { } link)
                    {
                        connected = true;
                        await LobbyProtocol.WriteAsync(link.Stream, new LobbyMessage { Type = "leave" }, timeout.Token);
                    }
                }
                finally
                {
                    _writeLock.Release();
                }
            }
            catch (Exception)
            {
                // Connexion perdue pendant l'écriture : l'hôte ne le saura pas, rien d'autre à faire.
            }
        }
        _cts.Cancel();
        _link?.Dispose();
        if (!connected) await AnnounceLeaveDuringCutAsync();
    }

    /// <summary>Dernière connexion, le temps de dire à l'hôte que ce joueur part (hello de retour puis leave), jusqu'à ce
    /// que l'hôte ferme la connexion : la place est alors libérée.</summary>
    private async Task AnnounceLeaveDuringCutAsync()
    {
        using var budget = new CancellationTokenSource(LastChanceTimeout);
        try
        {
            var hello = RejoinHello(_code, PlayerId, _rejoinToken, _outbox.LastReceived);
            var (link, _) = await HandshakeAsync(_host, _port, hello, LastChanceTimeout, budget.Token);
            try
            {
                await LobbyProtocol.WriteAsync(link.Stream, new LobbyMessage { Type = "leave" }, budget.Token);
                while (await LobbyProtocol.ReadAsync(link.Stream, budget.Token) is not null)
                {
                    // État et messages de retour, sans objet : on attend que l'hôte ferme.
                }
            }
            finally
            {
                link.Dispose();
            }
        }
        catch (Exception)
        {
            // Hôte injoignable, refus ou délai dépassé : départ local seulement.
        }
    }

    public async ValueTask DisposeAsync() => await LeaveAsync();

    /// <summary>Vie de la partie : sert la connexion, puis à chaque coupure retente jusqu'au retour, à un refus ou au
    /// départ.</summary>
    private async Task RunAsync(LobbyLink link)
    {
        while (true)
        {
            var closedBy = await ServeAsync(link);
            await DetachAsync(link);
            if (_leaving) return;
            if (closedBy is { } reason)
            {
                Finish(reason);
                return;
            }
            SetConnected(false);
            if (await ReconnectAsync() is not { } next) return;
            link = next;
            SetConnected(true);
        }
    }

    /// <summary>Lit la connexion jusqu'à sa fin. Raison si l'hôte a fermé la partie, null pour une coupure.</summary>
    private async Task<LobbyCloseReason?> ServeAsync(LobbyLink link)
    {
        using var serving = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        _ = KeepAliveAsync(link, serving.Token);
        try
        {
            while (true)
            {
                var message = await LobbyProtocol.ReadAsync(link.Stream, _cts.Token, link.Heard);
                if (message is null) return null;
                if (message is { Type: "state", Snapshot: { } snapshot })
                {
                    State = snapshot;
                    StateChanged?.Invoke(snapshot);
                }
                else if (message is { Type: "relay", Event: { } relayed })
                {
                    // Déjà reçu avant la coupure (renvoyé faute d'accusé de réception) : ignoré.
                    if (message.Seq is not { } seq || _outbox.Accept(seq)) EventReceived?.Invoke(relayed);
                }
                else if (message.Type == "ping")
                {
                    _outbox.Acknowledge(message.Ack ?? 0);
                }
                else if (message.Type == "closed")
                {
                    return message.Reason ?? LobbyCloseReason.HostClosed;
                }
            }
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            link.Dispose();
            await serving.CancelAsync();
        }
    }

    /// <summary>Signal de présence vers l'hôte, et coupure de la connexion si rien n'est arrivé depuis SilenceTimeout.</summary>
    private async Task KeepAliveAsync(LobbyLink link, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_timings.PingInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (link.SilentFor(_timings.SilenceTimeout))
                {
                    link.Dispose();
                    return;
                }
                // Un message en cours d'écriture vaut signal : le ping n'attend pas son tour.
                if (!await _writeLock.WaitAsync(0, cancellationToken)) continue;
                try
                {
                    if (_link == link) await WriteOnAsync(link, new LobbyMessage { Type = "ping", Ack = _outbox.LastReceived });
                }
                finally
                {
                    _writeLock.Release();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Connexion terminée.
        }
    }

    /// <summary>Retente de reprendre la place jusqu'au retour (la nouvelle connexion), au départ ou à un refus (null).</summary>
    private async Task<LobbyLink?> ReconnectAsync()
    {
        while (!_leaving)
        {
            try
            {
                await Task.Delay(_timings.RetryDelay, _cts.Token);
                var hello = RejoinHello(_code, PlayerId, _rejoinToken, _outbox.LastReceived);
                var (link, welcome) = await HandshakeAsync(_host, _port, hello, _timings.SilenceTimeout, _cts.Token);
                await AttachAsync(link, welcome.Ack ?? 0);
                return link;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (LobbyJoinException ex) when (ex.Reason != LobbyCloseReason.ConnectionLost)
            {
                Finish(ex.Reason);
                return null;
            }
            catch (LobbyJoinException)
            {
                // Hôte encore injoignable : nouvel essai.
            }
        }
        return null;
    }

    /// <summary>Branche la connexion : renvoie, dans l'ordre, ce que l'hôte n'a pas reçu (ack = dernier reçu selon lui),
    /// sous le verrou d'écriture pour qu'aucun nouveau message ne les double.</summary>
    private async Task AttachAsync(LobbyLink link, long ack)
    {
        await _writeLock.WaitAsync();
        try
        {
            foreach (var missed in _outbox.Resume(ack)) await WriteOnAsync(link, missed);
            _link = link;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task DetachAsync(LobbyLink link)
    {
        await _writeLock.WaitAsync();
        try
        {
            if (_link == link) _link = null;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private void SetConnected(bool connected)
    {
        if (_leaving || _connected == connected) return;
        _connected = connected;
        ConnectionChanged?.Invoke(connected);
    }

    /// <summary>Partie terminée par l'hôte (fermée, ou retour refusé).</summary>
    private void Finish(LobbyCloseReason reason)
    {
        if (_leaving) return;
        _leaving = true;
        _connected = false;
        Closed?.Invoke(reason);
    }

    /// <summary>Message gardé jusqu'à son accusé de réception : envoyé tout de suite si l'hôte est joignable, au retour
    /// sinon.</summary>
    private async Task SendKeptAsync(LobbyMessage message)
    {
        await _writeLock.WaitAsync();
        try
        {
            if (_leaving) return;
            _outbox.Add(message);
            if (_link is { } link) await WriteOnAsync(link, message);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>Écriture sur la connexion ; en cas d'échec, elle est fermée et la lecture passe à la reconnexion.</summary>
    private static async Task WriteOnAsync(LobbyLink link, LobbyMessage message)
    {
        try
        {
            await LobbyProtocol.WriteAsync(link.Stream, message, CancellationToken.None);
        }
        catch (Exception)
        {
            link.Dispose();
        }
    }
}

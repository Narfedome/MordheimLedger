using System.Diagnostics;
using System.Net;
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
/// (Closed) ou à LeaveAsync. L'hôte est cherché à son adresse connue et à celle qu'il annonce (LobbyHostFinder). Ce qu'il envoie pendant la coupure part à son retour.
/// JoinAsync et RejoinAsync rendent un invité qui n'entend encore rien : s'abonner aux événements, puis appeler Listen.</summary>
public sealed class LobbyClient : ILobbyConnection
{
    private static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LeaveTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LastChanceTimeout = TimeSpan.FromSeconds(3);

    /// <summary>Attente d'une annonce de l'hôte, quand son adresse connue ne répond pas à une reprise.</summary>
    private static readonly TimeSpan FindTimeout = TimeSpan.FromSeconds(3);

    private readonly LobbyTimings _timings;
    private readonly LobbyAnnouncementListener? _listen;
    private readonly LobbyOutbox _outbox = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private LobbyLink? _link;
    private volatile bool _connected;
    private volatile bool _leaving;
    private Task? _running;

    /// <summary>L'hôte a dit que la partie est finie pour ce joueur (closed) : réponse à son départ, ou partie fermée.</summary>
    private volatile bool _closedByHost;

    public string PlayerId => Ticket.PlayerId;
    public string HostName => Ticket.HostName;
    public bool IsHost => false;
    public bool IsConnected => _connected;
    public LobbySnapshot State { get; private set; } = LobbySnapshot.Empty;

    /// <summary>De quoi reprendre la place après un relancement de l'appli (WarbandId à 0, voir WithWarband).
    /// Son adresse suit l'hôte : à garder de nouveau après chaque retour (ConnectionChanged).</summary>
    public LobbyRejoinTicket Ticket { get; private set; }

    /// <summary>L'hôte avait déjà commencé la partie quand cet invité est arrivé ou revenu (RejoinAsync).</summary>
    public bool GameStartedOnArrival { get; private set; }

    public event Action<LobbySnapshot>? StateChanged;
    public event Action<LobbyCloseReason>? Closed;
    public event Action<LobbyEvent>? EventReceived;
    public event Action<bool>? ConnectionChanged;

    private LobbyClient(LobbyRejoinTicket ticket, LobbyTimings timings, LobbyAnnouncementListener? listen)
    {
        _listen = listen;
        Ticket = ticket with { WarbandId = 0 };
        _timings = timings;
    }

    /// <summary>Le ticket, avec la bande de l'appli qui joue cette partie.</summary>
    public LobbyRejoinTicket WithWarband(int warbandId) => Ticket with { WarbandId = warbandId };

    /// <param name="listen">Écoute des annonces, pour retrouver un hôte qui a changé d'adresse ; null : adresse connue
    /// seulement.</param>
    public static async Task<LobbyClient> JoinAsync(LobbyAddress address, string playerName, LobbyTimings? timings = null,
        LobbyAnnouncementListener? listen = null, CancellationToken cancellationToken = default)
    {
        var hello = new LobbyMessage { Type = "hello", Token = address.Code, Name = playerName };
        var (link, welcome) = await HandshakeAsync(address.Host, address.Port, hello, JoinTimeout, cancellationToken);
        if (welcome is not { PlayerId: { } playerId, RejoinToken: { } rejoinToken })
        {
            link.Dispose();
            throw new LobbyJoinException(LobbyCloseReason.ConnectionLost);
        }
        var ticket = new LobbyRejoinTicket(address.Host, address.Port, address.Code, playerId, rejoinToken, welcome.Name ?? string.Empty,
            WarbandId: 0);
        var client = new LobbyClient(ticket, timings ?? LobbyTimings.Default, listen);
        await client.StartAsync(link, welcome);
        return client;
    }

    /// <summary>Reprend sa place dans une partie (appli relancée). Lève LobbyJoinException si l'hôte refuse (joueur parti
    /// ou retiré, partie fermée) ou reste injoignable, à son adresse connue comme à celle qu'il annonce.</summary>
    public static async Task<LobbyClient> RejoinAsync(LobbyRejoinTicket ticket, LobbyTimings? timings = null,
        LobbyAnnouncementListener? listen = null, CancellationToken cancellationToken = default)
    {
        var hello = RejoinHello(ticket, ack: 0);
        using var finder = new LobbyHostFinder(listen, ticket.Code);
        LobbyLink link;
        LobbyMessage welcome;
        try
        {
            (link, welcome) = await HandshakeAsync(ticket.Host, ticket.Port, hello, JoinTimeout, cancellationToken);
        }
        catch (LobbyJoinException ex) when (ex.Reason == LobbyCloseReason.ConnectionLost && listen is not null)
        {
            await finder.WaitForAnnouncementAsync(FindTimeout, cancellationToken);
            var candidates = finder.Candidates(ticket);
            if (candidates.Count == 1) throw;
            ticket = ticket with { Host = candidates[1].Host, Port = candidates[1].Port };
            (link, welcome) = await HandshakeAsync(ticket.Host, ticket.Port, hello, JoinTimeout, cancellationToken);
        }
        var client = new LobbyClient(ticket with { HostName = welcome.Name ?? ticket.HostName }, timings ?? LobbyTimings.Default, listen);
        await client.StartAsync(link, welcome);
        return client;
    }

    private static LobbyMessage RejoinHello(LobbyRejoinTicket ticket, long ack) =>
        new() { Type = "hello", Token = ticket.Code, PlayerId = ticket.PlayerId, RejoinToken = ticket.Token, Ack = ack };

    /// <summary>Connexion, échange de clés et hello, jusqu'au welcome. LobbyJoinException : refus (raison de l'hôte),
    /// appareil sans AES-GCM (EncryptionUnsupported) ou injoignable (ConnectionLost, pour toute autre erreur) ;
    /// OperationCanceledException si cancellationToken est annulé.</summary>
    private static async Task<(LobbyLink Link, LobbyMessage Welcome)> HandshakeAsync(string host, int port, LobbyMessage hello,
        TimeSpan timeout, CancellationToken cancellationToken, TimeSpan? connectTimeout = null)
    {
        var client = new TcpClient(AddressFamily.InterNetwork);
        LobbyLink? link = null;
        try
        {
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            attempt.CancelAfter(timeout);
            using (var connecting = CancellationTokenSource.CreateLinkedTokenSource(attempt.Token))
            {
                connecting.CancelAfter(connectTimeout ?? timeout);
                if (LobbyAddress.LocalAddressFor(host, LobbyAddress.LocalNetworks()) is { } local) client.Client.Bind(new IPEndPoint(local, 0));
                await client.ConnectAsync(host, port, connecting.Token);
            }
            link = await LobbyLink.EstablishAsync(client, isHost: false, attempt.Token);
            await link.SendAsync(hello, attempt.Token);
            var reply = await link.ReadAsync(attempt.Token);
            if (reply is { Type: "welcome" }) return (link, reply);
            throw new LobbyJoinException(reply?.Reason ?? LobbyCloseReason.ConnectionLost);
        }
        catch (LobbyJoinException)
        {
            LobbyLink.Close(client, link);
            throw;
        }
        catch (LobbyEncryptionUnsupportedException ex)
        {
            LobbyLink.Close(client, link);
            throw new LobbyJoinException(LobbyCloseReason.EncryptionUnsupported, ex);
        }
        catch (Exception ex)
        {
            // Toute autre erreur (réseau, clé ou trame invalide, délai) : cet essai échoue, l'hôte est vu injoignable.
            LobbyLink.Close(client, link);
            cancellationToken.ThrowIfCancellationRequested();
            throw new LobbyJoinException(LobbyCloseReason.ConnectionLost, ex);
        }
    }

    private async Task StartAsync(LobbyLink link, LobbyMessage welcome)
    {
        await AttachAsync(link, welcome.Ack ?? 0);
        GameStartedOnArrival = welcome.Started == true;
        _connected = true;
    }

    /// <summary>Commence à lire l'hôte, une fois les événements abonnés. Rien n'est lu avant, donc rien n'est perdu ni
    /// accusé reçu : ce que l'hôte a déjà envoyé (état, messages gardés pendant une absence, fermeture) est levé maintenant,
    /// dans l'ordre. Aucun signal de présence avant non plus : si l'hôte coupe entre-temps pour silence, l'invité reprend
    /// sa place et l'hôte renvoie.</summary>
    public void Listen()
    {
        if (_running is not null || _link is not { } link) return;
        _running = RunAsync(link);
    }

    public Task SetWarbandAsync(string packageJson, LobbyWarbandSummary summary) =>
        SendKeptAsync(new LobbyMessage { Type = "warband", Package = packageJson, Summary = summary });

    public Task SendEventAsync(string? to, string kind, string payload) =>
        SendKeptAsync(new LobbyMessage { Type = "relay", Event = new LobbyEvent(PlayerId, to, kind, payload) });

    /// <summary>Quitte la partie : l'hôte libère la place, répond (closed) puis ferme la connexion. Rien n'est fermé ici avant
    /// (LeaveTimeout au plus) : des données de l'hôte pas encore lues feraient de la fermeture une coupure sèche, et l'hôte
    /// pourrait perdre l'annonce et les messages juste avant. Pendant une coupure, ou sans cette réponse (une fermeture seule
    /// peut dater d'avant l'annonce : l'hôte avait coupé pour silence), un dernier essai
    /// court (LastChanceTimeout) reprend la place le temps d'annoncer le départ ; hôte injoignable = départ local
    /// seulement, sans erreur. Annonce arrivée malgré l'échec : la place n'existe plus, l'hôte refuse ce dernier essai.</summary>
    public async Task LeaveAsync()
    {
        if (_leaving) return;
        _leaving = true;
        _connected = false;
        LobbyLink? told = null;
        using (var timeout = new CancellationTokenSource(LeaveTimeout))
        {
            try
            {
                await _writeLock.WaitAsync(timeout.Token);
                try
                {
                    if (_link is { } link)
                    {
                        await link.SendAsync(new LobbyMessage { Type = "leave" }, timeout.Token);
                        told = link;
                    }
                }
                finally
                {
                    _writeLock.Release();
                }
                // Une seule lecture à la fois : celle de Listen si elle a commencé, la nôtre sinon.
                if (told is not null) await (_running ?? ServeAsync(told)).WaitAsync(timeout.Token);
            }
            catch (Exception)
            {
                // Connexion perdue pendant l'annonce, ou hôte muet : dernier essai ci-dessous.
            }
        }
        _cts.Cancel();
        _link?.Dispose();
        if (!_closedByHost) await AnnounceLeaveDuringCutAsync();
    }

    /// <summary>Lâche la connexion sans quitter la partie : l'hôte voit une coupure et garde la place, que le ticket permet de
    /// reprendre. Aucun événement n'est levé ensuite.</summary>
    public void Drop()
    {
        if (_leaving) return;
        _leaving = true;
        _connected = false;
        _cts.Cancel();
        _link?.Dispose();
    }

    /// <summary>Dernière connexion, le temps de renvoyer à l'hôte ce qu'il n'a pas reçu et de lui dire que ce joueur part
    /// (hello de retour, messages en attente, puis leave), jusqu'à ce que l'hôte ferme la connexion : la place est alors
    /// libérée.</summary>
    private async Task AnnounceLeaveDuringCutAsync()
    {
        using var budget = new CancellationTokenSource(LastChanceTimeout);
        try
        {
            var hello = RejoinHello(Ticket, _outbox.LastReceived);
            var (link, welcome) = await HandshakeAsync(Ticket.Host, Ticket.Port, hello, LastChanceTimeout, budget.Token);
            try
            {
                foreach (var missed in _outbox.Resume(welcome.Ack ?? 0)) await link.SendAsync(missed, budget.Token);
                await link.SendAsync(new LobbyMessage { Type = "leave" }, budget.Token);
                while (await link.ReadAsync(budget.Token) is not null)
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
        await Task.Yield(); // _running est posé avant le premier événement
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
                var message = await link.ReadAsync(_cts.Token);
                if (message is null) return null;
                if (message.Type == "closed")
                {
                    _closedByHost = true;
                    return message.HostDataReplaced == true ? LobbyCloseReason.HostDataReplaced : message.Reason ?? LobbyCloseReason.HostClosed;
                }
                // Départ annoncé : on lit seulement jusqu'à la réponse de l'hôte.
                if (_leaving) continue;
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
                // Rien après « je pars » : l'hôte ne lit plus.
                await link.PingIfIdleAsync(_writeLock, () => _leaving ? null : _link, _outbox);
            }
        }
        catch (OperationCanceledException)
        {
            // Connexion terminée.
        }
    }

    /// <summary>Retente de reprendre la place jusqu'au retour (la nouvelle connexion), au départ, à un refus ou à une partie
    /// que l'hôte ne tient plus (null).</summary>
    private async Task<LobbyLink?> ReconnectAsync()
    {
        using var finder = new LobbyHostFinder(_listen, Ticket.Code);
        var timeout = _timings.SilenceTimeout < JoinTimeout ? _timings.SilenceTimeout : JoinTimeout;
        Stopwatch? refused = null;
        while (!_leaving)
        {
            try
            {
                await Task.Delay(_timings.RetryDelay, _cts.Token);
                var nothingListens = true;
                foreach (var address in finder.Candidates(Ticket))
                {
                    try
                    {
                        var hello = RejoinHello(Ticket, _outbox.LastReceived);
                        var (link, welcome) = await HandshakeAsync(address.Host, address.Port, hello, timeout, _cts.Token,
                            _timings.ConnectTimeout);
                        Ticket = Ticket with { Host = address.Host, Port = address.Port };
                        await AttachAsync(link, welcome.Ack ?? 0);
                        return link;
                    }
                    catch (LobbyJoinException ex) when (ex.Reason == LobbyCloseReason.ConnectionLost)
                    {
                        // Hôte injoignable à cette adresse : la suivante, puis nouvel essai.
                        nothingListens &= ex.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused };
                    }
                }
                if (!nothingListens || finder.Heard) refused = null;
                else if ((refused ??= Stopwatch.StartNew()).Elapsed >= _timings.HostGoneAfter)
                {
                    Finish(LobbyCloseReason.HostClosed);
                    return null;
                }
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (LobbyJoinException ex)
            {
                Finish(ex.Reason);
                return null;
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
            foreach (var missed in _outbox.Resume(ack)) await link.WriteOrCloseAsync(missed, CancellationToken.None);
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
            if (_link is { } link) await link.WriteOrCloseAsync(message, CancellationToken.None);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}

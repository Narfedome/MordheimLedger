using System.Net;
using System.Net.Sockets;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Ce que l'appli voit d'une partie connectée, qu'elle en soit l'hôte ou un invité.</summary>
public interface ILobbyConnection : IAsyncDisposable
{
    string PlayerId { get; }
    bool IsHost { get; }

    /// <summary>Nom du joueur qui tient la partie (chez l'hôte, le sien).</summary>
    string HostName { get; }
    LobbySnapshot State { get; }

    /// <summary>Faux pendant une coupure d'un invité, qui retente seul de reprendre sa place. Toujours vrai chez l'hôte.</summary>
    bool IsConnected { get; }

    /// <summary>Connexion perdue (false) ou retrouvée (true) par un invité (sur un thread du réseau). Jamais levé chez
    /// l'hôte.</summary>
    event Action<bool>? ConnectionChanged;

    /// <summary>Nouvel état diffusé par l'hôte (sur un thread du réseau).</summary>
    event Action<LobbySnapshot>? StateChanged;

    /// <summary>Partie terminée pour cet appareil : fermée par l'hôte, ou retour refusé (joueur retiré, partie
    /// disparue) (sur un thread du réseau). Pas levé pour une simple coupure, ni quand l'appareil la quitte lui-même.</summary>
    event Action<LobbyCloseReason>? Closed;

    /// <summary>Bande choisie par ce joueur : paquet d'échange (ExchangeArchive.ToJson) et résumé pour la salle d'attente.</summary>
    Task SetWarbandAsync(string packageJson, LobbyWarbandSummary summary);

    /// <summary>Quitter la partie (l'hôte la ferme pour tous).</summary>
    Task LeaveAsync();

    /// <summary>Envoie un message à un joueur (to) ou à tous les autres (to null). From est rempli avec PlayerId.</summary>
    Task SendEventAsync(string? to, string kind, string payload);

    /// <summary>Message reçu d'un autre joueur (sur un thread du réseau).</summary>
    event Action<LobbyEvent>? EventReceived;
}

/// <summary>Hôte d'une partie connectée (v2, lot 4a) : écoute en TCP sur le réseau local, accepte jusqu'à 3 invités qui
/// présentent le bon code, diffuse l'état complet (joueurs, bandes, partie commencée) à chaque changement, et annonce la
/// partie en UDP (LobbyDiscovery). Sans serveur : l'hôte est l'un des appareils de la table.
/// Partie résiliente : un invité coupé (erreur ou silence) garde sa place, marquée déconnectée, sans limite de temps ; les
/// messages qui lui sont adressés l'attendent et lui sont remis à son retour, reconnu par le jeton remis à son arrivée.
/// Seuls son départ (leave), son retrait par l'hôte (RemoveAsync) ou la fermeture de la partie libèrent sa place. Un
/// joueur retiré qui revient avec son jeton est refusé (Removed). Un joueur parti l'est aussi (Left) une fois la partie
/// commencée ; avant, il est oublié et peut revenir comme nouveau joueur.</summary>
public sealed class LobbyHost : ILobbyConnection
{
    public const int MaxPlayers = 4;
    private const string HostPlayerId = "host";
    private static readonly TimeSpan HelloTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ClosingTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Place d'un invité, gardée pendant ses coupures. Link null tant qu'il est déconnecté.</summary>
    private sealed class Seat(string id, string rejoinToken)
    {
        public string Id { get; } = id;
        public string RejoinToken { get; } = rejoinToken;
        public SemaphoreSlim WriteLock { get; } = new(1, 1);
        public LobbyOutbox Outbox { get; } = new();
        public LobbyLink? Link { get; set; }
    }

    private readonly TcpListener _listener;
    private readonly LobbyTimings _timings;
    private readonly CancellationTokenSource _cts = new();
    private readonly Lock _gate = new();
    private readonly List<Seat> _seats = [];
    private readonly List<LobbyPlayer> _players = [];
    private readonly Dictionary<string, string> _packages = new(StringComparer.Ordinal);

    /// <summary>Joueurs retirés, ou partis après le début de la partie, par Id : jeton et raison du refus à leur retour. Seul
    /// l'hôte retire : rien ne la fait grossir de l'extérieur avant le début.</summary>
    private readonly Dictionary<string, (string RejoinToken, LobbyCloseReason Reason)> _departed = new(StringComparer.Ordinal);
    private bool _started;
    private bool _closed;

    public string Code { get; } = LobbyAddress.NewCode();
    public int Port { get; }
    public string PlayerId => HostPlayerId;
    public bool IsHost => true;
    public string HostName { get; }
    public bool IsConnected => true;
    public LobbySnapshot State { get; private set; } = LobbySnapshot.Empty;

    public event Action<LobbySnapshot>? StateChanged;
    public event Action<LobbyEvent>? EventReceived;

    /// <summary>Jamais levé côté hôte : c'est lui qui ferme.</summary>
    public event Action<LobbyCloseReason>? Closed { add { } remove { } }

    /// <summary>Jamais levé côté hôte : il tient la partie.</summary>
    public event Action<bool>? ConnectionChanged { add { } remove { } }

    private LobbyHost(string hostName, bool announce, LobbyTimings timings)
    {
        HostName = hostName;
        _timings = timings;
        _listener = new TcpListener(IPAddress.Any, 0);
        _listener.Start(MaxPlayers);
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _players.Add(new LobbyPlayer(HostPlayerId, hostName, IsHost: true, Warband: null));
        State = BuildSnapshot();
        _ = AcceptLoopAsync();
        _ = WatchGuestsAsync();
        if (announce)
            _ = LobbyDiscovery.AnnounceAsync(() => new LobbyAnnouncement
            {
                HostName = hostName,
                Code = Code,
                Port = Port,
                PlayerCount = State.Players.Count,
                Started = State.Started,
            }, _cts.Token);
    }

    /// <summary>Ouvre une partie sur un port libre choisi par le système (il voyage dans le QR et l'annonce).</summary>
    /// <param name="announce">Faux en test : pas de diffusion UDP.</param>
    /// <param name="timings">Délais de la présence ; LobbyTimings.Default si null.</param>
    public static LobbyHost Start(string hostName, bool announce = true, LobbyTimings? timings = null) =>
        new(hostName, announce, timings ?? LobbyTimings.Default);

    /// <summary>Adresse à mettre dans le QR, sur le premier réseau local de l'appareil (null si aucun).</summary>
    public LobbyAddress? AddressOnLocalNetwork() =>
        LobbyAddress.LocalNetworks().FirstOrDefault() is { Address: { } address } ? new LobbyAddress(address.ToString(), Port, Code) : null;

    public Task SetWarbandAsync(string packageJson, LobbyWarbandSummary summary) => SetWarbandAsync(HostPlayerId, packageJson, summary);

    /// <summary>Lancement de la partie : plus personne de nouveau ne peut rejoindre (les retours restent acceptés).</summary>
    public Task StartGameAsync()
    {
        lock (_gate) _started = true;
        return BroadcastAsync();
    }

    /// <summary>Retire un invité déconnecté (« Retirer ») : sa place, sa bande et les messages qui l'attendaient sont
    /// oubliés, et son retour est refusé (Removed). Faux, sans effet, si le joueur est connecté ou inconnu.</summary>
    public async Task<bool> RemoveAsync(string playerId)
    {
        lock (_gate)
        {
            var seat = _seats.FirstOrDefault(s => s.Id == playerId);
            if (_closed || seat is not { Link: null }) return false;
            ForgetSeat(seat, LobbyCloseReason.Removed);
        }
        await BroadcastAsync();
        return true;
    }

    public Task LeaveAsync() => CloseAsync(dataReplaced: false);

    /// <summary>Ferme la partie pour tous.</summary>
    /// <param name="dataReplaced">L'hôte réinitialise ou restaure ses données : dit aux invités.</param>
    public async Task CloseAsync(bool dataReplaced)
    {
        List<Seat> seats;
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            seats = [.. _seats];
        }
        using (var closing = new CancellationTokenSource(ClosingTimeout))
        {
            var closed = new LobbyMessage { Type = "closed", Reason = LobbyCloseReason.HostClosed, HostDataReplaced = dataReplaced ? true : null };
            foreach (var seat in seats) await WriteAsync(seat, closed, closing.Token);
        }
        _cts.Cancel();
        _listener.Stop();
        foreach (var seat in seats) seat.Link?.Dispose();
    }

    public async ValueTask DisposeAsync() => await LeaveAsync();

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token);
            }
            catch (Exception) when (_cts.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }
            _ = HandleConnectionAsync(client);
        }
    }

    /// <summary>Signal de présence vers chaque invité connecté, et coupure de ceux dont rien n'est arrivé depuis
    /// SilenceTimeout (leur boucle de lecture les marque alors déconnectés).</summary>
    private async Task WatchGuestsAsync()
    {
        using var timer = new PeriodicTimer(_timings.PingInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(_cts.Token))
            {
                List<(Seat Seat, LobbyLink Link)> linked;
                lock (_gate) linked = [.. _seats.Where(s => s.Link is not null).Select(s => (s, s.Link!))];
                foreach (var (seat, link) in linked)
                {
                    if (link.SilentFor(_timings.SilenceTimeout)) link.Dispose();
                    else _ = link.PingIfIdleAsync(seat.WriteLock, () => seat.Link, seat.Outbox);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Partie fermée.
        }
    }

    /// <summary>Échange de clés, hello, puis la vie de la connexion. Un appareil d'une autre version (v2 ne chiffre pas)
    /// échoue à l'échange de clés : connexion fermée, sans effet sur la partie.</summary>
    private async Task HandleConnectionAsync(TcpClient client)
    {
        LobbyLink? link = null;
        Seat? seat = null;
        try
        {
            using var helloTimeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            helloTimeout.CancelAfter(HelloTimeout);
            link = await LobbyLink.EstablishAsync(client, isHost: true, helloTimeout.Token);
            var hello = await link.ReadAsync(helloTimeout.Token);
            if (hello is not { Type: "hello" })
            {
                link.Dispose();
                return;
            }

            LobbyCloseReason? refusal;
            LobbyLink? replaced = null;
            lock (_gate)
            {
                refusal = Admit(hello, out seat);
                if (seat is not null) replaced = seat.Link;
            }
            if (seat is not null && refusal is null)
            {
                // Retour alors que l'ancienne connexion est encore tenue (à moitié ouverte) : une seule place, la nouvelle.
                replaced?.Dispose();
                refusal = await AttachAsync(seat, link, hello.Ack ?? 0);
            }
            if (refusal is not null || seat is null)
            {
                await link.WriteOrCloseAsync(new LobbyMessage { Type = "reject", Reason = refusal ?? LobbyCloseReason.WrongCode }, _cts.Token);
                link.Dispose();
                return;
            }
            await BroadcastAsync();

            var left = await ReadGuestAsync(seat, link);
            if (left) await RemoveSeatAsync(seat);
            else await MarkDisconnectedAsync(seat, link);
        }
        catch (Exception) when (_cts.IsCancellationRequested)
        {
            LobbyLink.Close(client, link);
        }
        catch (Exception)
        {
            // Connexion coupée (Wi-Fi perdu, appli fermée, silence, trame qui ne s'ouvre pas) : la place reste, en
            // attente du retour.
            if (seat is null || link is null) LobbyLink.Close(client, link);
            else await MarkDisconnectedAsync(seat, link);
        }
    }

    /// <summary>Refus (raison) ou place de ce joueur : nouvelle place, ou la sienne s'il revient avec son jeton.</summary>
    private LobbyCloseReason? Admit(LobbyMessage hello, out Seat? seat)
    {
        seat = null;
        if (_closed || hello.ProtocolVersion != LobbyProtocol.Version || hello.Token != Code) return LobbyCloseReason.WrongCode;
        if (hello.PlayerId is { } returningId)
        {
            // Retour : ni « partie commencée » ni « pleine », la place est déjà là. Joueur parti ou retiré = refus définitif.
            seat = _seats.FirstOrDefault(s => s.Id == returningId && LobbyProtocol.SameRejoinToken(s.RejoinToken, hello.RejoinToken));
            if (seat is not null) return null;
            return _departed.TryGetValue(returningId, out var departed) && LobbyProtocol.SameRejoinToken(departed.RejoinToken, hello.RejoinToken)
                ? departed.Reason
                : LobbyCloseReason.WrongCode;
        }
        if (_started) return LobbyCloseReason.AlreadyStarted;
        if (_players.Count >= MaxPlayers) return LobbyCloseReason.Full;
        seat = new Seat(Guid.NewGuid().ToString("N")[..8], LobbyProtocol.NewRejoinToken());
        _seats.Add(seat);
        _players.Add(new LobbyPlayer(seat.Id, string.IsNullOrWhiteSpace(hello.Name) ? "?" : hello.Name.Trim(), IsHost: false, Warband: null));
        return null;
    }

    /// <summary>Branche la connexion sur la place : welcome, les messages qu'il n'a pas reçus (ack = dernier reçu selon
    /// lui), dans l'ordre, puis l'état courant. L'état en dernier : il dit absent un joueur parti pendant la coupure, dont
    /// les messages gardés doivent être lus avant. Sous le verrou d'écriture, pour qu'aucun nouveau message ne les double.
    /// Raison du refus si la place a été libérée depuis l'admission (retrait ou départ concurrent), null sinon.</summary>
    private async Task<LobbyCloseReason?> AttachAsync(Seat seat, LobbyLink link, long ack)
    {
        await seat.WriteLock.WaitAsync();
        try
        {
            bool started;
            lock (_gate)
            {
                if (!_seats.Contains(seat))
                    return _departed.TryGetValue(seat.Id, out var departed) ? departed.Reason : LobbyCloseReason.WrongCode;
                seat.Link = link;
                SetConnected(seat.Id, true);
                State = BuildSnapshot();
                started = _started;
            }
            var welcome = new LobbyMessage
            {
                Type = "welcome",
                PlayerId = seat.Id,
                RejoinToken = seat.RejoinToken,
                Name = HostName,
                Ack = seat.Outbox.LastReceived,
                Started = started,
            };
            await link.WriteOrCloseAsync(welcome, _cts.Token);
            foreach (var missed in seat.Outbox.Resume(ack)) await link.WriteOrCloseAsync(missed, _cts.Token);
            LobbySnapshot snapshot;
            lock (_gate) snapshot = State;
            await link.WriteOrCloseAsync(new LobbyMessage { Type = "state", Snapshot = snapshot }, _cts.Token);
            return null;
        }
        finally
        {
            seat.WriteLock.Release();
        }
    }

    /// <summary>Lit les messages de l'invité jusqu'à la fin de la connexion. Vrai s'il a quitté la partie.</summary>
    private async Task<bool> ReadGuestAsync(Seat seat, LobbyLink link)
    {
        while (!_cts.IsCancellationRequested)
        {
            var message = await link.ReadAsync(_cts.Token);
            if (message is null) return false;
            if (message.Type == "leave") return true;
            if (message.Type == "ping")
            {
                seat.Outbox.Acknowledge(message.Ack ?? 0);
                continue;
            }
            // Déjà reçu avant la coupure (renvoyé faute d'accusé de réception) : ignoré.
            if (message.Seq is { } seq && !seat.Outbox.Accept(seq)) continue;
            if (message is { Type: "warband", Package: { } package, Summary: { } summary })
                await SetWarbandAsync(seat.Id, package, summary);
            else if (message is { Type: "relay", Event: { } relayed })
                await RouteAsync(relayed with { From = seat.Id });
        }
        return false;
    }

    private async Task MarkDisconnectedAsync(Seat seat, LobbyLink link)
    {
        link.Dispose();
        lock (_gate)
        {
            // Connexion déjà remplacée par un retour, ou place libérée : rien à signaler.
            if (_closed || seat.Link != link) return;
            seat.Link = null;
            SetConnected(seat.Id, false);
        }
        await BroadcastAsync();
    }

    /// <summary>Départ annoncé : la place est libérée, et l'invité, qui attend cette réponse pour fermer, le sait.</summary>
    private async Task RemoveSeatAsync(Seat seat)
    {
        LobbyLink? link;
        lock (_gate)
        {
            if (_closed || !_seats.Contains(seat)) return;
            link = seat.Link;
            ForgetSeat(seat, LobbyCloseReason.Left);
        }
        using (var closing = new CancellationTokenSource(ClosingTimeout))
            await WriteAsync(seat, new LobbyMessage { Type = "closed", Reason = LobbyCloseReason.Left }, closing.Token);
        link?.Dispose();
        await BroadcastAsync();
    }

    /// <summary>Libère la place (sa file de messages part avec elle) et retient le refus à opposer à son retour, sauf pour un
    /// départ volontaire avant le début de la partie : ce joueur est oublié complètement. Sous _gate.</summary>
    private void ForgetSeat(Seat seat, LobbyCloseReason reason)
    {
        _seats.Remove(seat);
        _players.RemoveAll(p => p.Id == seat.Id);
        _packages.Remove(seat.Id);
        if (_started || reason == LobbyCloseReason.Removed) _departed[seat.Id] = (seat.RejoinToken, reason);
    }

    /// <summary>Sous _gate.</summary>
    private void SetConnected(string playerId, bool connected)
    {
        var index = _players.FindIndex(p => p.Id == playerId);
        if (index >= 0) _players[index] = _players[index] with { Connected = connected };
    }

    private Task SetWarbandAsync(string playerId, string packageJson, LobbyWarbandSummary summary)
    {
        lock (_gate)
        {
            var index = _players.FindIndex(p => p.Id == playerId);
            if (index < 0) return Task.CompletedTask;
            _players[index] = _players[index] with { Warband = summary };
            _packages[playerId] = packageJson;
        }
        return BroadcastAsync();
    }

    public Task SendEventAsync(string? to, string kind, string payload) => RouteAsync(new LobbyEvent(HostPlayerId, to, kind, payload));

    /// <summary>Remet un message à son destinataire (ou à tous sauf l'expéditeur) : l'hôte le lève chez lui, l'envoie aux
    /// invités concernés - gardé pour un invité déconnecté jusqu'à son retour.</summary>
    private async Task RouteAsync(LobbyEvent message)
    {
        List<Seat> targets;
        lock (_gate)
        {
            if (_closed) return;
            targets = _seats.Where(s => s.Id != message.From && (message.To is null || message.To == s.Id)).ToList();
        }
        if (message.From != HostPlayerId && (message.To is null || message.To == HostPlayerId))
            EventReceived?.Invoke(message);
        foreach (var seat in targets)
            await SendKeptAsync(seat, new LobbyMessage { Type = "relay", Event = message });
    }

    private LobbySnapshot BuildSnapshot() => new([.. _players], _started, new Dictionary<string, string>(_packages, StringComparer.Ordinal));

    private async Task BroadcastAsync()
    {
        LobbySnapshot snapshot;
        List<Seat> seats;
        lock (_gate)
        {
            if (_closed) return;
            snapshot = State = BuildSnapshot();
            seats = [.. _seats];
        }
        StateChanged?.Invoke(snapshot);
        foreach (var seat in seats)
            await SendStateAsync(seat);
    }

    /// <summary>Envoie l'état le plus récent au moment de l'écriture : deux diffusions simultanées n'envoient jamais un état
    /// plus ancien après un plus récent.</summary>
    private async Task SendStateAsync(Seat seat)
    {
        await seat.WriteLock.WaitAsync();
        try
        {
            LobbyLink? link;
            LobbySnapshot snapshot;
            lock (_gate)
            {
                link = seat.Link;
                snapshot = State;
            }
            if (link is not null) await link.WriteOrCloseAsync(new LobbyMessage { Type = "state", Snapshot = snapshot }, CancellationToken.None);
        }
        finally
        {
            seat.WriteLock.Release();
        }
    }

    /// <summary>Message gardé jusqu'à son accusé de réception : envoyé tout de suite si l'invité est là, à son retour sinon.
    /// Celui d'un autre invité est ignoré au-delà des bornes de LobbyOutbox.TryAddRelayed.</summary>
    private async Task SendKeptAsync(Seat seat, LobbyMessage message)
    {
        await seat.WriteLock.WaitAsync();
        try
        {
            if (message.Event?.From == HostPlayerId) seat.Outbox.Add(message);
            else if (!seat.Outbox.TryAddRelayed(message)) return;
            LobbyLink? link;
            lock (_gate) link = seat.Link;
            if (link is not null) await link.WriteOrCloseAsync(message, CancellationToken.None);
        }
        finally
        {
            seat.WriteLock.Release();
        }
    }

    private static async Task WriteAsync(Seat seat, LobbyMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await seat.WriteLock.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        try
        {
            if (seat.Link is { } link) await link.WriteOrCloseAsync(message, cancellationToken);
        }
        finally
        {
            seat.WriteLock.Release();
        }
    }
}

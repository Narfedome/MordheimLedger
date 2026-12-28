using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests.Lobby;

/// <summary>Tests réseau sensibles aux délais : jamais en même temps que le reste de la suite, dont la charge suspend le
/// processus de test pendant près d'une seconde (faux silences).</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LobbyNetworkCollection
{
    public const string Name = "Réseau de la partie connectée";
}

/// <summary>Partie connectée résiliente : coupures, silences, retours avec jeton. Un hôte sur cette machine, ses invités
/// passent par un CuttableRelay que le test coupe, gèle ou ralentit.</summary>
[Collection(LobbyNetworkCollection.Name)]
public class LobbyResilienceTests : IAsyncLifetime
{
    private static readonly LobbyTimings Fast = new(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(50));

    private LobbyHost _host = null!;
    private readonly List<IAsyncDisposable> _owned = [];

    public Task InitializeAsync()
    {
        _host = StartHost(Fast);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        for (var i = _owned.Count - 1; i >= 0; i--) await _owned[i].DisposeAsync();
        await _host.DisposeAsync();
    }

    private static LobbyHost StartHost(LobbyTimings timings) => LobbyHost.Start("Cyril", announce: false, timings: timings);

    private CuttableRelay Relay()
    {
        var relay = new CuttableRelay(_host.Port);
        _owned.Add(relay);
        return relay;
    }

    private async Task<LobbyClient> JoinAsync(string name, CuttableRelay? relay = null, LobbyTimings? timings = null)
    {
        var client = await LobbyClient.JoinAsync(new LobbyAddress("127.0.0.1", relay?.Port ?? _host.Port, _host.Code), name, timings ?? Fast);
        _owned.Add(client);
        client.Listen();
        return client;
    }

    private async Task<LobbyClient> RejoinAsync(LobbyRejoinTicket ticket)
    {
        var client = await RejoinWithoutListeningAsync(ticket);
        client.Listen();
        return client;
    }

    private async Task<LobbyClient> RejoinWithoutListeningAsync(LobbyRejoinTicket ticket)
    {
        var client = await LobbyClient.RejoinAsync(ticket, Fast);
        _owned.Add(client);
        return client;
    }

    private LobbyPlayer? HostSees(string playerId) => _host.State.Players.SingleOrDefault(p => p.Id == playerId);

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        for (var waited = 0; waited < timeoutMs && !condition(); waited += 20) await Task.Delay(20);
        Assert.True(condition(), "état attendu non atteint");
    }

    private static LobbyWarbandSummary Summary(string name) => new(name, "Skavens", 9, 112);

    /// <summary>Transfert lent : 3 s de silence toléré, au-dessus des pauses du processus de test (jusqu'à 0,94 s mesurées).</summary>
    private static readonly LobbyTimings SlowTransferTimings =
        new(TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(3), TimeSpan.FromMilliseconds(100));

    private const int SlowTransferBytesPerSecond = 20_000;

    /// <summary>200 000 octets à 20 000 octets/s : dix secondes de transfert dans chaque sens, plus de 3 × SilenceTimeout.</summary>
    private static string SlowTransferPackage() => new('x', 200_000);

    [Fact]
    public async Task CutGuest_IsShownDisconnected_ThenReturnsToSamePlace()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        await marc.SetWarbandAsync("{\"marc\":1}", Summary("Les Rats du Puits"));
        await WaitUntilAsync(() => HostSees(marc.PlayerId)?.Warband is not null);

        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);

        relay.Restore();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: true } && marc.IsConnected);
        Assert.Single(_host.State.Players, p => p.Id == marc.PlayerId);
        Assert.Equal("Les Rats du Puits", HostSees(marc.PlayerId)!.Warband!.Name);
        Assert.Equal("{\"marc\":1}", _host.State.Packages[marc.PlayerId]);
    }

    [Fact]
    public async Task MessagesSentDuringCut_AreDeliveredOnReturn_BothWays()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var toMarc = new ConcurrentQueue<string>();
        var toHost = new ConcurrentQueue<string>();
        marc.EventReceived += e => toMarc.Enqueue(e.Payload);
        _host.EventReceived += e => toHost.Enqueue(e.Payload);

        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);
        await _host.SendEventAsync(marc.PlayerId, "test", "un");
        await _host.SendEventAsync(marc.PlayerId, "test", "deux");
        await _host.SendEventAsync(null, "test", "à tous");
        await marc.SendEventAsync(_host.PlayerId, "test", "retour");

        relay.Restore();
        await WaitUntilAsync(() => toMarc.Count >= 3 && toHost.Count >= 1);
        await Task.Delay(300); // rien ne doit arriver en double
        Assert.Equal(["un", "deux", "à tous"], toMarc);
        Assert.Equal(["retour"], toHost);
    }

    /// <summary>Appli relancée : les messages gardés par l'hôte arrivent juste après le retour, avant que l'appli n'écoute.
    /// 900 ms : attente au-delà de SilenceTimeout, l'hôte a déjà coupé la connexion.</summary>
    [Theory]
    [InlineData(100)]
    [InlineData(900)]
    public async Task MessagesKeptForReturningGuest_AreHeardOnce_ThenAcknowledged_EvenIfHeListensLate(int listensAfterMs)
    {
        var firstRelay = Relay();
        var marc = await JoinAsync("Marc", firstRelay);
        firstRelay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false });
        await _host.SendEventAsync(marc.PlayerId, "test", "un");
        await _host.SendEventAsync(marc.PlayerId, "test", "deux");
        var secondRelay = Relay();
        var back = await RejoinWithoutListeningAsync(marc.Ticket with { Port = secondRelay.Port });
        await Task.Delay(listensAfterMs);
        var heard = new ConcurrentQueue<string>();
        back.EventReceived += e => heard.Enqueue(e.Payload);

        back.Listen();

        await WaitUntilAsync(() => heard.Count >= 2);
        await Task.Delay(300); // plusieurs PingInterval : l'accusé de réception est parti, rien n'arrive en double
        Assert.Equal(["un", "deux"], heard);

        // Accusés : l'hôte ne les renvoie plus à une appli relancée, qui ne sait rien des précédents.
        secondRelay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false });
        await _host.SendEventAsync(marc.PlayerId, "test", "trois");
        var again = await RejoinWithoutListeningAsync(marc.Ticket with { Port = _host.Port });
        var heardAgain = new ConcurrentQueue<string>();
        again.EventReceived += e => heardAgain.Enqueue(e.Payload);
        again.Listen();
        await WaitUntilAsync(() => !heardAgain.IsEmpty);
        await Task.Delay(300);
        Assert.Equal(["trois"], heardAgain);
    }

    /// <summary>Registre des captifs d'un joueur, branché sur sa connexion comme dans l'appli : un message ou un état reçu
    /// le met à jour, dans l'ordre d'arrivée.</summary>
    private static CaptureLedger Follow(LobbyClient client, CaptureLedger? known = null)
    {
        var ledger = known ?? new CaptureLedger(client.PlayerId);
        client.EventReceived += e => ledger.Apply(e, out _);
        client.StateChanged += state => ledger.KeepOnlyPresent([.. state.Players.Select(p => p.Id)]);
        return ledger;
    }

    private static async Task SendAsync(LobbyClient from, IEnumerable<LobbyOutgoing> outgoing)
    {
        foreach (var message in outgoing) await from.SendEventAsync(message.To, message.Kind, message.Payload);
    }

    /// <summary>Le capteur (Marc) revient de sa coupure : par la même appli, ou relancée (nouveau client, même registre).</summary>
    private async Task<LobbyClient> ReturnAsync(LobbyClient cut, CuttableRelay relay, CaptureLedger ledger, bool relaunched)
    {
        if (!relaunched)
        {
            relay.Restore();
            await WaitUntilAsync(() => cut.IsConnected);
            return cut;
        }
        var back = await RejoinWithoutListeningAsync(cut.Ticket with { Port = _host.Port });
        Follow(back, ledger);
        back.Listen();
        return back;
    }

    /// <summary>Le payeur répond pendant la coupure du capteur, puis quitte la partie : au retour, sa réponse est lue avant
    /// son absence.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptorReturns_AfterPayerAnsweredThenLeft_RansomIsPaid(bool relaunched)
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var julie = await JoinAsync("Julie");
        var held = Follow(marc);
        var mine = Follow(julie);
        await _host.StartGameAsync();
        await SendAsync(julie, mine.Declare(42, marc.PlayerId, "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        await WaitUntilAsync(() => held.Held.Count == 1);
        var id = held.Held[0].Id;
        await SendAsync(marc, held.Offer(id, 40));
        await WaitUntilAsync(() => mine.Find(id)!.Status == CaptureStatus.Offered);
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);
        await SendAsync(julie, mine.Answer(id, accepted: true));
        await julie.LeaveAsync();
        await WaitUntilAsync(() => HostSees(julie.PlayerId) is null);

        var back = await ReturnAsync(marc, relay, held, relaunched);

        await WaitUntilAsync(() => back.State.Players.Count == 2);
        await WaitUntilAsync(() => held.Find(id)!.Status != CaptureStatus.Offered);
        Assert.Equal((CaptureStatus.Accepted, (int?)40), (held.Find(id)!.Status, held.Find(id)!.Amount));
    }

    /// <summary>Un captif déclaré pendant la coupure du capteur, par un joueur qui part ensuite : personne ne répondra plus,
    /// il se règle à la table.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptorReturns_AfterOwnerDeclaredThenLeft_CaptiveGoesToTheTable(bool relaunched)
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var julie = await JoinAsync("Julie");
        var held = Follow(marc);
        var mine = Follow(julie);
        await _host.StartGameAsync();
        await WaitUntilAsync(() => marc.State is { Started: true, Players.Count: 3 });
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);
        await SendAsync(julie, mine.Declare(42, marc.PlayerId, "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        await julie.LeaveAsync();
        await WaitUntilAsync(() => HostSees(julie.PlayerId) is null);

        var back = await ReturnAsync(marc, relay, held, relaunched);

        await WaitUntilAsync(() => back.State.Players.Count == 2 && held.Held.Count == 1);
        await Task.Delay(200);
        Assert.Equal(CaptureStatus.Manual, held.Held[0].Status);
        Assert.Empty(held.AwaitingMe());
    }

    /// <summary>File d'un joueur coupé : bornée en nombre et en taille de message pour ce qu'envoie un autre invité ; l'hôte
    /// peut toujours y écrire, et rien n'est perdu de ce qui a été gardé.</summary>
    [Fact]
    public async Task MessagesKeptForACutGuest_AreBounded()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var julie = await JoinAsync("Julie");
        var toMarc = new ConcurrentQueue<string>();
        marc.EventReceived += e => toMarc.Enqueue(e.Payload);
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);

        await julie.SendEventAsync(marc.PlayerId, "test", new string('x', 20_000));
        for (var i = 1; i <= 520; i++) await julie.SendEventAsync(marc.PlayerId, "test", $"{i}");
        // Lu par l'hôte après tout le reste.
        var last = new TaskCompletionSource();
        _host.EventReceived += _ => last.TrySetResult();
        await julie.SendEventAsync(_host.PlayerId, "test", "fin");
        await last.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await _host.SendEventAsync(marc.PlayerId, "test", "de l'hôte");
        relay.Restore();

        await WaitUntilAsync(() => toMarc.Contains("de l'hôte"));
        Assert.Equal([.. Enumerable.Range(1, 500).Select(i => $"{i}"), "de l'hôte"], toMarc);
    }

    /// <summary>La borne vaut par expéditeur : un joueur qui en envoie trop ne fait pas perdre la réponse d'un autre.</summary>
    [Fact]
    public async Task MessagesKeptForACutGuest_OneSenderFloods_AnotherIsStillHeard()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var julie = await JoinAsync("Julie");
        var lea = await JoinAsync("Léa");
        var toMarc = new ConcurrentQueue<(string From, string Payload)>();
        marc.EventReceived += e => toMarc.Enqueue((e.From, e.Payload));
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);
        var toHost = new ConcurrentQueue<string>();
        _host.EventReceived += e => toHost.Enqueue(e.Payload);

        for (var i = 1; i <= 520; i++) await julie.SendEventAsync(marc.PlayerId, "test", $"{i}");
        await julie.SendEventAsync(_host.PlayerId, "test", "fin");
        await WaitUntilAsync(() => toHost.Count == 1, timeoutMs: 10_000);
        await lea.SendEventAsync(marc.PlayerId, "test", "rançon payée");
        await lea.SendEventAsync(_host.PlayerId, "test", "fin");
        await WaitUntilAsync(() => toHost.Count == 2);
        await _host.SendEventAsync(marc.PlayerId, "test", "de l'hôte");
        relay.Restore();

        await WaitUntilAsync(() => toMarc.Any(m => m.Payload == "de l'hôte"));
        Assert.Equal(500, toMarc.Count(m => m.From == julie.PlayerId));
        Assert.Equal(["rançon payée"], toMarc.Where(m => m.From == lea.PlayerId).Select(m => m.Payload));
    }

    [Fact]
    public async Task SilenceWithoutError_IsDetected()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);

        relay.Freeze();

        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);
    }

    [Fact]
    public async Task SlowLargeMessage_IsNotASilence()
    {
        // Délais plus longs que Fast : le processus de test peut être suspendu près d'une seconde, relais compris.
        await _host.DisposeAsync();
        var timings = SlowTransferTimings;
        _host = StartHost(timings);
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay, timings);
        var hostSawDisconnected = false;
        var marcSawDisconnected = false;
        _host.StateChanged += state => hostSawDisconnected |= state.Players.Any(p => !p.Connected);
        marc.ConnectionChanged += connected => marcSawDisconnected |= !connected;

        relay.Throttle(SlowTransferBytesPerSecond);
        var package = SlowTransferPackage();
        await marc.SetWarbandAsync(package, Summary("Les Rats du Puits"));

        await WaitUntilAsync(() => marc.State.Packages.ContainsKey(marc.PlayerId), timeoutMs: 60_000);
        Assert.False(hostSawDisconnected);
        Assert.False(marcSawDisconnected);
        Assert.True(marc.IsConnected);
    }

    [Fact]
    public async Task Rejoin_WhileOldConnectionHalfOpen_KeepsOnePlace()
    {
        // Silence long : l'hôte tient encore l'ancienne connexion, gelée, quand le joueur revient par une autre.
        await _host.DisposeAsync();
        var patient = new LobbyTimings(TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(50));
        _host = StartHost(patient);
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay, patient);
        await marc.SetWarbandAsync("{\"marc\":1}", Summary("Les Rats du Puits"));
        await WaitUntilAsync(() => HostSees(marc.PlayerId)?.Warband is not null);

        relay.Freeze();
        var back = await RejoinAsync(marc.Ticket with { Port = _host.Port });

        await WaitUntilAsync(() => relay.ClosedByTarget == 1);
        Assert.Equal(marc.PlayerId, back.PlayerId);
        Assert.Single(_host.State.Players, p => p.Id == marc.PlayerId);
        Assert.True(HostSees(marc.PlayerId)!.Connected);
        Assert.Equal("Les Rats du Puits", HostSees(marc.PlayerId)!.Warband!.Name);
        await WaitUntilAsync(() => back.State.Players.Count == 2);
    }

    [Fact]
    public async Task StartedGame_RefusesNewcomers_ButAcceptsRejoin()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        await _host.StartGameAsync();
        await WaitUntilAsync(() => marc.State.Started);

        var late = await Assert.ThrowsAsync<LobbyJoinException>(() => JoinAsync("Retardataire"));
        Assert.Equal(LobbyCloseReason.AlreadyStarted, late.Reason);

        relay.Cut();
        var back = await RejoinAsync(marc.Ticket with { Port = _host.Port });
        Assert.Equal(marc.PlayerId, back.PlayerId);
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: true } && back.State.Started);
    }

    [Fact]
    public async Task Rejoin_WithWrongToken_IsRefused()
    {
        var marc = await JoinAsync("Marc");

        var refused = await Assert.ThrowsAsync<LobbyJoinException>(() => RejoinAsync(marc.Ticket with { Token = new string('0', 32) }));

        Assert.Equal(LobbyCloseReason.WrongCode, refused.Reason);
    }

    /// <summary>Appli tuée dans la salle d'attente : la place est gardée, et l'hôte dit au retour s'il a commencé entre-temps.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GuestCutInWaitingRoom_ComesBack_KnowsWhetherTheGameStarted(bool startedMeanwhile)
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false });
        if (startedMeanwhile) await _host.StartGameAsync();

        var back = await RejoinWithoutListeningAsync(LobbyRejoinTicket.FromJson(marc.WithWarband(7).ToJson())! with { Port = _host.Port });

        Assert.Equal((marc.PlayerId, startedMeanwhile), (back.PlayerId, back.GameStartedOnArrival));
    }

    [Fact]
    public async Task GuestLeftBeforeStart_IsForgotten_RejoinTreatedAsUnknown()
    {
        var marc = await JoinAsync("Marc");
        var ticket = marc.Ticket;

        await marc.LeaveAsync();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is null);

        var refused = await Assert.ThrowsAsync<LobbyJoinException>(() => RejoinAsync(ticket));
        Assert.Equal(LobbyCloseReason.WrongCode, refused.Reason);
    }

    [Fact]
    public async Task GuestLeftAfterStart_CannotRejoinWithToken()
    {
        var marc = await JoinAsync("Marc");
        var ticket = marc.Ticket;
        await _host.StartGameAsync();
        await WaitUntilAsync(() => marc.State.Started);

        await marc.LeaveAsync();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is null);

        var refused = await Assert.ThrowsAsync<LobbyJoinException>(() => RejoinAsync(ticket));
        Assert.Equal(LobbyCloseReason.Left, refused.Reason);
    }

    [Fact]
    public async Task Rejoin_FromTicket_InNewClient_AfterHostClosed_IsRefused()
    {
        var marc = await JoinAsync("Marc");
        await _host.StartGameAsync();
        await WaitUntilAsync(() => marc.State.Started);
        // Appli relancée : seul le ticket gardé en préférences reste.
        var kept = LobbyRejoinTicket.FromJson(marc.WithWarband(7).ToJson())!;

        await _host.LeaveAsync();

        var refused = await Assert.ThrowsAsync<LobbyJoinException>(() => RejoinAsync(kept));
        Assert.Contains(refused.Reason, new[] { LobbyCloseReason.ConnectionLost, LobbyCloseReason.HostClosed });
    }

    [Fact]
    public async Task Remove_DisconnectedGuest_IsGoneForEveryone_AndRefusedOnReturn()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var julie = await JoinAsync("Julie");
        await _host.StartGameAsync();
        await WaitUntilAsync(() => marc.State.Started);
        var closed = new ConcurrentQueue<LobbyCloseReason>();
        marc.Closed += closed.Enqueue;
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);

        Assert.True(await _host.RemoveAsync(marc.PlayerId));

        Assert.Null(HostSees(marc.PlayerId));
        await WaitUntilAsync(() => julie.State.Players.Count == 2 && julie.State.Players.All(p => p.Id != marc.PlayerId));
        relay.Restore();
        await WaitUntilAsync(() => !closed.IsEmpty);
        await Task.Delay(300); // plusieurs RetryDelay : plus aucun essai, plus aucun Closed
        Assert.Equal([LobbyCloseReason.Removed], closed);
        Assert.False(marc.IsConnected);
        Assert.Null(HostSees(marc.PlayerId));
    }

    [Fact]
    public async Task Remove_BeforeStart_RefusedOnReturnAsRemoved()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var ticket = marc.Ticket with { Port = _host.Port };
        var closed = new ConcurrentQueue<LobbyCloseReason>();
        marc.Closed += closed.Enqueue;
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);

        Assert.True(await _host.RemoveAsync(marc.PlayerId));
        relay.Restore();

        await WaitUntilAsync(() => !closed.IsEmpty);
        await Task.Delay(300); // plusieurs RetryDelay : plus aucun essai, plus aucun Closed
        Assert.Equal([LobbyCloseReason.Removed], closed);
        var refused = await Assert.ThrowsAsync<LobbyJoinException>(() => RejoinAsync(ticket));
        Assert.Equal(LobbyCloseReason.Removed, refused.Reason);
    }

    [Fact]
    public async Task Remove_ConnectedGuest_ReturnsFalse()
    {
        var marc = await JoinAsync("Marc");

        Assert.False(await _host.RemoveAsync(marc.PlayerId));
        Assert.False(await _host.RemoveAsync("inconnu"));

        Assert.True(HostSees(marc.PlayerId) is { Connected: true });
        await Task.Delay(200);
        Assert.True(marc.IsConnected);
    }

    [Fact]
    public async Task Remove_NothingDeliveredToRemovedGuest()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        await _host.StartGameAsync();
        await WaitUntilAsync(() => marc.State.Started);
        var ticket = marc.Ticket with { Port = _host.Port };
        var toMarc = new ConcurrentQueue<string>();
        marc.EventReceived += e => toMarc.Enqueue(e.Payload);
        var closed = new ConcurrentQueue<LobbyCloseReason>();
        marc.Closed += closed.Enqueue;
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);
        await _host.SendEventAsync(marc.PlayerId, "test", "rançon proposée");
        await _host.SendEventAsync(null, "test", "à tous");

        await _host.RemoveAsync(marc.PlayerId);
        await _host.SendEventAsync(null, "test", "après le retrait");
        relay.Restore();

        await WaitUntilAsync(() => !closed.IsEmpty);
        var refused = await Assert.ThrowsAsync<LobbyJoinException>(() => RejoinAsync(ticket));
        Assert.Equal(LobbyCloseReason.Removed, refused.Reason);
        await Task.Delay(300);
        Assert.Empty(toMarc);
    }

    [Fact]
    public async Task CutGuest_RefusedOnRetry_IsClosedOnce()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        await _host.StartGameAsync();
        await WaitUntilAsync(() => marc.State.Started);
        var closed = new ConcurrentQueue<LobbyCloseReason>();
        marc.Closed += closed.Enqueue;

        relay.Cut();
        await WaitUntilAsync(() => !marc.IsConnected);
        // Sa place est libérée pendant la coupure : un autre appareil avec le même ticket la reprend puis quitte la partie.
        var other = await RejoinAsync(marc.Ticket with { Port = _host.Port });
        await other.LeaveAsync();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is null);
        relay.Restore();

        await WaitUntilAsync(() => !closed.IsEmpty);
        await Task.Delay(300); // plusieurs RetryDelay : plus aucun Closed
        Assert.Equal([LobbyCloseReason.Left], closed);
        Assert.False(marc.IsConnected);
        Assert.Single(_host.State.Players);
    }

    [Fact]
    public async Task LeaveDuringCut_AnnouncesDeparture_WhenHostReachable()
    {
        // Prochain essai de reconnexion lointain : le départ arrive pendant que l'invité attend encore.
        var waiting = Fast with { RetryDelay = TimeSpan.FromSeconds(30) };
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay, waiting);
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);

        relay.Restore();
        await marc.LeaveAsync();

        await WaitUntilAsync(() => HostSees(marc.PlayerId) is null);
    }

    /// <summary>Réponse donnée pendant la coupure, puis « Quitter » : l'hôte la reçoit avant le départ, une seule fois.</summary>
    [Fact]
    public async Task LeaveDuringCut_DeliversPendingMessagesFirst()
    {
        var waiting = Fast with { RetryDelay = TimeSpan.FromSeconds(30) };
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay, waiting);
        var heard = new ConcurrentQueue<string>();
        _host.EventReceived += e => heard.Enqueue(e.Payload);
        _host.StateChanged += state =>
        {
            if (state.Players.All(p => p.Id != marc.PlayerId)) heard.Enqueue("départ");
        };
        await marc.SendEventAsync(_host.PlayerId, "test", "avant la coupure");
        await WaitUntilAsync(() => heard.Count == 1);
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);
        await marc.SendEventAsync(_host.PlayerId, "test", "rançon payée");

        relay.Restore();
        await marc.LeaveAsync();

        await WaitUntilAsync(() => heard.Contains("départ"));
        await Task.Delay(200); // rien en double
        Assert.Equal(["avant la coupure", "rançon payée", "départ"], heard);
    }

    /// <summary>« Quitter » alors que la connexion vient de tomber sans que l'invité l'ait encore vu : l'annonce échoue,
    /// une dernière connexion la porte, avec ce qui n'était pas arrivé. Une seule fois chacun.</summary>
    [Fact]
    public async Task Leave_WhenAnnouncingFails_TriesOnceMore_AndHostHearsItOnce()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var heard = new ConcurrentQueue<string>();
        _host.EventReceived += e => heard.Enqueue(e.Payload);
        _host.StateChanged += state =>
        {
            if (state.Players.All(p => p.Id != marc.PlayerId)) heard.Enqueue("départ");
        };
        // Lecture retenue par l'appli : l'invité garde sa connexion morte sans voir la coupure.
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        marc.EventReceived += _ =>
        {
            reading.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        };
        await _host.SendEventAsync(marc.PlayerId, "test", "retient la lecture");
        await WaitUntilAsync(() => reading.IsSet);
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false });
        await marc.SendEventAsync(_host.PlayerId, "test", "rançon payée");
        await Task.Delay(600); // au-delà de SilenceTimeout : la connexion est fermée de ce côté aussi
        Assert.True(marc.IsConnected);

        relay.Restore();
        await marc.LeaveAsync();
        release.Set();

        await WaitUntilAsync(() => heard.Contains("départ"));
        await Task.Delay(300); // rien en double
        Assert.Equal(["rançon payée", "départ"], heard);
    }

    /// <summary>« Quitter » pendant que l'hôte écrit sans arrêt (états et messages en vol) : il reçoit toujours la réponse
    /// envoyée juste avant et le départ, et l'invité n'annonce plus rien à l'appli.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Leave_WhileHostKeepsWriting_HostAlwaysHearsTheLastAnswerAndTheDeparture(bool listening)
    {
        var filler = new string('x', 5_000);
        for (var round = 1; round <= 15; round++)
        {
            // Délais ordinaires : seul le départ est en cause, pas un faux silence.
            var marc = await LobbyClient.JoinAsync(new LobbyAddress("127.0.0.1", _host.Port, _host.Code), "Marc", SlowTransferTimings);
            _owned.Add(marc);
            var heard = new ConcurrentQueue<string>();
            void Hear(LobbyEvent e) => heard.Enqueue(e.Payload);
            _host.EventReceived += Hear;
            var raised = 0;
            marc.EventReceived += _ => Interlocked.Increment(ref raised);
            marc.StateChanged += _ => Interlocked.Increment(ref raised);
            marc.Closed += _ => Interlocked.Increment(ref raised);
            if (listening) marc.Listen();
            var writing = Task.Run(async () =>
            {
                for (var i = 0; i < 40; i++)
                {
                    await _host.SendEventAsync(marc.PlayerId, "test", filler);
                    await _host.SetWarbandAsync(filler, Summary($"Bande {i}"));
                }
            });
            await Task.Delay(5);

            await marc.SendEventAsync(_host.PlayerId, "test", "rançon payée");
            var leaving = marc.LeaveAsync();
            await Task.Delay(20); // laisse finir l'annonce en cours au moment du départ
            var raisedBefore = Volatile.Read(ref raised);
            await leaving;
            await writing;

            await WaitUntilAsync(() => HostSees(marc.PlayerId) is null);
            Assert.Equal(["rançon payée"], heard);
            Assert.Equal(raisedBefore, Volatile.Read(ref raised));
            _host.EventReceived -= Hear;
        }
    }

    /// <summary>Connexion morte sans erreur, l'hôte l'a déjà fermée pour silence : « je pars » s'écrit dans le vide, sa
    /// fermeture n'est pas une réponse. Le dernier essai annonce le départ.</summary>
    [Fact]
    public async Task Leave_OnASilentlyDeadConnection_IsAnnouncedByTheLastAttempt()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay, Fast with { SilenceTimeout = TimeSpan.FromSeconds(30) });
        var heard = new ConcurrentQueue<string>();
        _host.EventReceived += e => heard.Enqueue(e.Payload);
        relay.Freeze();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false });
        Assert.True(marc.IsConnected);
        await marc.SendEventAsync(_host.PlayerId, "test", "rançon payée");

        var leaving = marc.LeaveAsync();
        await Task.Delay(200);
        relay.Restore();
        await leaving;

        await WaitUntilAsync(() => HostSees(marc.PlayerId) is null);
        Assert.Equal(["rançon payée"], heard);
    }

    /// <summary>Un départ ordinaire attend seulement la réponse de l'hôte.</summary>
    [Fact]
    public async Task Leave_Connected_IsQuick()
    {
        var marc = await JoinAsync("Marc");
        await WaitUntilAsync(() => marc.State.Players.Count == 2);

        var leaving = System.Diagnostics.Stopwatch.StartNew();
        await marc.LeaveAsync();
        leaving.Stop();

        Assert.True(leaving.Elapsed < TimeSpan.FromSeconds(1), $"départ en {leaving.Elapsed}");
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is null);
    }

    [Fact]
    public async Task LeaveDuringCut_HostUnreachable_LeavesLocally()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var closed = new ConcurrentQueue<LobbyCloseReason>();
        marc.Closed += closed.Enqueue;
        relay.Cut();
        await WaitUntilAsync(() => !marc.IsConnected);

        var leaving = System.Diagnostics.Stopwatch.StartNew();
        await marc.LeaveAsync();
        leaving.Stop();

        Assert.True(leaving.Elapsed < TimeSpan.FromSeconds(4), $"départ en {leaving.Elapsed}");
        await Task.Delay(300); // plusieurs RetryDelay : aucun Closed
        Assert.Empty(closed);
        Assert.False(marc.IsConnected);
    }

    [Fact]
    public async Task HostCut_GuestsRetry_AndCatchUp()
    {
        var marcRelay = Relay();
        var julieRelay = Relay();
        var marc = await JoinAsync("Marc", marcRelay);
        var julie = await JoinAsync("Julie", julieRelay);
        await _host.SetWarbandAsync("{\"host\":1}", Summary("Les Roses Sanglantes"));

        marcRelay.Cut();
        julieRelay.Cut();
        await WaitUntilAsync(() => !marc.IsConnected && !julie.IsConnected && _host.State.Players.Count(p => !p.Connected) == 2);
        await _host.SetWarbandAsync("{\"host\":2}", Summary("Les Roses Fanées"));
        marcRelay.Restore();
        julieRelay.Restore();

        foreach (var guest in new[] { marc, julie })
        {
            await WaitUntilAsync(() => guest.IsConnected && guest.State.Packages.GetValueOrDefault(_host.PlayerId) == "{\"host\":2}");
            Assert.Equal("Les Roses Fanées", guest.State.Players.Single(p => p.IsHost).Warband!.Name);
        }
        await WaitUntilAsync(() => julie.State.Players.All(p => p.Connected) && marc.State.Players.All(p => p.Connected));
    }

    private static bool Contains(byte[] traffic, string text) => traffic.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;

    [Fact]
    public async Task Traffic_HidesCodeTokenAndWarband()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        await marc.SetWarbandAsync("{\"marc\":1}", Summary("Les Rats du Puits"));
        await WaitUntilAsync(() => marc.State.Players.Any(p => p.Warband?.Name == "Les Rats du Puits"));

        var traffic = relay.Captured;
        Assert.NotEmpty(traffic);
        Assert.False(Contains(traffic, _host.Code), "code de la partie en clair");
        Assert.False(Contains(traffic, marc.Ticket.Token), "jeton de retour en clair");
        Assert.False(Contains(traffic, "Les Rats du Puits"), "nom de la bande en clair");
    }

    [Fact]
    public async Task Rejoin_AfterCut_StillEncrypted_AndWorks()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var toMarc = new ConcurrentQueue<string>();
        var toHost = new ConcurrentQueue<string>();
        marc.EventReceived += e => toMarc.Enqueue(e.Payload);
        _host.EventReceived += e => toHost.Enqueue(e.Payload);
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);

        relay.Restore();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: true } && marc.IsConnected);
        await _host.SendEventAsync(marc.PlayerId, "test", "rançon proposée");
        await marc.SendEventAsync(_host.PlayerId, "test", "rançon payée");

        await WaitUntilAsync(() => toMarc.Count == 1 && toHost.Count == 1);
        Assert.Equal(["rançon proposée"], toMarc);
        Assert.Equal(["rançon payée"], toHost);
        var traffic = relay.Captured;
        Assert.False(Contains(traffic, marc.Ticket.Token), "jeton de retour en clair");
        Assert.False(Contains(traffic, "rançon"), "message en clair");
    }

    [Fact]
    public async Task TamperedFrame_DropsConnection_KeepsSeat_GuestReturns()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var playerId = marc.PlayerId;
        var hostSawDisconnected = false;
        _host.StateChanged += state => hostSawDisconnected |= state.Players.Any(p => p.Id == playerId && !p.Connected);
        var closed = new ConcurrentQueue<LobbyCloseReason>();
        marc.Closed += closed.Enqueue;
        var toHost = new ConcurrentQueue<string>();
        _host.EventReceived += e => toHost.Enqueue(e.Payload);

        relay.CorruptNextFromGuest();
        await marc.SendEventAsync(_host.PlayerId, "test", "rançon payée");

        await WaitUntilAsync(() => hostSawDisconnected);
        await WaitUntilAsync(() => HostSees(playerId) is { Connected: true } && marc.IsConnected && !toHost.IsEmpty);
        await Task.Delay(300); // rien en double, aucune fermeture
        Assert.Equal(playerId, marc.PlayerId);
        Assert.Single(_host.State.Players, p => p.Id == playerId);
        Assert.Empty(closed);
        Assert.Equal(["rançon payée"], toHost);
    }

    [Fact]
    public async Task TamperedFrameFromHost_GuestRetries_NotClosed()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var playerId = marc.PlayerId;
        var guestSawCut = false;
        marc.ConnectionChanged += connected => guestSawCut |= !connected;
        var closed = new ConcurrentQueue<LobbyCloseReason>();
        marc.Closed += closed.Enqueue;
        var toMarc = new ConcurrentQueue<string>();
        marc.EventReceived += e => toMarc.Enqueue(e.Payload);

        relay.CorruptNextFromTarget();
        await _host.SendEventAsync(playerId, "test", "rançon proposée");

        await WaitUntilAsync(() => guestSawCut);
        await WaitUntilAsync(() => HostSees(playerId) is { Connected: true } && marc.IsConnected && !toMarc.IsEmpty);
        await Task.Delay(300); // rien en double, aucune fermeture
        Assert.Equal(playerId, marc.PlayerId);
        Assert.Empty(closed);
        Assert.Equal(["rançon proposée"], toMarc);
    }

    [Fact]
    public async Task FailedHandshake_OnRetry_GuestKeepsRetrying_AndReturns()
    {
        var relay = Relay();
        var marc = await JoinAsync("Marc", relay);
        var closed = new ConcurrentQueue<LobbyCloseReason>();
        marc.Closed += closed.Enqueue;
        relay.Cut();
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: false } && !marc.IsConnected);

        relay.AnswerNextWithKeyOnOtherCurve();
        relay.Restore();

        await WaitUntilAsync(() => relay.OtherCurveKeysSent == 1);
        await WaitUntilAsync(() => HostSees(marc.PlayerId) is { Connected: true } && marc.IsConnected);
        Assert.Empty(closed);
    }

    [Fact]
    public async Task WrongProtocolVersion_IsRefused()
    {
        using (var old = new TcpClient(AddressFamily.InterNetwork))
        {
            await old.ConnectAsync("127.0.0.1", _host.Port);
            var stream = old.GetStream();
            // hello d'un appareil v2 : JSON en clair précédé de sa longueur, sans échange de clés.
            var hello = JsonSerializer.SerializeToUtf8Bytes(new { type = "hello", protocolVersion = 2, token = _host.Code, name = "Vieux" });
            var header = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(header, hello.Length);
            await stream.WriteAsync(header);
            await stream.WriteAsync(hello);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var buffer = new byte[1024];
            try
            {
                while (await stream.ReadAsync(buffer, timeout.Token) > 0)
                {
                    // Clé publique de l'hôte, sans objet pour un appareil v2 : on attend que l'hôte ferme.
                }
            }
            catch (IOException)
            {
                // Fermeture brutale : refus aussi.
            }
            catch (OperationCanceledException)
            {
                Assert.Fail("l'hôte n'a pas fermé la connexion");
            }
        }

        var marc = await JoinAsync("Marc");
        await WaitUntilAsync(() => marc.State.Players.Count == 2);
        Assert.DoesNotContain(_host.State.Players, p => p.Name == "Vieux");
    }

    /// <summary>L'hôte ferme en réinitialisant ses données : l'invité sait pourquoi. Fermeture ordinaire : raison habituelle.</summary>
    [Theory]
    [InlineData(true, LobbyCloseReason.HostDataReplaced)]
    [InlineData(false, LobbyCloseReason.HostClosed)]
    public async Task HostCloses_GuestKnowsWhy(bool dataReplaced, LobbyCloseReason expected)
    {
        var guest = await JoinAsync("Marc");
        LobbyCloseReason? closed = null;
        guest.Closed += reason => closed = reason;

        await _host.CloseAsync(dataReplaced);

        await WaitUntilAsync(() => closed is not null);
        Assert.Equal(expected, closed);
    }

    /// <summary>La raison précise voyage à part : une version qui ne la connaît pas lit « fermée par l'hôte ».</summary>
    [Fact]
    public void DataReplaced_StaysReadableByOlderVersions()
    {
        var json = JsonSerializer.Serialize(
            new LobbyMessage { Type = "closed", Reason = LobbyCloseReason.HostClosed, HostDataReplaced = true }, LobbyProtocol.Options);

        Assert.Contains("\"reason\":\"HostClosed\"", json);
        Assert.Contains("\"hostDataReplaced\":true", json);
        Assert.DoesNotContain("hostDataReplaced", JsonSerializer.Serialize(
            new LobbyMessage { Type = "closed", Reason = LobbyCloseReason.HostClosed }, LobbyProtocol.Options));
    }

    /// <summary>Connexion lâchée sans départ (reprise ratée) : place gardée, et le ticket la retrouve.</summary>
    [Fact]
    public async Task Drop_KeepsTheSeat_TicketStillWorks()
    {
        var guest = await JoinAsync("Marc");
        await _host.StartGameAsync();
        var ticket = guest.Ticket;
        var closed = false;
        guest.Closed += _ => closed = true;

        guest.Drop();

        await WaitUntilAsync(() => HostSees(ticket.PlayerId) is { Connected: false });
        await RejoinAsync(ticket);
        await WaitUntilAsync(() => HostSees(ticket.PlayerId) is { Connected: true });
        Assert.False(closed);
    }
}

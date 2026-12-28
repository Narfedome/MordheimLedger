using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests.Lobby;

/// <summary>Hôte revenu sur le Wi-Fi à une autre adresse, ou qui a fermé la partie pendant la coupure (recette à deux
/// appareils du 2026-12-28). Les annonces sont données par le test : aucune diffusion UDP. Changer de relais tient lieu de
/// changer d'adresse.</summary>
[Collection(LobbyNetworkCollection.Name)]
public class LobbyHostMovedTests : IAsyncLifetime
{
    private static readonly LobbyTimings Fast = new(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(50))
    {
        HostGoneAfter = TimeSpan.FromMilliseconds(500),
    };

    /// <summary>Windows met plus de 2 s à rendre un refus de connexion : l'essai doit durer davantage.</summary>
    private static readonly LobbyTimings SeesRefusals = Fast with { SilenceTimeout = TimeSpan.FromSeconds(5) };

    private readonly LobbyHost _host = LobbyHost.Start("Cyril", announce: false, timings: Fast);
    private readonly List<IAsyncDisposable> _owned = [];
    private Action<LobbyAnnouncement>? _announce;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        for (var i = _owned.Count - 1; i >= 0; i--) await _owned[i].DisposeAsync();
        await _host.DisposeAsync();
    }

    private async Task ListenAsync(Action<LobbyAnnouncement> onFound, CancellationToken cancellationToken)
    {
        _announce = onFound;
        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        finally
        {
            _announce = null;
        }
    }

    private LobbyAnnouncement At(int port, string? code = null) =>
        new() { HostName = "Cyril", Code = code ?? _host.Code, Port = port, PlayerCount = 2, Address = "127.0.0.1" };

    private CuttableRelay Relay()
    {
        var relay = new CuttableRelay(_host.Port);
        _owned.Add(relay);
        return relay;
    }

    private async Task<LobbyClient> JoinAsync(int port, LobbyTimings? timings = null)
    {
        var client = await LobbyClient.JoinAsync(new LobbyAddress("127.0.0.1", port, _host.Code), "Marc", timings ?? Fast, ListenAsync);
        _owned.Add(client);
        client.Listen();
        return client;
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 15000)
    {
        for (var waited = 0; waited < timeoutMs && !condition(); waited += 20) await Task.Delay(20);
        Assert.True(condition(), "état attendu non atteint");
    }

    private static int ClosedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Fact]
    public async Task HostMovedDuringCut_GuestReturnsAtAnnouncedAddress_AndKeepsIt()
    {
        var before = Relay();
        var after = Relay();
        var marc = await JoinAsync(before.Port);
        var heard = new ConcurrentQueue<string>();
        _host.EventReceived += e => heard.Enqueue(e.Payload);

        before.Cut();
        await WaitUntilAsync(() => !marc.IsConnected && _announce is not null);
        await marc.SendEventAsync(null, "paid", "25");
        _announce!(At(ClosedPort(), code: "AAAAAA")); // une autre partie du réseau
        _announce!(At(after.Port));

        await WaitUntilAsync(() => marc.IsConnected && !heard.IsEmpty);
        Assert.Equal(["25"], heard);
        Assert.Equal(after.Port, marc.Ticket.Port);
        await WaitUntilAsync(() => _announce is null); // plus d'écoute une fois revenu
    }

    [Fact]
    public async Task HostMoved_Rejoin_FindsAnnouncedAddress()
    {
        var before = Relay();
        var marc = await JoinAsync(before.Port);
        before.Cut();
        var after = Relay();

        var back = await LobbyClient.RejoinAsync(marc.Ticket, Fast, (onFound, _) =>
        {
            onFound(At(after.Port));
            return Task.CompletedTask;
        });
        _owned.Add(back);

        Assert.Equal(marc.PlayerId, back.PlayerId);
        Assert.Equal(after.Port, back.Ticket.Port);
    }

    [Fact]
    public async Task Rejoin_ListeningImpossible_HostUnreachable()
    {
        var marc = await JoinAsync(_host.Port);
        var ticket = marc.Ticket with { Port = ClosedPort() };

        var refused = await Assert.ThrowsAsync<LobbyJoinException>(() =>
            LobbyClient.RejoinAsync(ticket, Fast, (_, _) => throw new SocketException((int)SocketError.AddressAlreadyInUse)));

        Assert.Equal(LobbyCloseReason.ConnectionLost, refused.Reason);
    }

    /// <summary>L'appareil de l'hôte répond mais plus rien n'y écoute : la partie a été fermée pendant la coupure.</summary>
    [Fact]
    public async Task HostClosedDuringCut_GuestIsTold()
    {
        var relay = Relay();
        var marc = await JoinAsync(relay.Port, SeesRefusals);
        var closed = new ConcurrentQueue<LobbyCloseReason>();
        marc.Closed += closed.Enqueue;

        relay.Cut();
        await WaitUntilAsync(() => !marc.IsConnected);
        await relay.DisposeAsync(); // connexions refusées

        await WaitUntilAsync(() => !closed.IsEmpty);
        Assert.Equal([LobbyCloseReason.HostClosed], closed);
    }

    /// <summary>Hôte encore annoncé, ou simplement injoignable : la place est gardée, l'invité continue d'essayer.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HostStillThere_GuestKeepsTrying(bool refusedButAnnounced)
    {
        var relay = Relay();
        var marc = await JoinAsync(relay.Port, SeesRefusals);
        var closed = new ConcurrentQueue<LobbyCloseReason>();
        marc.Closed += closed.Enqueue;

        relay.Cut();
        await WaitUntilAsync(() => !marc.IsConnected && _announce is not null);
        if (refusedButAnnounced)
        {
            _announce!(At(relay.Port));
            await relay.DisposeAsync();
        }

        await Task.Delay(TimeSpan.FromSeconds(refusedButAnnounced ? 8 : 2)); // bien plus que HostGoneAfter
        Assert.Empty(closed);
        Assert.False(marc.IsConnected);
    }

    [Theory]
    [InlineData("255.255.255.255", true)]
    [InlineData("255.255.255.0", false)]
    [InlineData(null, false)]
    public void SingleHostLink_IsNotALocalNetwork(string? mask, bool expected) =>
        Assert.Equal(expected, LobbyAddress.IsSingleHost(mask is null ? null : IPAddress.Parse(mask)));

    [Theory]
    [InlineData("192.168.1.47", "192.168.1.116")]
    [InlineData("172.24.31.9", "172.24.16.1")]
    [InlineData("192.168.2.47", null)]
    [InlineData("127.0.0.1", null)]
    [InlineData("pas une adresse", null)]
    public void LocalAddressFor_IsOnTheHostNetwork(string host, string? expected)
    {
        (IPAddress, IPAddress, IPAddress)[] networks =
        [
            (IPAddress.Parse("172.24.16.1"), IPAddress.Parse("172.24.31.255"), IPAddress.Parse("255.255.240.0")),
            (IPAddress.Parse("192.168.1.116"), IPAddress.Parse("192.168.1.255"), IPAddress.Parse("255.255.255.0")),
        ];

        Assert.Equal(expected, LobbyAddress.LocalAddressFor(host, networks)?.ToString());
    }

    [Theory]
    [InlineData(NetworkInterfaceType.Wireless80211, "192.168.1.254", 0)]
    [InlineData(NetworkInterfaceType.Ethernet, "192.168.1.254", 0)]
    [InlineData(NetworkInterfaceType.GigabitEthernet, "192.168.1.254", 0)]
    [InlineData(NetworkInterfaceType.Ethernet, null, 1)]
    [InlineData(NetworkInterfaceType.Ethernet, "0.0.0.0", 1)]
    [InlineData(NetworkInterfaceType.Wireless80211, "fe80::1", 1)]
    [InlineData((NetworkInterfaceType)53, "10.2.0.1", 1)]
    public void LanOrder_SharedNetworkFirst(NetworkInterfaceType type, string? gateway, int expected) =>
        Assert.Equal(expected, LobbyAddress.LanOrder(type, gateway is null ? [] : [IPAddress.Parse(gateway)]));
}

using System.Net;
using System.Net.Sockets;
using System.Text;
using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests;

/// <summary>Messages mal formés reçus du réseau : ignorés à la lecture (LobbyValidation), la partie continue. Un côté est
/// l'appli, l'autre une connexion chiffrée comme la sienne, mais qui envoie le JSON voulu.</summary>
public class LobbyMalformedMessageTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private const string ValidEvent = """{"type":"relay","event":{"from":"host","to":null,"kind":"result","payload":"fin"}}""";

    /// <summary>Un bout de la connexion tenu par le test.</summary>
    private sealed class RawEnd(TcpClient tcp, LobbyCipher cipher) : IDisposable
    {
        public static async Task<RawEnd> EstablishAsync(TcpClient tcp, bool isHost) =>
            new(tcp, await LobbyCipher.HandshakeAsync(tcp.GetStream(), isHost, CancellationToken.None));

        public Task SendAsync(string json) =>
            LobbyProtocol.WriteFrameAsync(tcp.GetStream(), cipher.Seal(Encoding.UTF8.GetBytes(json)), CancellationToken.None);

        public Task ReadAsync() => LobbyProtocol.ReadAsync(tcp.GetStream(), cipher, CancellationToken.None);

        public void Dispose()
        {
            tcp.Dispose();
            cipher.Dispose();
        }
    }

    private const string Welcome = """{"type":"welcome","playerId":"a1b2c3d4","rejoinToken":"jeton"}""";

    /// <summary>Invité de l'appli connecté à un hôte brut, qui a répondu welcomeJson.</summary>
    private static async Task<(LobbyClient Client, RawEnd Host)> JoinRawHostAsync(string welcomeJson)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var joining = LobbyClient.JoinAsync(new LobbyAddress("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "K7Q482"), "Marc");
            var host = await RawEnd.EstablishAsync(await listener.AcceptTcpClientAsync(), isHost: true);
            await host.ReadAsync();
            await host.SendAsync(welcomeJson);
            var client = await joining;
            client.Listen();
            return (client, host);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Theory]
    [InlineData("""{"from":null,"kind":"result","payload":"{}"}""")]
    [InlineData("""{"from":"a","kind":null,"payload":"{}"}""")]
    [InlineData("""{"from":"a","kind":"result","payload":null}""")]
    [InlineData("{}")]
    public async Task Guest_IgnoresIncompleteEvents_AndKeepsPlaying(string malformed)
    {
        var (client, host) = await JoinRawHostAsync(Welcome);
        using var _ = host;
        await using var __ = client;
        var received = new List<LobbyEvent>();
        var last = new TaskCompletionSource();
        client.EventReceived += e =>
        {
            received.Add(e);
            if (e.Payload == "fin") last.TrySetResult();
        };

        await host.SendAsync($$"""{"type":"relay","event":{{malformed}}}""");
        await host.SendAsync(ValidEvent);

        await last.Task.WaitAsync(Timeout);
        Assert.Single(received);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"players":null,"started":true,"packages":{}}""")]
    [InlineData("""{"players":[],"started":true,"packages":null}""")]
    [InlineData("""{"players":[null],"started":true,"packages":{}}""")]
    [InlineData("""{"players":[{"id":null,"name":"A"}],"started":true,"packages":{}}""")]
    [InlineData("""{"players":[{"id":"a","name":null}],"started":true,"packages":{}}""")]
    [InlineData("""{"players":[{"id":"../a","name":"A"}],"started":true,"packages":{}}""")]
    [InlineData("""{"players":[{"id":"","name":"A"}],"started":true,"packages":{}}""")]
    [InlineData("""{"players":[{"id":"a","name":"A","warband":{"name":null,"archetypeName":"B"}}],"started":true,"packages":{}}""")]
    [InlineData("""{"players":[{"id":"a","name":"A"}],"started":true,"packages":{"a":null}}""")]
    [InlineData("""{"players":[{"id":"a","name":"A"},{"id":"a","name":"B"}],"started":true,"packages":{}}""")]
    public async Task Guest_IgnoresAnIncompleteState_AndKeepsTheLastOne(string malformed)
    {
        var (client, host) = await JoinRawHostAsync(Welcome);
        using var _ = host;
        await using var __ = client;
        var states = new List<LobbySnapshot>();
        var last = new TaskCompletionSource();
        client.StateChanged += states.Add;
        client.EventReceived += e => last.TrySetResult();

        await host.SendAsync("""{"type":"state","snapshot":{"players":[{"id":"host","name":"Cyril","isHost":true}],"started":false,"packages":{}}}""");
        await host.SendAsync($$"""{"type":"state","snapshot":{{malformed}}}""");
        await host.SendAsync(ValidEvent);

        await last.Task.WaitAsync(Timeout);
        Assert.Equal("Cyril", Assert.Single(Assert.Single(states).Players).Name);
        Assert.False(client.State.Started);
    }

    [Fact]
    public async Task Guest_UnreadableReplyToJoin_IsAnUnreachableHost()
    {
        var refused = await Assert.ThrowsAsync<LobbyJoinException>(() => JoinRawHostAsync("pas du json"));
        Assert.Equal(LobbyCloseReason.ConnectionLost, refused.Reason);
    }

    [Fact]
    public async Task Host_IgnoresIncompleteMessages_AndKeepsTheGuest()
    {
        await using var host = LobbyHost.Start("Cyril", announce: false);
        var received = new List<LobbyEvent>();
        var last = new TaskCompletionSource();
        host.EventReceived += e =>
        {
            received.Add(e);
            if (e.Payload == "fin") last.TrySetResult();
        };
        var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, host.Port);
        using var guest = await RawEnd.EstablishAsync(tcp, isHost: false);
        await guest.SendAsync($$"""{"type":"hello","protocolVersion":{{LobbyProtocol.Version}},"token":"{{host.Code}}","name":"Marc"}""");

        await guest.SendAsync("""{"type":"warband","package":"{}","summary":{"name":null,"archetypeName":"Skavens","rating":10}}""");
        await guest.SendAsync("""{"type":"warband","package":"{}","summary":{"name":"Les Rats","archetypeName":"Skavens","rating":-1}}""");
        await guest.SendAsync("""{"type":"relay","event":{"from":"a","kind":"capture","payload":null}}""");
        await guest.SendAsync("""{"type":"relay","event":{}}""");
        await guest.SendAsync(ValidEvent);

        await last.Task.WaitAsync(Timeout);
        Assert.Single(received);
        Assert.Null(host.State.Players.Single(p => !p.IsHost).Warband);
        Assert.Empty(host.State.Packages);
    }

    [Theory]
    [InlineData("""{"code":null}""")]
    [InlineData("""{"hostName":null}""")]
    [InlineData("""{"code":"trop long pour un code"}""")]
    [InlineData("""{"port":0}""")]
    [InlineData("""{"port":70000}""")]
    public void Announcement_Incomplete_IsIgnored(string changes)
    {
        var valid = new LobbyAnnouncement { HostName = "Cyril", Code = "K7Q482", Port = 50123, PlayerCount = 1 };
        var json = System.Text.Json.Nodes.JsonNode.Parse(LobbyProtocol.SerializeAnnouncement(valid))!.AsObject();
        Assert.Equal(valid, LobbyProtocol.DeserializeAnnouncement(Encoding.UTF8.GetBytes(json.ToJsonString())));

        foreach (var (key, value) in System.Text.Json.Nodes.JsonNode.Parse(changes)!.AsObject()) json[key] = value?.DeepClone();

        Assert.Null(LobbyProtocol.DeserializeAnnouncement(Encoding.UTF8.GetBytes(json.ToJsonString())));
    }
}

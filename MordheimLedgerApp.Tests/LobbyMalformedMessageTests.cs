using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests;

/// <summary>Messages mal formés reçus du réseau : ignorés à la lecture (LobbyValidation), la partie continue. Un côté est
/// l'appli, l'autre une connexion brute qui envoie le JSON voulu.</summary>
public class LobbyMalformedMessageTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private const string ValidEvent = """{"type":"relay","event":{"from":"host","to":null,"kind":"result","payload":"fin"}}""";

    private static async Task SendAsync(Stream stream, string json)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, body.Length);
        await stream.WriteAsync(header);
        await stream.WriteAsync(body);
    }

    /// <summary>Invité de l'appli connecté à un hôte brut, qui a répondu welcomeJson.</summary>
    private static async Task<(LobbyClient Client, TcpClient Host)> JoinRawHostAsync(string welcomeJson)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var joining = LobbyClient.JoinAsync(new LobbyAddress("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "K7Q482"), "Marc");
            var host = await listener.AcceptTcpClientAsync();
            await LobbyProtocol.ReadAsync(host.GetStream(), CancellationToken.None);
            await SendAsync(host.GetStream(), welcomeJson);
            return (await joining, host);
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
        var (client, host) = await JoinRawHostAsync("""{"type":"welcome","playerId":"a1b2c3d4"}""");
        using var _ = host;
        await using var __ = client;
        var received = new List<LobbyEvent>();
        var last = new TaskCompletionSource();
        client.EventReceived += e =>
        {
            received.Add(e);
            if (e.Payload == "fin") last.TrySetResult();
        };

        await SendAsync(host.GetStream(), $$"""{"type":"relay","event":{{malformed}}}""");
        await SendAsync(host.GetStream(), ValidEvent);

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
    public async Task Guest_IgnoresAnIncompleteState_AndKeepsTheLastOne(string malformed)
    {
        var (client, host) = await JoinRawHostAsync("""{"type":"welcome","playerId":"a1b2c3d4"}""");
        using var _ = host;
        await using var __ = client;
        var states = new List<LobbySnapshot>();
        var last = new TaskCompletionSource();
        client.StateChanged += states.Add;
        client.EventReceived += e => last.TrySetResult();

        await SendAsync(host.GetStream(), """{"type":"state","snapshot":{"players":[{"id":"host","name":"Cyril","isHost":true}],"started":false,"packages":{}}}""");
        await SendAsync(host.GetStream(), $$"""{"type":"state","snapshot":{{malformed}}}""");
        await SendAsync(host.GetStream(), ValidEvent);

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
        using var guest = new TcpClient();
        await guest.ConnectAsync(IPAddress.Loopback, host.Port);
        var stream = guest.GetStream();
        await SendAsync(stream, $$"""{"type":"hello","protocolVersion":{{LobbyProtocol.Version}},"token":"{{host.Code}}","name":"Marc"}""");

        await SendAsync(stream, """{"type":"warband","package":"{}","summary":{"name":null,"archetypeName":"Skavens","rating":10}}""");
        await SendAsync(stream, """{"type":"warband","package":"{}","summary":{"name":"Les Rats","archetypeName":"Skavens","rating":-1}}""");
        await SendAsync(stream, """{"type":"relay","event":{"from":"a","kind":"capture","payload":null}}""");
        await SendAsync(stream, """{"type":"relay","event":{}}""");
        await SendAsync(stream, ValidEvent);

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

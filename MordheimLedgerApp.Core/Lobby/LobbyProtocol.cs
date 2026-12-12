using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Résumé d'une bande dans la salle d'attente (le paquet complet voyage à part, voir LobbySnapshot.Packages).</summary>
public sealed record LobbyWarbandSummary(string Name, string ArchetypeName, int WarriorCount, int Rating);

/// <summary>Un joueur de la partie connectée. Warband null tant qu'il n'a pas choisi sa bande. Connected faux pendant la
/// coupure d'un invité : sa place est gardée jusqu'à son retour.</summary>
public sealed record LobbyPlayer(string Id, string Name, bool IsHost, LobbyWarbandSummary? Warband, bool Connected = true);

/// <summary>De quoi reprendre sa place dans une partie connectée après une coupure ou un relancement de l'appli : adresse
/// de l'hôte, joueur et jeton secret remis par l'hôte à l'arrivée. WarbandId = bande de l'appli qui joue la partie.</summary>
public sealed record LobbyRejoinTicket(string Host, int Port, string Code, string PlayerId, string Token, string HostName, int WarbandId)
{
    public string ToJson() => JsonSerializer.Serialize(this, LobbyProtocol.Options);

    /// <summary>Ticket gardé par l'appli, ou null s'il est absent ou illisible.</summary>
    public static LobbyRejoinTicket? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var ticket = JsonSerializer.Deserialize<LobbyRejoinTicket>(json, LobbyProtocol.Options);
            return ticket is { Host: not null, Code: not null, PlayerId: not null, Token: not null } ? ticket : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Vrai si ce ticket reprend la partie de cette bande.</summary>
    public bool IsFor(int warbandId) => WarbandId == warbandId;
}

/// <summary>État de la partie, tel que l'hôte le diffuse à chaque changement.</summary>
/// <param name="Packages">Paquet d'échange (ExchangeArchive.ToJson) de la bande de chaque joueur, par Id de joueur.</param>
public sealed record LobbySnapshot(IReadOnlyList<LobbyPlayer> Players, bool Started, IReadOnlyDictionary<string, string> Packages)
{
    public static LobbySnapshot Empty { get; } = new([], false, new Dictionary<string, string>());
}

/// <summary>Message d'un joueur à un autre (ou à tous, To null), relayé par l'hôte (v2, lot 4b : résultat de la partie,
/// captifs et rançons). Kind dit ce que contient Payload (JSON propre à chaque sorte de message, voir LobbyEvents).</summary>
public sealed record LobbyEvent(string From, string? To, string Kind, string Payload);

/// <summary>Raisons de refus ou de fermeture, traduites par l'appli.</summary>
public enum LobbyCloseReason
{
    HostClosed,
    WrongCode,
    Full,
    AlreadyStarted,
    ConnectionLost,
}

/// <summary>Message échangé sur la connexion TCP (JSON précédé de sa longueur sur 4 octets). Un seul type, les champs
/// utiles selon Type :
/// invité → hôte : hello (Token = code, Name ; avec PlayerId et RejoinToken = retour d'un joueur, Ack), warband (Package,
/// Summary, Seq), leave ;
/// hôte → invité : welcome (PlayerId, RejoinToken, Name = nom de l'hôte, Ack), reject (Reason), state (Snapshot), closed
/// (Reason) ;
/// dans les deux sens : relay (Event, Seq), message d'un joueur à un autre que l'hôte fait suivre ; ping (Ack), signal de
/// présence.
/// Seq numérote les messages gardés jusqu'à leur réception (LobbyOutbox) ; Ack = dernier Seq reçu de l'autre bout.</summary>
internal sealed class LobbyMessage
{
    public const int MaxBytes = 16 * 1024 * 1024;

    public string Type { get; set; } = string.Empty;
    public int ProtocolVersion { get; set; } = LobbyProtocol.Version;
    public string? Token { get; set; }
    public string? Name { get; set; }
    public string? PlayerId { get; set; }
    public string? RejoinToken { get; set; }
    public long? Seq { get; set; }
    public long? Ack { get; set; }
    public LobbyCloseReason? Reason { get; set; }
    public string? Package { get; set; }
    public LobbyWarbandSummary? Summary { get; set; }
    public LobbySnapshot? Snapshot { get; set; }
    public LobbyEvent? Event { get; set; }
}

internal static class LobbyProtocol
{
    /// <summary>Version du protocole : un appareil d'une autre version est refusé à la connexion (message clair plutôt
    /// qu'un échange incompréhensible).</summary>
    public const int Version = 2;

    /// <summary>Port de l'annonce UDP des parties ouvertes (LobbyDiscovery).</summary>
    public const int DiscoveryPort = 47821;

    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static async Task WriteAsync(Stream stream, LobbyMessage message, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message, Options);
        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, body.Length);
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(body, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    /// <summary>Message suivant, ou null si la connexion est fermée proprement.</summary>
    /// <param name="bytesReceived">Appelé à chaque bloc d'octets reçu, même au milieu d'un long message : le silence se
    /// compte depuis le dernier octet reçu.</param>
    public static async Task<LobbyMessage?> ReadAsync(Stream stream, CancellationToken cancellationToken, Action? bytesReceived = null)
    {
        var header = new byte[4];
        if (!await ReadExactlyOrEndAsync(stream, header, bytesReceived, cancellationToken)) return null;
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length <= 0 || length > LobbyMessage.MaxBytes) throw new InvalidDataException($"Message de {length} octets");
        var body = new byte[length];
        if (!await ReadExactlyOrEndAsync(stream, body, bytesReceived, cancellationToken)) return null;
        return JsonSerializer.Deserialize<LobbyMessage>(body, Options);
    }

    private static async Task<bool> ReadExactlyOrEndAsync(Stream stream, byte[] buffer, Action? bytesReceived, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken);
            if (n == 0) return false;
            bytesReceived?.Invoke();
            read += n;
        }
        return true;
    }

    /// <summary>Jeton secret qui identifie un joueur à son retour : 32 caractères hexadécimaux aléatoires.</summary>
    public static string NewRejoinToken() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));

    public static bool SameRejoinToken(string expected, string? presented) =>
        presented is not null && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(expected), System.Text.Encoding.UTF8.GetBytes(presented));

    public static byte[] SerializeAnnouncement(LobbyAnnouncement announcement) => JsonSerializer.SerializeToUtf8Bytes(announcement, Options);

    public static LobbyAnnouncement? DeserializeAnnouncement(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var announcement = JsonSerializer.Deserialize<LobbyAnnouncement>(bytes, Options);
            return announcement?.App == LobbyAnnouncement.AppName ? announcement : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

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

    public void Dispose() => Client.Dispose();
}

/// <summary>Messages d'un sens de la partie connectée qui doivent arriver une seule fois et dans l'ordre, même à travers
/// une coupure : chacun reçoit un numéro (Seq) et reste gardé jusqu'à ce que l'autre bout en accuse réception (Ack, porté
/// par ping, hello et welcome) ; à la reconnexion, ceux qui n'ont pas été reçus repartent. Tient aussi le dernier numéro
/// reçu de l'autre bout, pour ignorer un message déjà reçu.</summary>
internal sealed class LobbyOutbox
{
    private readonly Lock _gate = new();
    private readonly List<LobbyMessage> _unacknowledged = [];
    private long _lastSent;
    private long _lastReceived;

    public long LastReceived
    {
        get
        {
            lock (_gate) return _lastReceived;
        }
    }

    /// <summary>Numérote le message et le garde jusqu'à son accusé de réception.</summary>
    public void Add(LobbyMessage message)
    {
        lock (_gate)
        {
            message.Seq = ++_lastSent;
            _unacknowledged.Add(message);
        }
    }

    public void Acknowledge(long ack)
    {
        lock (_gate) _unacknowledged.RemoveAll(m => m.Seq <= ack);
    }

    /// <summary>Reconnexion : messages à renvoyer, dans l'ordre, après le dernier reçu par l'autre bout (ack). La
    /// numérotation repart au-delà de ack (appli relancée : l'autre bout connaît déjà ces numéros).</summary>
    public IReadOnlyList<LobbyMessage> Resume(long ack)
    {
        lock (_gate)
        {
            _unacknowledged.RemoveAll(m => m.Seq <= ack);
            _lastSent = Math.Max(_lastSent, ack);
            return [.. _unacknowledged];
        }
    }

    /// <summary>Vrai si ce numéro n'a pas encore été reçu (le message est à traiter).</summary>
    public bool Accept(long seq)
    {
        lock (_gate)
        {
            if (seq <= _lastReceived) return false;
            _lastReceived = seq;
            return true;
        }
    }
}

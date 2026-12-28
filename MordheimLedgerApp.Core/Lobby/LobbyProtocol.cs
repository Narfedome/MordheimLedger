using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Résumé d'une bande dans la salle d'attente (le paquet complet voyage à part, voir LobbySnapshot.Packages).</summary>
public sealed record LobbyWarbandSummary(string Name, string ArchetypeName, int WarriorCount, int Rating);

/// <summary>Un joueur de la partie connectée. Warband null tant qu'il n'a pas choisi sa bande. Connected faux pendant la
/// coupure d'un invité : sa place est gardée jusqu'à son retour.</summary>
public sealed record LobbyPlayer(string Id, string Name, bool IsHost, LobbyWarbandSummary? Warband, bool Connected = true);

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

    /// <summary>Cet appareil ne sait pas chiffrer la partie (AES-GCM absent) : refus à l'arrivée, côté invité.</summary>
    EncryptionUnsupported,

    /// <summary>Retour refusé : l'hôte a retiré ce joueur pendant sa coupure (définitif).</summary>
    Removed,

    /// <summary>Ce joueur a quitté la partie (définitif) : retour refusé, ou partie abandonnée pendant une coupure.</summary>
    Left,

    /// <summary>L'hôte a fermé la partie en réinitialisant ou en restaurant ses données. Jamais envoyé tel quel : une version
    /// qui ne le connaît pas ne lirait pas le message (voir LobbyMessage.HostDataReplaced).</summary>
    HostDataReplaced,
}

/// <summary>Message échangé sur la connexion TCP (JSON scellé par LobbyCipher, précédé de la longueur de la trame sur 4
/// octets ; MaxBytes porte sur le JSON). Un seul type, les champs
/// utiles selon Type :
/// invité → hôte : hello (Token = code, Name ; avec PlayerId et RejoinToken = retour d'un joueur, Ack), warband (Package,
/// Summary, Seq), leave ;
/// hôte → invité : welcome (PlayerId, RejoinToken, Name = nom de l'hôte, Ack), reject (Reason), state (Snapshot), closed
/// (Reason ; Left = réponse à leave) ;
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
    /// <summary>closed (HostClosed) : l'hôte a réinitialisé ou restauré ses données. Ignoré par une version antérieure.</summary>
    public bool? HostDataReplaced { get; set; }
    /// <summary>welcome : l'hôte a déjà commencé la partie.</summary>
    public bool? Started { get; set; }
    public string? Package { get; set; }
    public LobbyWarbandSummary? Summary { get; set; }
    public LobbySnapshot? Snapshot { get; set; }
    public LobbyEvent? Event { get; set; }
}

internal static class LobbyProtocol
{
    /// <summary>Version du protocole : un appareil d'une autre version est refusé à la connexion (message clair plutôt
    /// qu'un échange incompréhensible ; un appareil v2, qui ne chiffre pas, voit seulement la connexion se fermer).</summary>
    public const int Version = 3;

    /// <summary>Port de l'annonce UDP des parties ouvertes (LobbyDiscovery).</summary>
    public const int DiscoveryPort = 47821;

    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static Task WriteAsync(Stream stream, LobbyCipher cipher, LobbyMessage message, CancellationToken cancellationToken) =>
        WriteFrameAsync(stream, cipher.Seal(JsonSerializer.SerializeToUtf8Bytes(message, Options)), cancellationToken);

    /// <summary>Message suivant, ou null si la connexion est fermée proprement. CryptographicException si la trame ne
    /// s'ouvre pas (altérée, rejouée).</summary>
    /// <param name="bytesReceived">Appelé à chaque bloc d'octets reçu, même au milieu d'un long message : le silence se
    /// compte depuis le dernier octet reçu.</param>
    public static async Task<LobbyMessage?> ReadAsync(Stream stream, LobbyCipher cipher, CancellationToken cancellationToken,
        Action? bytesReceived = null)
    {
        var frame = await ReadFrameAsync(stream, LobbyCipher.TagSize + 1, LobbyMessage.MaxBytes + LobbyCipher.TagSize,
            cancellationToken, bytesReceived);
        return frame is null ? null : LobbyValidation.Clean(JsonSerializer.Deserialize<LobbyMessage>(cipher.Open(frame), Options));
    }

    /// <summary>Écrit une trame : sa longueur sur 4 octets gros-boutiste, puis ses octets.</summary>
    public static async Task WriteFrameAsync(Stream stream, byte[] frame, CancellationToken cancellationToken)
    {
        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, frame.Length);
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(frame, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    /// <summary>Trame suivante, ou null si la connexion est fermée proprement. InvalidDataException si sa longueur annoncée
    /// sort de [minLength, maxLength].</summary>
    public static async Task<byte[]?> ReadFrameAsync(Stream stream, int minLength, int maxLength, CancellationToken cancellationToken,
        Action? bytesReceived = null)
    {
        var header = new byte[4];
        if (!await ReadExactlyOrEndAsync(stream, header, bytesReceived, cancellationToken)) return null;
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length < minLength || length > maxLength) throw new InvalidDataException($"Trame de {length} octets");
        var frame = new byte[length];
        return await ReadExactlyOrEndAsync(stream, frame, bytesReceived, cancellationToken) ? frame : null;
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
            return LobbyValidation.IsValid(announcement) ? announcement : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

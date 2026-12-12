using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Cet appareil n'a pas AES-GCM : il ne peut pas chiffrer une partie connectée. Seule exception de l'échange de
/// clés qui ne soit pas un simple échec de connexion.</summary>
internal sealed class LobbyEncryptionUnsupportedException() : Exception("AES-GCM indisponible sur cet appareil");

/// <summary>Chiffrement d'une connexion TCP de partie connectée (v3) : échange de clés éphémère (ECDH P-256) au début de
/// chaque connexion, puis chaque message scellé par AES-GCM avec une clé par sens (HKDF-SHA256). Le nonce est le compteur
/// des messages du sens : une trame altérée, rejouée ou hors d'ordre ne s'ouvre pas. Protège contre l'écoute du Wi-Fi, pas
/// contre un attaquant actif (qui peut de toute façon rejoindre avec le code, annoncé en clair).
/// Seal n'est pas sûr entre threads : les écritures d'une connexion passent déjà sous un verrou, Seal se fait sous le même
/// verrou que l'écriture de sa trame, pour que les compteurs partent dans l'ordre.</summary>
internal sealed class LobbyCipher : IDisposable
{
    public const int TagSize = 16;
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int MaxPublicKeyBytes = 256;
    private static readonly byte[] KeyInfo = Encoding.UTF8.GetBytes("mordheim-ledger lobby v3");

    private readonly AesGcm _send;
    private readonly AesGcm _receive;
    private ulong _sent;
    private ulong _received;

    private LobbyCipher(byte[] sendKey, byte[] receiveKey)
    {
        _send = new AesGcm(sendKey, TagSize);
        _receive = new AesGcm(receiveKey, TagSize);
    }

    /// <summary>Échange de clés publiques (en clair, chacune précédée de sa longueur) et dérivation des clés de session.
    /// InvalidDataException ou CryptographicException si l'autre bout n'envoie pas une clé valable (appareil d'une autre
    /// version, autre courbe que P-256) ; EndOfStreamException s'il ferme avant ; LobbyEncryptionUnsupportedException
    /// si cet appareil n'a pas AES-GCM.</summary>
    public static async Task<LobbyCipher> HandshakeAsync(Stream stream, bool isHost, CancellationToken cancellationToken)
    {
        if (!AesGcm.IsSupported) throw new LobbyEncryptionUnsupportedException();
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var ownKey = ecdh.ExportSubjectPublicKeyInfo();
        await LobbyProtocol.WriteFrameAsync(stream, ownKey, cancellationToken);
        var peerKey = await LobbyProtocol.ReadFrameAsync(stream, 1, MaxPublicKeyBytes, cancellationToken)
                      ?? throw new EndOfStreamException("Connexion fermée pendant l'échange de clés");

        using var peer = ImportPeerKey(peerKey);
        var secret = ecdh.DeriveRawSecretAgreement(peer.PublicKey);
        byte[] salt = isHost ? [.. ownKey, .. peerKey] : [.. peerKey, .. ownKey];
        var keys = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 2 * KeySize, salt, KeyInfo);
        CryptographicOperations.ZeroMemory(secret);
        var hostToGuest = keys[..KeySize];
        var guestToHost = keys[KeySize..];
        CryptographicOperations.ZeroMemory(keys);
        return isHost ? new LobbyCipher(hostToGuest, guestToHost) : new LobbyCipher(guestToHost, hostToGuest);
    }

    /// <summary>Clé publique de l'autre bout, en P-256. InvalidDataException pour une autre courbe, y compris une courbe
    /// que la plateforme ne gère pas (PlatformNotSupportedException à l'import).</summary>
    private static ECDiffieHellman ImportPeerKey(byte[] peerKey)
    {
        var peer = ECDiffieHellman.Create();
        try
        {
            peer.ImportSubjectPublicKeyInfo(peerKey, out _);
            if (IsP256(peer.ExportParameters(includePrivateParameters: false).Curve)) return peer;
        }
        catch (Exception ex)
        {
            peer.Dispose();
            if (ex is PlatformNotSupportedException) throw new InvalidDataException("Clé publique d'une courbe non gérée", ex);
            throw;
        }
        peer.Dispose();
        throw new InvalidDataException("Clé publique hors de la courbe P-256");
    }

    /// <summary>Courbe P-256, désignée par son OID (ou par son nom, selon ce que la plateforme renvoie).</summary>
    private static bool IsP256(ECCurve curve)
    {
        var p256 = ECCurve.NamedCurves.nistP256.Oid;
        return curve.IsNamed && (curve.Oid.Value is { } oid ? oid == p256.Value : curve.Oid.FriendlyName == p256.FriendlyName);
    }

    /// <summary>Texte chiffré suivi de son étiquette, avec le compteur suivant de ce sens.</summary>
    public byte[] Seal(ReadOnlySpan<byte> plain)
    {
        var frame = new byte[plain.Length + TagSize];
        _send.Encrypt(Nonce(_sent), plain, frame.AsSpan(0, plain.Length), frame.AsSpan(plain.Length));
        _sent++;
        return frame;
    }

    /// <summary>Texte clair de la trame suivante. CryptographicException si elle a été altérée, rejouée ou n'est pas la
    /// suivante.</summary>
    public byte[] Open(ReadOnlySpan<byte> sealedFrame)
    {
        if (sealedFrame.Length < TagSize) throw new CryptographicException("Trame trop courte");
        var plainLength = sealedFrame.Length - TagSize;
        var plain = new byte[plainLength];
        _receive.Decrypt(Nonce(_received), sealedFrame[..plainLength], sealedFrame[plainLength..], plain);
        _received++;
        return plain;
    }

    /// <summary>4 octets à zéro puis le compteur sur 64 bits, gros-boutiste.</summary>
    private static byte[] Nonce(ulong counter)
    {
        var nonce = new byte[NonceSize];
        BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(NonceSize - sizeof(ulong)), counter);
        return nonce;
    }

    public void Dispose()
    {
        _send.Dispose();
        _receive.Dispose();
    }
}

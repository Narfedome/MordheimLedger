using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests.Lobby;

/// <summary>Chiffrement d'une connexion de partie connectée : échange de clés puis messages scellés, sur une paire de
/// flux en mémoire (hôte d'un côté, invité de l'autre).</summary>
public class LobbyCipherTests
{
    /// <summary>Un bout d'une connexion en mémoire : ce qu'il écrit, l'autre bout le lit.</summary>
    private sealed class MemoryEnd(Channel<byte[]> incoming, Channel<byte[]> outgoing) : Stream
    {
        private ReadOnlyMemory<byte> _pending;

        public static (Stream Host, Stream Guest) Pair()
        {
            var toGuest = Channel.CreateUnbounded<byte[]>();
            var toHost = Channel.CreateUnbounded<byte[]>();
            return (new MemoryEnd(toHost, toGuest), new MemoryEnd(toGuest, toHost));
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_pending.IsEmpty)
            {
                if (!await incoming.Reader.WaitToReadAsync(cancellationToken)) return 0;
                _pending = await incoming.Reader.ReadAsync(cancellationToken);
            }
            var size = Math.Min(buffer.Length, _pending.Length);
            _pending[..size].CopyTo(buffer);
            _pending = _pending[size..];
            return size;
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            outgoing.Writer.TryWrite(buffer.ToArray());
            return ValueTask.CompletedTask;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count).GetAwaiter().GetResult();
        public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer, offset, count).GetAwaiter().GetResult();
        public override void Flush() { }
        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>Les deux bouts chiffrés d'une même connexion.</summary>
    private sealed record Connection(LobbyCipher Host, LobbyCipher Guest) : IDisposable
    {
        public void Dispose()
        {
            Host.Dispose();
            Guest.Dispose();
        }
    }

    private static async Task<Connection> ConnectAsync()
    {
        var (hostEnd, guestEnd) = MemoryEnd.Pair();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var host = LobbyCipher.HandshakeAsync(hostEnd, isHost: true, timeout.Token);
        var guest = LobbyCipher.HandshakeAsync(guestEnd, isHost: false, timeout.Token);
        return new Connection(await host, await guest);
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public async Task SealOpen_RoundTrip_BothDirections()
    {
        using var connection = await ConnectAsync();
        var (host, guest) = connection;

        Assert.Equal("bienvenue", Encoding.UTF8.GetString(guest.Open(host.Seal(Utf8("bienvenue")))));
        Assert.Equal("état", Encoding.UTF8.GetString(guest.Open(host.Seal(Utf8("état")))));
        Assert.Equal("ma bande", Encoding.UTF8.GetString(host.Open(guest.Seal(Utf8("ma bande")))));
    }

    [Fact]
    public async Task Open_TamperedFrame_Throws()
    {
        using var connection = await ConnectAsync();
        var (host, guest) = connection;
        var frame = host.Seal(Utf8("jeton secret"));

        frame[0] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => guest.Open(frame));
    }

    [Fact]
    public async Task Open_ReplayedFrame_Throws()
    {
        using var connection = await ConnectAsync();
        var (host, guest) = connection;
        var frame = host.Seal(Utf8("leave"));
        guest.Open(frame);

        Assert.ThrowsAny<CryptographicException>(() => guest.Open(frame));
    }

    [Fact]
    public async Task Open_OutOfOrderFrame_Throws()
    {
        using var connection = await ConnectAsync();
        var (host, guest) = connection;
        host.Seal(Utf8("premier"));
        var second = host.Seal(Utf8("second"));

        Assert.ThrowsAny<CryptographicException>(() => guest.Open(second));
    }

    [Fact]
    public async Task Handshake_PeerKeyOnOtherCurve_IsRefused()
    {
        var (hostEnd, guestEnd) = MemoryEnd.Pair();
        using var otherCurve = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP384);
        var key = otherCurve.ExportSubjectPublicKeyInfo();
        var header = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, key.Length);
        await hostEnd.WriteAsync(header);
        await hostEnd.WriteAsync(key);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await Assert.ThrowsAsync<InvalidDataException>(() => LobbyCipher.HandshakeAsync(guestEnd, isHost: false, timeout.Token));
    }

    [Fact]
    public async Task TwoConnections_DifferentKeys()
    {
        using var firstConnection = await ConnectAsync();
        using var secondConnection = await ConnectAsync();

        var first = firstConnection.Host.Seal(Utf8("même texte"));
        var second = secondConnection.Host.Seal(Utf8("même texte"));

        Assert.NotEqual(first, second);
        Assert.ThrowsAny<CryptographicException>(() => secondConnection.Guest.Open(first));
    }
}

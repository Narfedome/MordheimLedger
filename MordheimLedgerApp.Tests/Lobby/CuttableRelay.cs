using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;

namespace MordheimLedgerApp.Tests.Lobby;

/// <summary>Relais TCP local placé entre un invité et l'hôte, pour simuler les coupures de réseau d'une partie connectée :
/// Cut (connexions fermées, nouvelles refusées), Freeze (connexions gardées mais plus rien ne passe, comme un Wi-Fi perdu
/// sans erreur), Throttle (débit limité, comme un téléphone lent), CorruptNextFromGuest/CorruptNextFromTarget (un octet altéré) et
/// Restore. Captured garde une copie de tout ce qui
/// passe, pour vérifier ce qu'un voisin du Wi-Fi verrait.</summary>
public sealed class CuttableRelay : IAsyncDisposable
{
    private sealed class Pair(TcpClient guest, TcpClient target)
    {
        public TcpClient Guest { get; } = guest;
        public TcpClient Target { get; } = target;
        public bool TargetSentData { get; set; }

        public void Close()
        {
            Guest.Dispose();
            Target.Dispose();
        }
    }

    private const int TicksPerSecond = 20;

    private readonly int _targetPort;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _cts = new();
    private readonly Lock _gate = new();
    private readonly List<Pair> _pairs = [];
    private readonly MemoryStream _captured = new();
    private volatile bool _cut;
    private volatile bool _frozen;
    private volatile int _bytesPerSecond;
    private int _closedByTarget;
    private int _corruptNextFromGuest;
    private int _corruptNextFromTarget;
    private int _answerNextWithOtherCurve;
    private int _otherCurveKeysSent;

    public CuttableRelay(int targetPort)
    {
        _targetPort = targetPort;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptLoopAsync();
    }

    public int Port { get; }

    /// <summary>Connexions que l'hôte a fermées lui-même après avoir parlé dessus (pas celles que le relais a coupées).</summary>
    public int ClosedByTarget => Volatile.Read(ref _closedByTarget);

    /// <summary>Connexions auxquelles le relais a répondu lui-même par une clé d'une autre courbe
    /// (AnswerNextWithKeyOnOtherCurve).</summary>
    public int OtherCurveKeysSent => Volatile.Read(ref _otherCurveKeysSent);

    /// <summary>Copie des octets transmis jusqu'ici, dans les deux sens.</summary>
    public byte[] Captured
    {
        get
        {
            lock (_captured) return _captured.ToArray();
        }
    }

    /// <summary>Ferme les connexions en cours et refuse les nouvelles jusqu'à Restore.</summary>
    public void Cut()
    {
        _cut = true;
        List<Pair> pairs;
        lock (_gate)
        {
            pairs = [.. _pairs];
            _pairs.Clear();
        }
        foreach (var pair in pairs) pair.Close();
    }

    /// <summary>Garde les connexions ouvertes mais ne transmet plus rien, dans aucun sens, jusqu'à Restore.</summary>
    public void Freeze() => _frozen = true;

    /// <summary>Altère un octet du corps de la prochaine trame envoyée par l'invité (jamais son en-tête de longueur) : une
    /// fois la poignée de main faite, son étiquette AES-GCM ne correspond plus.</summary>
    public void CorruptNextFromGuest() => Volatile.Write(ref _corruptNextFromGuest, 1);

    /// <summary>Même chose dans l'autre sens : la prochaine trame envoyée par l'hôte.</summary>
    public void CorruptNextFromTarget() => Volatile.Write(ref _corruptNextFromTarget, 1);

    /// <summary>La prochaine connexion n'est pas transmise à l'hôte : le relais répond lui-même à l'échange de clés par une
    /// clé publique P-384 (faux hôte), puis ferme.</summary>
    public void AnswerNextWithKeyOnOtherCurve() => Volatile.Write(ref _answerNextWithOtherCurve, 1);

    /// <summary>Limite le débit de chaque sens de chaque connexion.</summary>
    public void Throttle(int bytesPerSecond) => _bytesPerSecond = bytesPerSecond;

    public void Restore()
    {
        _cut = false;
        _frozen = false;
        _bytesPerSecond = 0;
    }

    public ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        Cut();
        return ValueTask.CompletedTask;
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient guest;
            try
            {
                guest = await _listener.AcceptTcpClientAsync(_cts.Token);
            }
            catch (Exception)
            {
                return;
            }
            if (_cut)
            {
                guest.Dispose();
                continue;
            }
            if (Interlocked.Exchange(ref _answerNextWithOtherCurve, 0) == 1)
            {
                await AnswerWithKeyOnOtherCurveAsync(guest);
                continue;
            }
            var target = new TcpClient(AddressFamily.InterNetwork);
            try
            {
                await target.ConnectAsync(IPAddress.Loopback, _targetPort, _cts.Token);
            }
            catch (Exception)
            {
                guest.Dispose();
                target.Dispose();
                continue;
            }
            var pair = new Pair(guest, target);
            lock (_gate) _pairs.Add(pair);
            _ = PumpAsync(pair, guest.GetStream(), target.GetStream(), fromTarget: false);
            _ = PumpAsync(pair, target.GetStream(), guest.GetStream(), fromTarget: true);
        }
    }

    private async Task AnswerWithKeyOnOtherCurveAsync(TcpClient guest)
    {
        using (guest)
        {
            using var otherCurve = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP384);
            var key = otherCurve.ExportSubjectPublicKeyInfo();
            var header = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(header, key.Length);
            try
            {
                var stream = guest.GetStream();
                await stream.WriteAsync(header, _cts.Token);
                await stream.WriteAsync(key, _cts.Token);
                Interlocked.Increment(ref _otherCurveKeysSent);
                // Laisse à l'invité le temps de lire la clé avant la fermeture.
                await Task.Delay(200, _cts.Token);
            }
            catch (Exception)
            {
                // Invité parti ou relais arrêté.
            }
        }
    }

    /// <summary>Un sens d'une connexion : la lecture ne s'arrête jamais (une fermeture de l'autre bout se voit même
    /// pendant Freeze), l'écriture attend la fin de Freeze et respecte Throttle.</summary>
    private async Task PumpAsync(Pair pair, NetworkStream source, NetworkStream destination, bool fromTarget)
    {
        var chunks = Channel.CreateUnbounded<byte[]>();
        var writer = WriteAsync(chunks.Reader, destination);
        var buffer = new byte[8192];
        var frames = new FrameCursor();
        try
        {
            while (true)
            {
                var read = await source.ReadAsync(buffer, _cts.Token);
                if (read == 0) break;
                if (fromTarget) pair.TargetSentData = true;
                lock (_captured) _captured.Write(buffer, 0, read);
                var chunk = buffer[..read];
                var bodyAt = frames.Advance(chunk);
                if (bodyAt >= 0 && Interlocked.CompareExchange(ref fromTarget ? ref _corruptNextFromTarget : ref _corruptNextFromGuest, 0, 1) == 1)
                    chunk[bodyAt] ^= 0x01;
                chunks.Writer.TryWrite(chunk);
            }
        }
        catch (Exception)
        {
            // Connexion fermée (par un bout, ou par Cut).
        }
        bool cutByRelay;
        lock (_gate) cutByRelay = !_pairs.Contains(pair);
        if (fromTarget && pair.TargetSentData && !cutByRelay) Interlocked.Increment(ref _closedByTarget);
        chunks.Writer.TryComplete();
        await writer;
        lock (_gate) _pairs.Remove(pair);
        pair.Close();
    }

    /// <summary>Position dans les trames d'un sens (longueur sur 4 octets gros-boutiste, puis corps), pour savoir où
    /// commence le corps dans un bloc lu.</summary>
    private sealed class FrameCursor
    {
        private readonly byte[] _header = new byte[4];
        private int _headerFill;
        private int _bodyRemaining;

        /// <summary>Avance sur ce bloc ; position de son premier octet de corps, -1 s'il n'en contient pas.</summary>
        public int Advance(ReadOnlySpan<byte> chunk)
        {
            var firstBody = -1;
            var i = 0;
            while (i < chunk.Length)
            {
                if (_bodyRemaining == 0)
                {
                    _header[_headerFill++] = chunk[i++];
                    if (_headerFill < _header.Length) continue;
                    _bodyRemaining = BinaryPrimitives.ReadInt32BigEndian(_header);
                    _headerFill = 0;
                }
                else
                {
                    if (firstBody < 0) firstBody = i;
                    var size = Math.Min(_bodyRemaining, chunk.Length - i);
                    i += size;
                    _bodyRemaining -= size;
                }
            }
            return firstBody;
        }
    }

    private async Task WriteAsync(ChannelReader<byte[]> chunks, NetworkStream destination)
    {
        try
        {
            await foreach (var chunk in chunks.ReadAllAsync(_cts.Token))
            {
                var offset = 0;
                while (offset < chunk.Length)
                {
                    while (_frozen) await Task.Delay(10, _cts.Token);
                    var rate = _bytesPerSecond;
                    var size = rate > 0 ? Math.Min(chunk.Length - offset, Math.Max(1, rate / TicksPerSecond)) : chunk.Length - offset;
                    await destination.WriteAsync(chunk.AsMemory(offset, size), _cts.Token);
                    offset += size;
                    if (rate > 0) await Task.Delay(1000 / TicksPerSecond, _cts.Token);
                }
            }
            // Une fermeture ne passe pas non plus pendant Freeze (comme un Wi-Fi perdu).
            while (_frozen) await Task.Delay(10, _cts.Token);
        }
        catch (Exception)
        {
            // Connexion fermée ou relais arrêté.
        }
    }
}

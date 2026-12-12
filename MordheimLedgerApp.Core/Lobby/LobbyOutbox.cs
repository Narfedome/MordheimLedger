namespace MordheimLedgerApp.Core.Lobby;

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

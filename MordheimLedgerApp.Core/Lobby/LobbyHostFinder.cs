namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Où joindre l'hôte pendant une coupure ou une reprise : son appareil a pu revenir sur le Wi-Fi avec une autre
/// adresse. Écoute les annonces de cette partie (même code) jusqu'à Dispose. Sans écoute possible (pas d'écouteur, port
/// pris, réseau qui bloque la diffusion), seule l'adresse connue reste.</summary>
internal sealed class LobbyHostFinder : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly TaskCompletionSource _heard = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile LobbyAddress? _announced;

    public LobbyHostFinder(LobbyAnnouncementListener? listen, string code)
    {
        if (listen is not null) _ = ListenAsync(listen, code);
    }

    /// <summary>Une annonce de la partie a été entendue : l'hôte la tient toujours.</summary>
    public bool Heard => _announced is not null;

    /// <summary>Adresses à essayer, dans l'ordre : la connue, puis celle de la dernière annonce si elle diffère.</summary>
    public IReadOnlyList<LobbyAddress> Candidates(LobbyRejoinTicket ticket)
    {
        var known = new LobbyAddress(ticket.Host, ticket.Port, ticket.Code);
        return _announced is { } announced && announced != known ? [known, announced] : [known];
    }

    /// <summary>Attend une première annonce, timeout au plus.</summary>
    public async Task WaitForAnnouncementAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        await Task.WhenAny(_heard.Task, Task.Delay(timeout, cancellationToken));

    private async Task ListenAsync(LobbyAnnouncementListener listen, string code)
    {
        try
        {
            await listen(announcement =>
            {
                if (announcement.Code != code) return;
                _announced = announcement.ToAddress();
                _heard.TrySetResult();
            }, _cts.Token);
        }
        catch (Exception)
        {
            // Écoute impossible : l'adresse connue suffit le plus souvent.
        }
    }

    public void Dispose() => _cts.Cancel();
}

using CommunityToolkit.Mvvm.Messaging;
using MordheimLedgerApp.Core.Exchange;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Services;

namespace MordheimLedgerApp.Services;

/// <summary>Partie connectée en cours sur cet appareil (v2, lot 4a - maquette « Partie connectée », variantes 1A et 3A) :
/// connexion d'hôte ou d'invité (Core.Lobby), bande que ce joueur y engage, et bandes adverses lues à la demande dans des
/// bases temporaires (OpponentRosterLoader), effacées à la fin. Une seule partie à la fois. Les événements arrivent sur le
/// thread UI.</summary>
public sealed class LobbySession
{
    private const string PlayerNameKey = "lobby_player_name";

    /// <summary>Ticket de l'invité (LobbyRejoinTicket en JSON), gardé pour reprendre la partie après un relancement de
    /// l'appli (décision 6).</summary>
    private const string RejoinKey = "lobby_rejoin";

    /// <summary>Vainqueurs déclarés (GameResultBoard en JSON), gardés et effacés avec le ticket.</summary>
    private const string ResultsKey = "lobby_results";

    /// <summary>Fichier de préférences à part (shared_prefs/lobby.xml sous Android) : exclu de la sauvegarde Google et du
    /// transfert d'appareil, un ticket n'a de sens que sur l'appareil qui a rejoint la partie.</summary>
    private const string RejoinPreferences = "lobby";

    private readonly ExchangeService _exchange;
    private readonly IWarbandService _warbands;
    private readonly IConnectedGameNotice _notice;

    /// <summary>Registre des captifs de l'invité, gardé et effacé avec le ticket : une appli relancée retrouve ses
    /// échanges.</summary>
    private readonly CaptureLedgerStore _keptCaptures = new(FileSystem.AppDataDirectory,
        (operation, ex) => CrashLogger.LogException($"CaptureLedgerStore.{operation}", ex));

    private readonly Dictionary<string, (string Package, OpponentRoster Roster)> _opponents = new(StringComparer.Ordinal);
    private bool _started;

    /// <summary>Dernier état reçu, comparé au suivant pour annoncer les changements de présence (LobbyPresence.Compare).</summary>
    private LobbySnapshot _previousState = LobbySnapshot.Empty;

    /// <summary>Heure à laquelle cet appareil a vu chaque joueur déconnecté, pour « Déconnecté depuis n min ».</summary>
    private readonly Dictionary<string, DateTime> _disconnectedSince = new(StringComparer.Ordinal);

    /// <summary>Tant qu'un joueur est déconnecté, rafraîchit les écrans pour que « depuis n min » avance.</summary>
    private IDispatcherTimer? _presenceClock;

    public LobbySession(ExchangeService exchange, IWarbandService warbands, IConnectedGameNotice notice)
    {
        _exchange = exchange;
        _warbands = warbands;
        _notice = notice;
        PendingRejoin = LobbyRejoinTicket.FromJson(Preferences.Default.Get<string?>(RejoinKey, null, RejoinPreferences));
    }

    /// <summary>Invité : de quoi reprendre sa place dans la partie (« Reprendre » de la liste des bandes) ; null hors partie
    /// connectée d'invité. Lu au lancement, écrit à l'arrivée dans la partie, gardé pendant une tentative de reprise ;
    /// effacé quand ce joueur la quitte (LeaveAsync), qu'elle se termine (OnClosed), qu'une reprise est refusée ou que la
    /// partie de sa bande est annulée ou sa Fin de partie enregistrée (ForgetRejoin). Jamais déduit de l'état de la bande :
    /// elle n'est pas « en partie » non plus avant la validation d'« Avant la partie ».</summary>
    public LobbyRejoinTicket? PendingRejoin { get; private set; }

    private void RememberRejoin(LobbyRejoinTicket? ticket)
    {
        PendingRejoin = ticket;
        if (ticket is null)
        {
            Preferences.Default.Remove(RejoinKey, RejoinPreferences);
            Preferences.Default.Remove(ResultsKey, RejoinPreferences);
            _keptCaptures.Delete();
        }
        else
        {
            Preferences.Default.Set(RejoinKey, ticket.ToJson(), RejoinPreferences);
        }
    }

    /// <summary>Invité : écrit son registre des captifs après chaque changement. Sans ticket (hôte, partie quittée), rien à
    /// reprendre, donc rien à garder.</summary>
    private void RememberCaptures()
    {
        if (PendingRejoin is not null && Captures is { } captures) _keptCaptures.Save(captures);
    }

    /// <summary>Invité : garde les vainqueurs déclarés, comme son registre des captifs.</summary>
    private void RememberResults()
    {
        if (PendingRejoin is { } ticket) Preferences.Default.Set(ResultsKey, _results.ToJson(ticket.PlayerId), RejoinPreferences);
    }

    /// <summary>Écoute des annonces, pour retrouver un hôte revenu sur le Wi-Fi avec une autre adresse.</summary>
    private static async Task ListenForHostAsync(Action<LobbyAnnouncement> onFound, CancellationToken cancellationToken)
    {
        using var multicast = NetworkLocks.AcquireMulticast();
        await LobbyDiscovery.ListenAsync(onFound, cancellationToken);
    }

    /// <summary>Partie de cette bande annulée (« Annuler la partie ») ou Fin de partie enregistrée : le ticket et le registre
    /// des captifs ne servent plus.</summary>
    public void ForgetRejoin(int warbandId)
    {
        if (PendingRejoin?.IsFor(warbandId) == true) RememberRejoin(null);
    }

    /// <summary>Reprise d'une autre bande qu'entrer dans une partie connectée avec cette bande ferait perdre
    /// (LobbyResume.LostByEntering) : hôte et nom de la bande, pour la confirmation. Null s'il n'y a rien à perdre.</summary>
    public async Task<(string HostName, string WarbandName)?> ResumeLostByEnteringAsync(int warbandId)
    {
        if (PendingRejoin is not { } ticket) return null;
        var ticketWarband = await _warbands.GetWarbandAsync(ticket.WarbandId);
        return LobbyResume.LostByEntering(ticket, ticketWarband, warbandId) ? (ticket.HostName, ticketWarband!.Name) : null;
    }

    /// <summary>Appli relancée : reprend la place de ce joueur dans la partie de cette bande, avec le ticket gardé. Null si
    /// la partie a repris ; sinon la raison du refus (joueur retiré ou parti, partie fermée, bande introuvable), et le ticket ne sert plus ;
    /// il est gardé si l'hôte est injoignable, pour réessayer. Pendant la tentative, il reste en préférence : une appli tuée
    /// à ce moment pourra encore reprendre.</summary>
    public async Task<LobbyCloseReason?> ResumeAsync(int warbandId)
    {
        if (PendingRejoin is not { } ticket || !ticket.IsFor(warbandId)) return LobbyCloseReason.HostClosed;
        if (await _warbands.GetWarbandAsync(warbandId) is not { } warband) return LobbyCloseReason.HostClosed;
        await DisconnectAsync();
        await _departure;
        LobbyClient client;
        try
        {
            client = await LobbyClient.RejoinAsync(ticket, LobbyTimings.Default, ListenForHostAsync);
        }
        catch (Exception ex)
        {
            // Toute erreur autre qu'un refus de l'hôte : hôte vu injoignable, comme un refus ordinaire.
            if (ex is not LobbyJoinException) CrashLogger.LogException("LobbySession.ResumeAsync", ex);
            var reason = (ex as LobbyJoinException)?.Reason ?? LobbyCloseReason.ConnectionLost;
            if (LobbyResume.Refusal(reason) != ResumeRefusal.HostUnreachable) RememberRejoin(null);
            return reason;
        }
        Attach(client, warbandId, _keptCaptures.Load(client.PlayerId),
            GameResultBoard.FromJson(Preferences.Default.Get<string?>(ResultsKey, null, RejoinPreferences), client.PlayerId));
        RememberRejoin(client.WithWarband(warbandId));
        // Playing : sa Fin de partie la quittera. BeforeGame : la fiche rouvre « Avant la partie ». WaitingRoom : l'appelant
        // rouvre la salle d'attente (IsStarted faux).
        var point = LobbyResume.Point(client.GameStartedOnArrival, warband);
        _started = point != ResumePoint.WaitingRoom;
        LocalGameStarted = point == ResumePoint.Playing;
        if (point == ResumePoint.BeforeGame) _pendingStartWarbandId = warbandId;
        client.Listen();
        try
        {
            await ShareWarbandAsync();
            // Ce qui attendait d'être envoyé a disparu avec l'ancienne appli. Annonce aussi le changement.
            await KeepSendAndNotifyAsync(Captures?.Resync());
        }
        catch (Exception ex)
        {
            // Reprise ratée ici (lecture de la bande...) : aucune partie ne doit rester ouverte sans écran. L'hôte voit une
            // coupure et garde la place, le ticket reste : « Réessayer ».
            CrashLogger.LogException("LobbySession.ResumeAsync", ex);
            if (Connection == client)
            {
                client.Drop();
                Detach();
                NotifyChanged();
                return LobbyCloseReason.ConnectionLost;
            }
        }
        // Partie fermée par l'hôte entre-temps : OnClosed a tout défait, l'appelant l'annonce comme un refus.
        if (LastCloseReason is not null) TakeCloseNotice(warbandId);
        return LastCloseReason;
    }

    public ILobbyConnection? Connection { get; private set; }

    /// <summary>Bande engagée par ce joueur.</summary>
    public int? WarbandId { get; private set; }

    public bool IsActive => Connection is not null;
    public LobbySnapshot State => Connection?.State ?? LobbySnapshot.Empty;
    public bool IsStarted => _started;

    /// <summary>Raison de la fin de la dernière partie, pour un écran qui s'ouvre après Ended ; null dès l'entrée dans une
    /// autre, et quand ce joueur l'a quittée lui-même.</summary>
    public LobbyCloseReason? LastCloseReason { get; private set; }

    /// <summary>Fin de partie que l'hôte a décidée et qu'aucun écran n'a encore annoncée : la fiche qui s'ouvrait à ce moment, ou
    /// restée derrière un autre écran, la dira en revenant.</summary>
    private (int WarbandId, LobbyCloseReason Reason)? _closeNotice;

    /// <summary>Fin de la partie de cette bande à annoncer, null s'il n'y en a pas. Prise une seule fois.</summary>
    public LobbyCloseReason? TakeCloseNotice(int warbandId)
    {
        if (_closeNotice is not { } notice || notice.WarbandId != warbandId) return null;
        _closeNotice = null;
        return notice.Reason;
    }

    /// <summary>Début de la coupure de cet invité, null s'il est connecté.</summary>
    private DateTime? _reconnectingSince;

    /// <summary>Partie commencée dont l'hôte ne répond plus à cet invité depuis longtemps : le bandeau propose de continuer
    /// sans elle.</summary>
    public bool IsHostUnanswered => _started && LobbyPresence.HostUnanswered(_reconnectingSince, DateTime.UtcNow);

    /// <summary>Invité coupé de l'hôte, qui retente seul de reprendre sa place : la présence des autres n'est plus à jour.</summary>
    public bool IsReconnecting => Connection is { IsConnected: false };

    /// <summary>Nom de l'hôte de la partie (ce joueur s'il l'est).</summary>
    public string HostName => Connection?.HostName ?? string.Empty;

    /// <summary>Les autres joueurs déconnectés, dont la place est gardée.</summary>
    public IReadOnlyList<LobbyPlayer> DisconnectedPlayers =>
        Connection is { } c ? LobbyPresence.Disconnected(c.State, c.PlayerId) : [];

    /// <summary>Depuis quand ce joueur est vu déconnecté sur cet appareil, null s'il est connecté.</summary>
    public DateTime? DisconnectedSince(string playerId) =>
        _disconnectedSince.TryGetValue(playerId, out var since) ? since : null;

    /// <summary>Cette bande joue la partie connectée (LobbyPresence.IsPlayingWith) : valeurs adverses, échanges, vainqueur
    /// commun. Faux dès que sa Fin de partie est enregistrée, même si l'hôte attend encore ses invités.</summary>
    public bool IsPlayingWith(int warbandId) => LobbyPresence.IsPlayingWith(warbandId, WarbandId, _started, LocalGameFinished);

    /// <summary>Cette bande tient une partie connectée commencée, sa Fin de partie enregistrée ou non : l'onglet Adversaires
    /// de sa fiche, d'où l'hôte retire un joueur ou quitte la partie.</summary>
    public bool IsHeldBy(int warbandId) => LobbyPresence.IsHeldBy(warbandId, WarbandId, _started);

    /// <summary>Joueurs de la partie (hôte compris) ayant engagé une bande, sauf ce joueur.</summary>
    public IReadOnlyList<LobbyPlayer> Opponents =>
        Connection is { } c ? c.State.Players.Where(p => p.Id != c.PlayerId && p.Warband is not null).ToList() : [];

    /// <summary>Invité : bande à lancer (« Lancer la partie ») quand sa fiche s'ouvre, une fois la partie commencée par
    /// l'hôte, ou reprise avant d'avoir été lancée ici. Pris une seule fois (TakePendingStart).</summary>
    private int? _pendingStartWarbandId;

    public event Action? Changed;
    public event Action<LobbyCloseReason>? Ended;

    /// <summary>Partie commencée par l'hôte (levé chez l'hôte aussi).</summary>
    public event Action? Started;

    // --- Fin de partie connectée (v2, lot 4b) -----------------------------------------------------------------

    /// <summary>Captifs de cette partie (propriétaire et capteur), voir Core.Lobby.CaptureLedger.</summary>
    public CaptureLedger? Captures { get; private set; }

    /// <summary>Vainqueur proposé (le premier choisi par un joueur), null tant que personne n'a choisi.</summary>
    public GameResultBoard.Choice? GameResult => _results.First;

    /// <summary>Gardés après la fin de la partie, jusqu'à la suivante : une Fin de partie ouverte montre encore le désaccord.</summary>
    private GameResultBoard _results = new();

    /// <summary>Dernier vainqueur déclaré par chaque joueur (ce joueur compris), pour signaler un désaccord.</summary>
    public IReadOnlyDictionary<string, string?> ResultChoices => _results.Choices;

    /// <summary>Valeurs des bandes adverses connues, pour les champs « Adversaires » du début de partie (outsider, aide
    /// des Dramatis Personae).</summary>
    public IReadOnlyList<int> OpponentRatings => Opponents.Select(p => p.Warband?.Rating).OfType<int>().ToList();

    public string PlayerNameOf(string playerId) => State.Players.FirstOrDefault(p => p.Id == playerId)?.Name ?? "?";

    /// <summary>Déclare le vainqueur à tous (null = match nul). Le premier choix de la partie est proposé aux autres ;
    /// chaque choix suivant leur est aussi envoyé, pour qu'un désaccord se voie.</summary>
    public async Task ProposeResultAsync(string? winnerPlayerId)
    {
        if (Connection is not { } connection) return;
        _results.Declare(connection.PlayerId, winnerPlayerId);
        RememberResults();
        await connection.SendEventAsync(null, LobbyEventKinds.Result, LobbyEventKinds.Serialize(new GameResultPayload(winnerPlayerId)));
    }

    public Task DeclareCaptureAsync(int warriorId, string captorPlayerId, string warriorName, string roleName, string warbandName) =>
        KeepSendAndNotifyAsync(Captures?.Declare(warriorId, captorPlayerId, warriorName, roleName, warbandName));

    public Task CancelCaptureAsync(int warriorId) => KeepSendAndNotifyAsync(Captures?.Cancel(warriorId));
    public Task OfferRansomAsync(string captureId, int amount) => KeepSendAndNotifyAsync(Captures?.Offer(captureId, amount));
    public Task AnswerRansomAsync(string captureId, bool accepted) => KeepSendAndNotifyAsync(Captures?.Answer(captureId, accepted));
    public Task CaptureToTableAsync(string captureId) => KeepSendAndNotifyAsync(Captures?.GoManual(captureId));

    /// <summary>Après un changement du registre des captifs : le garde, envoie ses messages, prévient les écrans.</summary>
    private async Task KeepSendAndNotifyAsync(IReadOnlyList<LobbyOutgoing>? outgoing)
    {
        RememberCaptures();
        if (Connection is { } connection && outgoing is not null)
            foreach (var message in outgoing)
                await connection.SendEventAsync(message.To, message.Kind, message.Payload);
        NotifyChanged();
    }

    private void OnEvent(LobbyEvent message) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (Connection is null) return;
        if (message.Kind == LobbyEventKinds.Result)
        {
            if (LobbyEventKinds.Deserialize<GameResultPayload>(message.Payload) is { } result)
            {
                _results.Declare(message.From, result.WinnerPlayerId);
                RememberResults();
                NotifyChanged();
            }
            return;
        }
        if (Captures?.Apply(message, out var replies) == true)
            _ = UiErrors.RunAsync(() => KeepSendAndNotifyAsync(replies), "LobbySession.OnEvent", showMessage: false);
    });

    private void NotifyChanged()
    {
        Changed?.Invoke();
        WeakReferenceMessenger.Default.Send(new LobbyChangedMessage());
    }

    public static string PlayerName
    {
        get => Preferences.Default.Get(PlayerNameKey, DeviceInfo.Current.Name);
        set => Preferences.Default.Set(PlayerNameKey, value.Trim());
    }

    /// <summary>Crée une partie avec cette bande ; l'appareil en est l'hôte.</summary>
    public async Task<LobbyHost> HostAsync(int warbandId)
    {
        await LeaveAsync();
        await _departure;
        var host = LobbyHost.Start(PlayerName);
        Attach(host, warbandId);
        await ShareOrLeaveAsync();
        return host;
    }

    /// <summary>Rejoint la partie à cette adresse avec cette bande. Lève LobbyJoinException si l'hôte refuse.</summary>
    public async Task JoinAsync(LobbyAddress address, int warbandId)
    {
        await LeaveAsync();
        await _departure;
        var client = await LobbyClient.JoinAsync(address, PlayerName, LobbyTimings.Default, ListenForHostAsync);
        Attach(client, warbandId);
        RememberRejoin(client.WithWarband(warbandId));
        client.Listen();
        await ShareOrLeaveAsync();
    }

    /// <summary>Envoie la bande en entrant dans une partie ; si elle ne peut pas l'être, la quitte : aucune partie ne reste
    /// ouverte sans écran.</summary>
    private async Task ShareOrLeaveAsync()
    {
        try
        {
            await ShareWarbandAsync();
        }
        catch
        {
            await LeaveAsync();
            throw;
        }
    }

    public async Task StartGameAsync()
    {
        if (Connection is LobbyHost host) await host.StartGameAsync();
    }

    /// <summary>La partie de cette bande a réellement commencé sur cet appareil (« Avant la partie » validé) : sa fin
    /// (plus de partie en cours) termine la partie connectée. Avant ce moment, une fiche qui se recharge (fermeture de la
    /// salle d'attente) ne doit pas la prendre pour une fin de partie - recette du 2026-11-15.</summary>
    public bool LocalGameStarted { get; private set; }

    public void MarkLocalGameStarted(int warbandId)
    {
        if (IsPlayingWith(warbandId)) LocalGameStarted = true;
    }

    /// <summary>Hôte : sa Fin de partie est enregistrée, mais la partie reste ouverte pour les invités qui n'ont pas fini la
    /// leur (décision 7) ; elle se ferme seule quand le dernier est parti. Ses échanges de captifs sont à la table
    /// (CaptureLedger.Finish) : il ne peut plus en enregistrer l'issue.</summary>
    public bool LocalGameFinished { get; private set; }

    /// <summary>Invités encore dans la partie (connectés ou non), que l'hôte attend.</summary>
    public int GuestsStillIn => LobbyPresence.GuestsStillIn(State);

    /// <summary>Invités pour qui la partie se fermerait si cet appareil la quittait (hôte) : à confirmer d'abord.</summary>
    public IReadOnlyList<string> GuestsLeftBehind => LobbyPresence.GuestsLeftBehind(Connection?.IsHost == true, State);

    /// <summary>Fin de partie de cette bande enregistrée : l'invité quitte la partie ; l'hôte la garde ouverte tant qu'un
    /// invité y est encore.</summary>
    public async Task FinishLocalGameAsync()
    {
        if (Connection is not { } connection) return;
        if (!connection.IsHost)
        {
            await LeaveAsync();
            return;
        }
        if (LocalGameFinished) return;
        LocalGameFinished = true;
        await KeepSendAndNotifyAsync(Captures?.Finish());
        await CloseIfEveryoneFinishedAsync();
    }

    /// <summary>Hôte : retire un invité déconnecté (« Retirer »). Faux si ce joueur n'est pas déconnecté, ou chez un invité.</summary>
    public async Task<bool> RemovePlayerAsync(string playerId) =>
        Connection is LobbyHost host && await host.RemoveAsync(playerId);

    private async Task CloseIfEveryoneFinishedAsync()
    {
        if (Connection is { } connection && LobbyPresence.HostClosesByItself(connection.IsHost, LocalGameFinished, connection.State))
            await LeaveAsync();
    }

    public bool TakePendingStart(int warbandId)
    {
        if (_pendingStartWarbandId != warbandId) return false;
        _pendingStartWarbandId = null;
        return true;
    }

    /// <summary>Quitte la partie (l'hôte la ferme pour tous) et efface les bandes adverses. Le ticket de reprise est
    /// effacé, même sans partie en cours : héberger ou rejoindre une autre partie abandonne la reprise gardée (confirmée
    /// avant par LobbyConfirmations.GiveUpOtherGameAsync).</summary>
    /// <param name="dataReplaced">Les données de l'appli viennent d'être réinitialisées ou restaurées : l'hôte le dit à ses
    /// invités.</param>
    public Task LeaveAsync(bool dataReplaced = false)
    {
        RememberRejoin(null);
        _closeNotice = null;
        return DisconnectAsync(dataReplaced);
    }

    /// <summary>Départ en cours d'annonce aux autres joueurs, jamais en échec. Entrer dans une autre partie l'attend.</summary>
    private Task _departure = Task.CompletedTask;

    /// <summary>Attente d'un départ annoncé : un hôte présent répond bien avant ; muet, l'annonce continue sans bloquer
    /// l'écran (jusqu'à 5 s).</summary>
    private static readonly TimeSpan DepartureWait = TimeSpan.FromMilliseconds(500);

    /// <summary>Ferme la connexion en cours s'il y en a une, sans toucher au ticket de reprise.</summary>
    private async Task DisconnectAsync(bool dataReplaced = false)
    {
        if (Connection is not { } connection) return;
        Detach();
        _departure = AnnounceDepartureAsync(connection, dataReplaced);
        NotifyChanged();
        await Task.WhenAny(_departure, Task.Delay(DepartureWait));
    }

    private static async Task AnnounceDepartureAsync(ILobbyConnection connection, bool dataReplaced)
    {
        try
        {
            await (connection is LobbyHost host ? host.CloseAsync(dataReplaced) : connection.LeaveAsync());
        }
        catch (Exception ex)
        {
            CrashLogger.LogException("LobbySession.LeaveAsync", ex);
        }
    }

    /// <summary>« Continuer sans » : l'hôte ne répond plus, ce joueur finit seul. Ses échanges en cours passent à la table, et
    /// les écrans l'apprennent comme une partie fermée. Sans effet si l'hôte est revenu entre-temps.</summary>
    public void ContinueWithoutHost()
    {
        if (!IsReconnecting || Connection is not { } connection) return;
        End(LobbyCloseReason.Left);
        _departure = AnnounceDepartureAsync(connection, dataReplaced: false);
    }

    /// <summary>Bande d'un adversaire, lue dans une base temporaire (gardée tant que son paquet ne change pas).</summary>
    public async Task<OpponentRoster?> LoadOpponentAsync(string playerId)
    {
        if (!State.Packages.TryGetValue(playerId, out var package)) return null;
        if (_opponents.TryGetValue(playerId, out var cached) && cached.Package == package) return cached.Roster;
        Directory.CreateDirectory(OpponentFolder);
        var path = Path.Combine(OpponentFolder, $"{playerId}.db3");
        var roster = await Task.Run(() => OpponentRosterLoader.LoadAsync(path, OfficialContentService.OpenEmbeddedSeedAsync,
            ExchangeArchive.FromJson(package), LocalizationService.Instance.Language));
        _opponents[playerId] = (package, roster);
        return roster;
    }

    private static string OpponentFolder => Path.Combine(FileSystem.CacheDirectory, "lobby");

    private async Task ShareWarbandAsync()
    {
        if (Connection is not { } connection || WarbandId is not { } warbandId) return;
        var warband = await _warbands.GetWarbandAsync(warbandId) ?? throw new InvalidOperationException($"Bande {warbandId} introuvable");
        // Photos laissées de côté : la bande adverse ne s'affiche qu'en lecture, le temps de la partie.
        var package = await _exchange.ExportWarbandsAsync(new[] { warbandId }, new ExchangeExportOptions(IncludePhotos: false));
        var warriors = await _warbands.GetWarriorsAsync(warbandId, LocalizationService.Instance.Language);
        var summary = new LobbyWarbandSummary(warband.Name,
            await _warbands.GetWarbandArchetypeNameAsync(warband.WarbandArchetypeId, LocalizationService.Instance.Language),
            warriors.Where(w => w.Status is not (Core.Models.WarriorStatus.Dead or Core.Models.WarriorStatus.Retired)).Sum(w => w.HeadCount),
            await _warbands.GetWarbandRatingAsync(warbandId));
        await connection.SetWarbandAsync(ExchangeArchive.ToJson(package), summary);
    }

    /// <summary>Un invité n'entend l'hôte qu'après LobbyClient.Listen, à appeler une fois le ticket de reprise et l'état de
    /// la partie écrits : une fermeture déjà arrivée les efface.</summary>
    private void Attach(ILobbyConnection connection, int warbandId, CaptureLedger? captures = null, GameResultBoard? results = null)
    {
        Connection = connection;
        WarbandId = warbandId;
        LastCloseReason = null;
        _closeNotice = null;
        _started = false;
        connection.StateChanged += OnStateChanged;
        connection.Closed += OnClosed;
        connection.EventReceived += OnEvent;
        connection.ConnectionChanged += OnConnectionChanged;
        _previousState = connection.State;
        Captures = captures ?? new CaptureLedger(connection.PlayerId);
        _results = results ?? new GameResultBoard();
        _notice.Show(connection.HostName, connection.State.Players.Count);
    }

    private void Detach()
    {
        if (Connection is { } connection)
        {
            connection.StateChanged -= OnStateChanged;
            connection.Closed -= OnClosed;
            connection.EventReceived -= OnEvent;
            connection.ConnectionChanged -= OnConnectionChanged;
        }
        _notice.Hide();
        _previousState = LobbySnapshot.Empty;
        _disconnectedSince.Clear();
        _reconnectingSince = null;
        UpdatePresenceClock();
        Captures = null;
        Connection = null;
        WarbandId = null;
        _started = false;
        LocalGameStarted = false;
        LocalGameFinished = false;
        _pendingStartWarbandId = null;
        _opponents.Clear();
        try
        {
            if (Directory.Exists(OpponentFolder)) Directory.Delete(OpponentFolder, recursive: true);
        }
        catch (IOException)
        {
            // Une base encore ouverte : le cache sera vidé au prochain départ.
        }
    }

    private void OnStateChanged(LobbySnapshot snapshot) => MainThread.BeginInvokeOnMainThread(async () =>
    {
        if (Connection is not { } connection) return;
        var notices = LobbyPresence.Compare(_previousState, snapshot, connection.PlayerId);
        _previousState = snapshot;
        _notice.Show(connection.HostName, snapshot.Players.Count);
        // Joueur absent, parti maintenant ou pendant que cet appareil était coupé ou relancé : ses échanges de captifs en
        // cours passent à la table.
        if (Captures?.KeepOnlyPresent(snapshot.Players.Select(p => p.Id).ToList()) == true) RememberCaptures();
        TrackDisconnections(snapshot, connection.PlayerId);
        if (notices.Count > 0) WeakReferenceMessenger.Default.Send(new LobbyPresenceMessage(notices));
        if (snapshot.Started && !_started)
        {
            _started = true;
            if (!Connection.IsHost) _pendingStartWarbandId = WarbandId;
            Started?.Invoke();
        }
        Changed?.Invoke();
        WeakReferenceMessenger.Default.Send(new LobbyChangedMessage());
        try
        {
            await CloseIfEveryoneFinishedAsync();
        }
        catch (Exception ex)
        {
            // Lambda async passée à BeginInvokeOnMainThread = async void : une exception non rattrapée fermerait l'appli.
            CrashLogger.LogException("LobbySession.OnStateChanged", ex);
        }
    });

    /// <summary>Invité coupé (false) ou revenu (true) : le bandeau passe de « Reconnexion… » à « De retour dans la partie ».
    /// Le retour de ce joueur est annoncé comme celui d'un autre, avec son propre id.</summary>
    private void OnConnectionChanged(bool connected) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (Connection is not { } connection) return;
        _reconnectingSince = connected ? null : _reconnectingSince ?? DateTime.UtcNow;
        if (!connected)
            Application.Current!.Dispatcher.DispatchDelayed(LobbyPresence.HostUnansweredAfter + TimeSpan.FromSeconds(1), () =>
            {
                if (IsHostUnanswered) NotifyChanged();
            });
        // L'hôte a pu revenir à une autre adresse : « Reprendre » doit la connaître.
        if (connected && connection is LobbyClient client && PendingRejoin is { } ticket) RememberRejoin(client.WithWarband(ticket.WarbandId));
        if (connected)
            WeakReferenceMessenger.Default.Send(new LobbyPresenceMessage(
                new[] { new PresenceNotice(connection.PlayerId, PlayerNameOf(connection.PlayerId), PresenceChange.Returned) }));
        NotifyChanged();
    });

    private void TrackDisconnections(LobbySnapshot snapshot, string selfId)
    {
        var disconnected = LobbyPresence.Disconnected(snapshot, selfId).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in _disconnectedSince.Keys.Where(id => !disconnected.Contains(id)).ToList())
            _disconnectedSince.Remove(id);
        foreach (var id in disconnected)
            _disconnectedSince.TryAdd(id, DateTime.UtcNow);
        UpdatePresenceClock();
    }

    private void UpdatePresenceClock()
    {
        if (_disconnectedSince.Count == 0)
        {
            _presenceClock?.Stop();
            return;
        }
        if (_presenceClock is null)
        {
            _presenceClock = Application.Current!.Dispatcher.CreateTimer();
            _presenceClock.Interval = TimeSpan.FromSeconds(30);
            _presenceClock.Tick += (_, _) => NotifyChanged();
        }
        if (!_presenceClock.IsRunning) _presenceClock.Start();
    }

    private void OnClosed(LobbyCloseReason reason) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (Connection is not null) End(reason);
    });

    /// <summary>La partie s'arrête ici sans que ce joueur l'ait quittée par un écran : fermée par l'hôte, retour refusé, ou hôte
    /// qui ne répond plus.</summary>
    private void End(LobbyCloseReason reason)
    {
        // Plus personne pour répondre : les échanges de captifs en cours passent à la table (la Fin de partie garde le
        // registre, voir InjuryStepsViewModel) - recette du 2026-12-11.
        Captures?.GameClosed();
        RememberRejoin(null);
        var playing = _started ? WarbandId : null;
        Detach();
        LastCloseReason = reason;
        _closeNotice = playing is { } warbandId ? (warbandId, reason) : null;
        // Fin annoncée avant le rafraîchissement : la fiche sait encore qu'elle jouait cette partie.
        Ended?.Invoke(reason);
        WeakReferenceMessenger.Default.Send(new LobbyEndedMessage(reason));
        NotifyChanged();
    }
}

/// <summary>La partie connectée a changé (joueurs, lancement, fin) - pour les écrans qui ne s'abonnent pas à LobbySession
/// (référence faible : une fiche fermée ne reste pas en mémoire).</summary>
public sealed record LobbyChangedMessage;

/// <summary>Présence des autres joueurs changée (déconnecté, revenu, parti), ou retour de ce joueur après une coupure
/// (notice à son propre id). Pour le bandeau de présence.</summary>
public sealed record LobbyPresenceMessage(IReadOnlyList<Core.Lobby.PresenceNotice> Notices);

/// <summary>La partie connectée s'est terminée sans que ce joueur la quitte (fermée par l'hôte, ou
/// retour refusé après une coupure).</summary>
public sealed record LobbyEndedMessage(Core.Lobby.LobbyCloseReason Reason);

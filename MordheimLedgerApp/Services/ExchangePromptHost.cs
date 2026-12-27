using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Features.Lobby;
using MordheimLedgerApp.Presentation.Lobby;

namespace MordheimLedgerApp.Services;

/// <summary>Tient la fenêtre d'échange pendant la partie connectée et l'affiche par-dessus l'écran où se trouve le joueur
/// (fiche, liste, Fin de partie). Observe la partie et l'écran ; <see cref="ExchangePromptRules"/> décide quand l'ouvrir et
/// la fermer. Un seul pour l'appareil, branché sur la fenêtre de l'appli par App.CreateWindow. Tout se passe sur le thread
/// UI.</summary>
public sealed class ExchangePromptHost : ObservableObject
{
    /// <summary>Attente avant de redemander la décision, et calme exigé avant d'ouvrir : à la fermeture d'une confirmation,
    /// l'écran du dessous enchaîne souvent sur un changement de page.</summary>
    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>Une navigation annoncée mais jamais terminée (annulée) ne bloque pas la fenêtre au-delà.</summary>
    private static readonly TimeSpan NavigationTimeout = TimeSpan.FromSeconds(5);

    private readonly LobbySession _lobby;
    private readonly IWarbandService _warbands;

    private Window? _window;
    private Shell? _shell;
    private bool _isStopped;
    private bool _retryScheduled;

    /// <summary>Échéances sur Environment.TickCount64, dépassées = plus de navigation en cours, écran calme.</summary>
    private long _navigatingUntil;
    private long _settlingUntil;

    /// <summary>Registre de la partie suivie : chaque partie a le sien, même rejouée avec la même bande.</summary>
    private CaptureLedger? _captures;
    private LobbyConnectedGame? _game;
    private int _warbandId;
    private string? _treasuryReadFor;
    private ExchangePromptViewModel? _prompt;

    /// <summary>Dialog affiché, ou en train de s'ouvrir ou de se fermer.</summary>
    private ExchangePromptDialog? _dialog;

    public ExchangePromptHost(LobbySession lobby, IWarbandService warbands)
    {
        _lobby = lobby;
        _warbands = warbands;
        WeakReferenceMessenger.Default.Register<LobbyChangedMessage>(this, (r, _) => ((ExchangePromptHost)r).FollowGame());
        WeakReferenceMessenger.Default.Register<LobbyEndedMessage>(this, (r, _) => ((ExchangePromptHost)r).FollowGame());
    }

    /// <summary>Échanges de la partie connectée en cours, null hors partie : la puce de la Fin de partie s'y lie.</summary>
    public ExchangePromptViewModel? Prompt
    {
        get => _prompt;
        private set => SetProperty(ref _prompt, value);
    }

    /// <summary>Suit cette fenêtre de l'appli. Android peut en recréer une : l'ancienne est lâchée, avec le dialog qu'elle
    /// montrait.</summary>
    public void Attach(Window window, Shell shell)
    {
        if (_window is { } previous)
        {
            previous.ModalPushed -= OnModalPushed;
            previous.ModalPopped -= OnModalPopped;
            previous.Stopped -= OnStopped;
            previous.Resumed -= OnForeground;
            previous.Activated -= OnForeground;
        }
        _window = window;
        _dialog = null;
        _isStopped = false;
        window.ModalPushed += OnModalPushed;
        window.ModalPopped += OnModalPopped;
        window.Stopped += OnStopped;
        window.Resumed += OnForeground;
        window.Activated += OnForeground;

        if (ReferenceEquals(_shell, shell)) return;
        _shell = shell;
        shell.Navigating += OnNavigating;
        shell.Navigated += OnNavigated;
    }

    // --- Partie connectée -----------------------------------------------------------------------------------------

    /// <summary>Un ViewModel neuf par partie, lâché dès qu'elle se termine ou que ce joueur la quitte.</summary>
    private void FollowGame()
    {
        var warbandId = _lobby.WarbandId is { } id && _lobby.IsPlayingWith(id) ? id : (int?)null;
        var captures = warbandId is null ? null : _lobby.Captures;
        if (ReferenceEquals(captures, _captures)) return;

        if (Prompt is { } previous)
        {
            previous.PropertyChanged -= OnPromptChanged;
            previous.Dispose();
        }
        _game?.Dispose();
        _game = null;
        _captures = captures;
        _treasuryReadFor = null;

        if (captures is null || warbandId is not { } playing)
        {
            Prompt = null;
        }
        else
        {
            _warbandId = playing;
            _game = new LobbyConnectedGame(_lobby, playing);
            var prompt = new ExchangePromptViewModel(_game, LocalizationService.Instance);
            prompt.PropertyChanged += OnPromptChanged;
            Prompt = prompt;
            ReadTreasury(prompt);
        }
        Evaluate();
    }

    private void OnPromptChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ExchangePromptViewModel prompt) return;
        switch (e.PropertyName)
        {
            case nameof(ExchangePromptViewModel.Current) when prompt.Current?.CaptureId != _treasuryReadFor:
                ReadTreasury(prompt);
                break;
            case nameof(ExchangePromptViewModel.IsOpen):
                if (prompt.IsOpen) ReadTreasury(prompt);
                Evaluate();
                break;
        }
    }

    /// <summary>Or enregistré de la bande, comme sous le jet 61 : une rançon payée n'est débitée qu'à Terminer.</summary>
    private void ReadTreasury(ExchangePromptViewModel prompt)
    {
        _treasuryReadFor = prompt.Current?.CaptureId;
        if (_treasuryReadFor is null) return;
        var warbandId = _warbandId;
        _ = UiErrors.RunAsync(async () => prompt.Treasury = (await _warbands.GetWarbandAsync(warbandId))?.Treasury,
            "ExchangePromptHost.ReadTreasury", showMessage: false);
    }

    // --- Écran ----------------------------------------------------------------------------------------------------

    private void OnModalPushed(object? sender, ModalPushedEventArgs e) => Evaluate();

    private void OnModalPopped(object? sender, ModalPoppedEventArgs e) => SettleThenEvaluate();

    private void OnStopped(object? sender, EventArgs e) => _isStopped = true;

    private void OnForeground(object? sender, EventArgs e)
    {
        _isStopped = false;
        SettleThenEvaluate();
    }

    private void OnNavigating(object? sender, ShellNavigatingEventArgs e)
    {
        if (!e.Cancelled) _navigatingUntil = Deadline(NavigationTimeout);
    }

    private void OnNavigated(object? sender, ShellNavigatedEventArgs e)
    {
        _navigatingUntil = 0;
        SettleThenEvaluate();
    }

    private void SettleThenEvaluate()
    {
        _settlingUntil = Deadline(SettleDelay);
        Evaluate();
    }

    private static long Deadline(TimeSpan delay) => Environment.TickCount64 + (long)delay.TotalMilliseconds;

    private static bool IsPending(long deadline) => Environment.TickCount64 < deadline;

    private ExchangePromptScreen ReadScreen()
    {
        // Pas encore le Shell (premier accueil) : comme couvert.
        var modals = _window?.Page is Shell shell && ReferenceEquals(shell, _shell) ? shell.Navigation.ModalStack : null;
        var isCovered = modals is null
            || (_dialog is null ? modals.Count > 0 : modals.Count == 0 || !ReferenceEquals(modals[^1], PageOf(_dialog)));
        return new ExchangePromptScreen(
            IsShown: _dialog is not null,
            IsCovered: isCovered,
            IsForeground: IsForeground(),
            IsNavigating: DialogNavigationGate.IsBusy || IsPending(_navigatingUntil),
            IsBusy: LoadingService.IsAnyLoading || IsPending(_settlingUntil));
    }

    private bool IsForeground()
    {
        if (_isStopped) return false;
#if ANDROID
        // Vrai dès l'arrêt de l'activité et encore pendant son retour (Resumed) : y pousser une page modale lève une exception.
        if (_window?.Handler?.PlatformView is AndroidX.Fragment.App.FragmentActivity { SupportFragmentManager.IsStateSaved: true }) return false;
#endif
        return true;
    }

    private static Page? PageOf(Element element)
    {
        Element? current = element;
        while (current is not null and not Page) current = current.Parent;
        return current as Page;
    }

    // --- Fenêtre --------------------------------------------------------------------------------------------------

    private void Evaluate()
    {
        // Le dialog d'une partie terminée se ferme, même si la suivante a déjà un échange à montrer.
        var isCurrent = _dialog is null || (_dialog.BindingContext as ExchangePromptDialogViewModel)?.Prompt == Prompt;
        // Partie que ce joueur quitte : LobbySession a déjà lâché son registre, mais ne l'annonce qu'une fois son départ
        // envoyé. D'ici là, une réponse ne partirait plus.
        var isPlaying = ReferenceEquals(_lobby.Captures, _captures);
        var wanted = isCurrent && isPlaying && Prompt?.IsOpen == true;
        switch (ExchangePromptRules.Decide(wanted, ReadScreen()))
        {
            case ExchangePromptAction.Open when Prompt is { } prompt && _shell is { } shell:
                _ = UiErrors.RunAsync(() => ShowAsync(prompt, shell), "ExchangePromptHost.Show");
                break;
            case ExchangePromptAction.Close:
                (_dialog?.BindingContext as ExchangePromptDialogViewModel)?.Dismiss();
                break;
            case ExchangePromptAction.Retry:
                ScheduleRetry();
                break;
        }
    }

    private void ScheduleRetry()
    {
        if (_retryScheduled || _window is not { } window) return;
        _retryScheduled = true;
        window.Dispatcher.DispatchDelayed(SettleDelay, () =>
        {
            _retryScheduled = false;
            Evaluate();
        });
    }

    private async Task ShowAsync(ExchangePromptViewModel prompt, Shell shell)
    {
        var dialog = new ExchangePromptDialog(new ExchangePromptDialogViewModel(prompt));
        _dialog = dialog;
        // Affichage réel : la vue rejoint l'écran. Le dialog a pu attendre son tour derrière une autre page modale.
        dialog.Loaded += (_, _) => prompt.Appeared();
        var dismissed = false;
        try
        {
            dismissed = await DialogStack.Instance.PushAsync(dialog, shell);
        }
        finally
        {
            if (ReferenceEquals(_dialog, dialog)) _dialog = null;
            // Fermée par la plateforme, ou jamais ouverte : comme « Plus tard », sinon elle se rouvrirait aussitôt.
            if (!dismissed) prompt.LaterCommand.Execute(null);
            Evaluate();
        }
    }
}

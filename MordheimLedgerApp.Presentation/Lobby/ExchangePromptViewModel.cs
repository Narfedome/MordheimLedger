using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.Lobby;

/// <summary>Fenêtre d'échange de la partie connectée : montre un à un, par ordre d'arrivée, les échanges qui attendent ce
/// joueur (proposer une rançon pour un captif, répondre à une rançon proposée). S'ouvre seule à l'arrivée d'un échange ;
/// après « Plus tard », seulement pour un échange plus récent. Dispose : cesse d'écouter la partie.</summary>
public sealed partial class ExchangePromptViewModel : ObservableObject, IDisposable
{
    /// <summary>Pas des boutons d'ajustement de la rançon.</summary>
    private const int RansomStep = 5;

    /// <summary>Temps laissé pour voir ce qui vient d'apparaître (la fenêtre, ou un autre échange), avant qu'un appui y
    /// réponde.</summary>
    private static readonly TimeSpan AnswerDelay = TimeSpan.FromMilliseconds(600);

    private readonly IConnectedGame _game;
    private readonly ILocalizer _loc;
    private readonly TimeProvider _time;
    private IReadOnlyList<AwaitingExchange> _queue = [];

    /// <summary>L'échange de tête tel qu'il est affiché.</summary>
    private Capture? _shown;

    /// <summary>Dernière arrivée vue au moment de « Plus tard » : seul un échange plus récent rouvre la fenêtre.</summary>
    private long _postponedUpTo = -1;

    /// <summary>Instant où ce que voit le joueur a changé sans qu'il le demande : échange montré remplacé, ou fenêtre
    /// apparue seule (horloge de <see cref="_time"/>) ; null si jamais.</summary>
    private long? _changedAt;

    /// <summary>Fenêtre ouverte par le joueur (<see cref="Reopen"/>), jusqu'à sa fermeture.</summary>
    private bool _openedByPlayer;

    private bool _isOpen;
    private bool _isSending;
    private int _ransomAmount;
    private string _ransomText = string.Empty;

    public ExchangePromptViewModel(IConnectedGame game, ILocalizer loc, TimeProvider? time = null)
    {
        _game = game;
        _loc = loc;
        _time = time ?? TimeProvider.System;
        _game.Changed += OnGameChanged;
        _game.Ended += OnGameEnded;
        Refresh();
    }

    public bool IsOpen
    {
        get => _isOpen;
        private set
        {
            if (!value) _openedByPlayer = false;
            SetProperty(ref _isOpen, value);
        }
    }

    /// <summary>Échange montré : le premier arrivé, null quand rien n'attend ce joueur.</summary>
    public AwaitingExchange? Current => _queue.Count > 0 ? _queue[0] : null;

    /// <summary>Ce joueur tient le captif : il propose une rançon.</summary>
    public bool IsCaptor => Current?.Kind == ExchangeAwaiting.RansomOffer;

    /// <summary>Le captif est à ce joueur : il répond à la rançon proposée.</summary>
    public bool IsOwner => Current?.Kind == ExchangeAwaiting.RansomAnswer;

    public string Title => Current?.Kind switch
    {
        ExchangeAwaiting.RansomOffer => _loc["ExchangeCaptiveTitle"],
        ExchangeAwaiting.RansomAnswer => _loc["ExchangeOfferTitle"],
        _ => string.Empty,
    };

    public string Text => (Current?.Kind, _shown) switch
    {
        (ExchangeAwaiting.RansomOffer, { } c) =>
            string.Format(_loc["ExchangeCaptiveText"], c.WarriorName, c.RoleName, _game.PlayerNameOf(c.OwnerPlayerId)),
        (ExchangeAwaiting.RansomAnswer, { } c) =>
            string.Format(_loc["ExchangeOfferText"], _game.PlayerNameOf(c.CaptorPlayerId), c.WarriorName, c.Amount),
        _ => string.Empty,
    };

    /// <summary>Rang de l'échange montré (« 1 sur 2 ») : toujours le premier, une réponse le retire de la file.</summary>
    public string PositionText => Current is null ? string.Empty : string.Format(_loc["ExchangePosition"], 1, _queue.Count);

    /// <summary>Trésorerie de la bande engagée, posée par l'appli ; null si elle n'est pas connue.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TreasuryText))]
    private int? treasury;

    /// <summary>Rançon demandée à ce joueur, null s'il est le capteur.</summary>
    private int? AskedAmount => IsOwner ? _shown?.Amount : null;

    public string TreasuryText => Treasury is { } gold && AskedAmount is { } amount
        ? string.Format(_loc["ExchangeTreasury"], gold, gold - amount)
        : string.Empty;

    /// <summary>Texte du bouton Payer, avec le montant.</summary>
    public string PayText => AskedAmount is { } amount ? string.Format(_loc["ExchangePay"], amount) : string.Empty;

    public int PendingCount => _queue.Count;

    public bool HasPending => PendingCount > 0;

    /// <summary>Texte de la puce qui rouvre la fenêtre.</summary>
    public string PendingText => PendingCount switch
    {
        0 => string.Empty,
        1 => _loc["ExchangePendingChipOne"],
        _ => string.Format(_loc["ExchangePendingChip"], PendingCount),
    };

    /// <summary>Rançon que le capteur propose, jamais négative ; revient à 0 quand l'échange montré change.</summary>
    public int RansomAmount
    {
        get => _ransomAmount;
        set
        {
            // Une saisie négative est annoncée même sans changement : la vue relit 0.
            if (!SetProperty(ref _ransomAmount, Math.Max(0, value)) && value < 0) OnPropertyChanged();
            if (ReadAmount(RansomText) != RansomAmount) RansomText = RansomAmount == 0 ? string.Empty : RansomAmount.ToString();
        }
    }

    /// <summary>Rançon dans le champ de saisie. Vide au départ et quand l'échange montré change : un « 0 » prérempli y
    /// devenait 250 quand le joueur tapait 25. Vide ou illisible : 0, sans réécrire ce que le joueur tape.</summary>
    public string RansomText
    {
        get => _ransomText;
        set
        {
            if (SetProperty(ref _ransomText, value)) RansomAmount = ReadAmount(value);
        }
    }

    private static int ReadAmount(string text) => int.TryParse(text, out var amount) ? amount : 0;

    [RelayCommand]
    private void Increase() => RansomAmount += RansomStep;

    [RelayCommand]
    private void Decrease() => RansomAmount -= RansomStep;

    /// <summary>Capteur : propose <see cref="RansomAmount"/>.</summary>
    [RelayCommand]
    private Task Propose() => AnswerAsync(ExchangeAwaiting.RansomOffer, c => _game.OfferRansomAsync(c.Id, RansomAmount));

    /// <summary>Propriétaire : paie la rançon affichée.</summary>
    [RelayCommand]
    private Task Pay() => AnswerAsync(ExchangeAwaiting.RansomAnswer, c => _game.AnswerRansomAsync(c.Id, accepted: true));

    [RelayCommand]
    private Task Refuse() => AnswerAsync(ExchangeAwaiting.RansomAnswer, c => _game.AnswerRansomAsync(c.Id, accepted: false));

    /// <summary>L'un ou l'autre : « À la table ».</summary>
    [RelayCommand]
    private Task ToTable() => AnswerAsync(null, c => _game.CaptureToTableAsync(c.Id));

    private bool JustChanged => _changedAt is { } at && _time.GetElapsedTime(at) < AnswerDelay;

    /// <summary>Envoie la réponse à l'échange affiché et montre le suivant sans attendre la fin de l'envoi. Pendant
    /// l'envoi, et juste après un changement à l'écran, un appui est ignoré : il visait ce qui s'y trouvait avant. Un échange
    /// réglé ou modifié depuis l'affichage n'est pas envoyé, l'écran se met seulement à jour.</summary>
    /// <param name="kind">Côté à qui la commande appartient, null pour les deux.</param>
    private async Task AnswerAsync(ExchangeAwaiting? kind, Func<Capture, Task> send)
    {
        if (_isSending || JustChanged || _shown is not { } shown || (kind is not null && Current?.Kind != kind)) return;
        if (_game.FindExchange(shown.Id) != shown)
        {
            Refresh();
            return;
        }
        _isSending = true;
        try
        {
            var sending = send(shown);
            Refresh();
            await sending;
        }
        finally
        {
            _isSending = false;
        }
    }

    /// <summary>« Plus tard » : ferme sans répondre, la file reste.</summary>
    [RelayCommand]
    private void Later()
    {
        if (HasPending) _postponedUpTo = _queue.Max(e => e.Arrival);
        IsOpen = false;
    }

    /// <summary>Rouvre la fenêtre sur les échanges remis à plus tard.</summary>
    [RelayCommand]
    private void Reopen()
    {
        if (IsOpen || !HasPending) return;
        _openedByPlayer = true;
        _changedAt = null;
        IsOpen = true;
    }

    /// <summary>La fenêtre vient d'apparaître à l'écran, parfois bien après <see cref="IsOpen"/> : elle attend derrière un
    /// dialog. Si elle s'est ouverte seule, un appui destiné à l'écran du dessous ne doit pas y répondre.</summary>
    public void Appeared()
    {
        if (!_openedByPlayer) _changedAt = _time.GetTimestamp();
    }

    public void Dispose()
    {
        _game.Changed -= OnGameChanged;
        _game.Ended -= OnGameEnded;
    }

    private void OnGameChanged(object? sender, EventArgs e) => Refresh();

    private void OnGameEnded(object? sender, LobbyCloseReason e) => Refresh();

    private void Refresh()
    {
        var previous = _shown;
        _queue = _game.AwaitingMe();
        _shown = Current is { } current ? _game.FindExchange(current.CaptureId) : null;
        if (_shown?.Id != previous?.Id) RansomText = string.Empty;
        // Réglé, remplacé ou montant changé pendant l'affichage ; même si la file se vide, le suivant peut arriver aussitôt.
        if (IsOpen && previous is not null && _shown != previous) _changedAt = _time.GetTimestamp();
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(IsCaptor));
        OnPropertyChanged(nameof(IsOwner));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(PositionText));
        OnPropertyChanged(nameof(TreasuryText));
        OnPropertyChanged(nameof(PayText));
        OnPropertyChanged(nameof(PendingCount));
        OnPropertyChanged(nameof(HasPending));
        OnPropertyChanged(nameof(PendingText));
        // En dernier : la vue qui s'ouvre lit des textes à jour.
        IsOpen = HasPending && (IsOpen || _queue.Any(e => e.Arrival > _postponedUpTo));
    }
}

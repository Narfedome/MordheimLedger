using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Warriors;

/// <summary>Un adversaire qui a pu capturer un guerrier.</summary>
public sealed record CaptorOption(string PlayerId, string Label);

/// <summary>Captif connecté vu de son propriétaire (maquette « Fin de partie connectée », variante A : sous le jet 61 de
/// l'étape Blessures). Reflète l'état du registre (LobbySession.Captures) ; les actions passent par le ViewModel.</summary>
public sealed partial class ConnectedCaptureState : ObservableObject
{
    private readonly ILocalizer _loc;
    private readonly WarriorOutcomeRow _row;

    public ConnectedCaptureState(ILocalizer loc, WarriorOutcomeRow row, IReadOnlyList<CaptorOption> captors)
    {
        _loc = loc;
        _row = row;
        Captors = captors;
        // Un seul adversaire : c'est lui, rien à choisir.
        if (captors.Count == 1) selectedCaptor = captors[0];
    }

    public IReadOnlyList<CaptorOption> Captors { get; }
    public bool HasSeveralCaptors => Captors.Count > 1;

    [ObservableProperty]
    private CaptorOption? selectedCaptor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaiting), nameof(HasOffer), nameof(IsManual), nameof(IsSettled))]
    private CaptureStatus? status;

    [ObservableProperty]
    private string statusText = string.Empty;

    [ObservableProperty]
    private string offerText = string.Empty;

    [ObservableProperty]
    private string treasuryText = string.Empty;

    public bool IsWaiting => Status is CaptureStatus.AwaitingOffer || (Status is null && SelectedCaptor is not null);
    public bool HasOffer => Status is CaptureStatus.Offered;
    public bool IsManual => Status is CaptureStatus.Manual;
    public bool IsSettled => Status is CaptureStatus.Accepted or CaptureStatus.Refused;

    /// <summary>Le propriétaire doit encore attendre ou répondre : la ligne bloque Suivant.</summary>
    public bool IsPending => !IsManual && !IsSettled;

    partial void OnStatusChanged(CaptureStatus? value) => _row.NotifyConnectedCaptureChanged();

    private bool _localManual;

    /// <summary>« Décider à la table » avant même d'avoir déclaré le captif (capteur pas encore choisi).</summary>
    public void GoManualLocally()
    {
        _localManual = true;
        Status = CaptureStatus.Manual;
    }

    public void Update(Capture? capture, int treasury)
    {
        Status = capture?.Status ?? (_localManual ? CaptureStatus.Manual : null);
        var captor = SelectedCaptor?.Label ?? string.Empty;
        var loc = _loc;
        StatusText = Status switch
        {
            CaptureStatus.AwaitingOffer => string.Format(loc["ConnectedCaptureWaiting"], captor),
            CaptureStatus.Offered => string.Empty, // la proposition s'affiche en dessous (OfferText)
            CaptureStatus.Accepted => string.Format(loc["ConnectedCapturePaid"], capture?.Amount),
            CaptureStatus.Refused => loc["ConnectedCaptureRefused"],
            CaptureStatus.Manual => loc["ConnectedCaptureManual"],
            _ => SelectedCaptor is null ? loc["ConnectedCaptureChooseCaptor"] : string.Format(loc["ConnectedCaptureWaiting"], captor),
        };
        OfferText = capture is { Status: CaptureStatus.Offered, Amount: { } amount } ? string.Format(loc["ConnectedCaptureOffer"], captor, amount) : string.Empty;
        TreasuryText = capture is { Status: CaptureStatus.Offered, Amount: { } price }
            ? string.Format(loc["ConnectedCaptureTreasury"], treasury, treasury - price)
            : string.Empty;
    }
}

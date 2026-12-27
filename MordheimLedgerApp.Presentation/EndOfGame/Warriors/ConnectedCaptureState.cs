using System.Collections.ObjectModel;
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

    /// <param name="loc">Textes.</param>
    /// <param name="row">Ligne du guerrier.</param>
    /// <param name="captors">Adversaires encore dans la partie.</param>
    /// <param name="known">Échange que le registre porte déjà (appli relancée) : son capteur est repris, jamais remplacé par
    /// un autre s'il est parti.</param>
    public ConnectedCaptureState(ILocalizer loc, WarriorOutcomeRow row, IReadOnlyList<CaptorOption> captors, Capture? known = null)
    {
        _loc = loc;
        _row = row;
        Captors = [.. captors];
        // Un seul adversaire : c'est lui, rien à choisir.
        if (known is not null) selectedCaptor = captors.FirstOrDefault(c => c.PlayerId == known.CaptorPlayerId);
        else if (captors.Count == 1) selectedCaptor = captors[0];
    }

    /// <summary>Le jet 61 a été saisi pendant cette Fin de partie : le quitter retire la déclaration. Faux à l'ouverture, où
    /// un échange peut déjà être connu alors que le jet reste à ressaisir.</summary>
    public bool WasRolled { get; set; }

    /// <summary>Adversaires encore dans la partie (KeepOnlyPresent), et le capteur d'un échange en cours même s'il est parti.</summary>
    public ObservableCollection<CaptorOption> Captors { get; }

    /// <summary>Aucun capteur désigné alors que l'échange n'est ni tranché ni à la table (celui d'un échange connu a pu
    /// partir).</summary>
    public bool MustChooseCaptor => SelectedCaptor is null && IsPending;

    /// <summary>Liste des adversaires : dès qu'il y en a plusieurs, ou qu'il faut désigner le seul qui reste.</summary>
    public bool ShowCaptorChoice => Captors.Count > 1 || (Captors.Count == 1 && MustChooseCaptor);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCaptorChoice))]
    private CaptorOption? selectedCaptor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaiting), nameof(HasOffer), nameof(IsManual), nameof(IsSettled), nameof(ShowCaptorChoice))]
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

    /// <summary>Un adversaire parti pendant la Fin de partie n'est plus proposé. Le capteur d'un échange reste désigné :
    /// l'échange se règle à la table, ou l'est déjà.</summary>
    public void KeepOnlyPresent(IReadOnlyCollection<string> playerIds)
    {
        foreach (var gone in Captors.Where(c => !playerIds.Contains(c.PlayerId) && (Status is null || c != SelectedCaptor)).ToList())
        {
            Captors.Remove(gone);
            if (SelectedCaptor == gone) SelectedCaptor = null;
            OnPropertyChanged(nameof(ShowCaptorChoice));
        }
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

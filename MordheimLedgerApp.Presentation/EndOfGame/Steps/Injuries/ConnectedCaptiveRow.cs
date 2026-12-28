using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;

/// <summary>Captif connecté vu de son capteur (étape Prisonniers ennemis) : proposer une rançon, attendre la réponse, puis
/// décider du sort sur un refus (même choix qu'un prisonnier saisi à la main, sans la rançon).</summary>
public sealed partial class ConnectedCaptiveRow : ObservableObject
{
    private readonly ILocalizer _loc;

    public ConnectedCaptiveRow(ILocalizer loc, Capture capture, string ownerName, bool isUndeadWarband, bool isPossessedWarband)
    {
        _loc = loc;
        Id = capture.Id;
        Title = capture.WarriorName;
        Detail = string.Format(loc["ConnectedCaptiveDetail"], capture.RoleName, ownerName, capture.WarbandName);
        OwnerName = ownerName;
        RefusedFate = new CapturedEnemyEntry(0, isUndeadWarband, isPossessedWarband, loc, allowRansom: false);
        Update(capture);
    }

    public string Id { get; }
    public string Title { get; }
    public string Detail { get; }
    public string OwnerName { get; }

    /// <summary>Sort choisi après une rançon refusée.</summary>
    public CapturedEnemyEntry RefusedFate { get; }

    [ObservableProperty]
    private string ransomInput = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOffer), nameof(IsOffered), nameof(IsAccepted), nameof(IsRefused), nameof(IsManual))]
    private CaptureStatus status;

    [ObservableProperty]
    private int? amount;

    [ObservableProperty]
    private string statusText = string.Empty;

    [ObservableProperty]
    private string? error;

    public bool CanOffer => Status is CaptureStatus.AwaitingOffer;
    public bool IsOffered => Status is CaptureStatus.Offered;
    public bool IsAccepted => Status is CaptureStatus.Accepted;
    public bool IsRefused => Status is CaptureStatus.Refused;
    public bool IsManual => Status is CaptureStatus.Manual;

    /// <summary>Le joueur a passé l'étape en sachant l'échange à la table : il en a saisi l'issue.</summary>
    public bool WasSeenAtTable { get; set; }

    public void Update(Capture capture)
    {
        Status = capture.Status;
        Amount = capture.Amount;
        var loc = _loc;
        StatusText = capture.Status switch
        {
            CaptureStatus.Offered => string.Format(loc["ConnectedCaptiveOffered"], capture.Amount, OwnerName),
            CaptureStatus.Accepted => string.Format(loc["ConnectedCaptiveAccepted"], capture.Amount),
            CaptureStatus.Refused => string.Format(loc["ConnectedCaptiveRefused"], OwnerName),
            CaptureStatus.Manual => loc["ConnectedCaptiveManual"],
            _ => string.Empty,
        };
        if (capture.Status != CaptureStatus.AwaitingOffer) Error = null;
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Exchange;

namespace MordheimLedgerApp.Features.Exchange;

/// <summary>Issue du scan : le paquet lu, l'adresse d'une partie connectée (lobbyMode), ou le joueur préfère choisir un
/// fichier.</summary>
public sealed record QrScanResult(ExchangePackage? Package, bool PickFile, Core.Lobby.LobbyAddress? Lobby = null);

/// <summary>Lecture de QR codes par la caméra (v2, lot 3, Android) : un QR, ou plusieurs lus dans n'importe quel ordre
/// (ExchangeQrCodes.Collector). Se ferme dès que l'envoi est complet ; un QR étranger affiche un message sans bloquer.</summary>
public partial class QrScanViewModel : DialogViewModel<QrScanResult?>
{
    private readonly ExchangeQrCodes.Collector _collector = new();
    private string? _lastCode;
    private bool _closed;

    /// <summary>Fenêtre « QR n/N lu » ouverte : la caméra continue de lire, mais rien ne compte avant qu'elle soit fermée.</summary>
    private bool _progressShown;

    protected override QrScanResult? CancelResult => null;

    public string Title => Loc["QrScanTitle"];

    [ObservableProperty]
    private string status = string.Empty;

    [ObservableProperty]
    private bool isWarning;

    /// <param name="lobbyMode">QR d'une partie connectée (adresse de l'hôte, lot 4a) plutôt qu'un paquet d'échange : pas
    /// de repli sur un fichier.</param>
    public QrScanViewModel(bool lobbyMode = false)
    {
        _lobbyMode = lobbyMode;
        Status = Loc[lobbyMode ? "LobbyScanHint" : "QrScanHint"];
    }

    private readonly bool _lobbyMode;

    /// <summary>Repli du pied de page : un fichier pour un paquet, le code de la partie pour une partie connectée
    /// (PickFile vaut alors « saisir le code »).</summary>
    public string FallbackText => Loc[_lobbyMode ? "LobbyEnterCode" : "QrScanPickFile"];

    /// <summary>Un QR lu par la caméra (déjà sur le thread UI). La caméra relit le même QR plusieurs fois par seconde :
    /// seul un code différent du précédent compte.</summary>
    public void OnScanned(string text)
    {
        if (_closed || _progressShown || text == _lastCode) return;
        _lastCode = text;
        if (_lobbyMode)
        {
            if (Core.Lobby.LobbyAddress.TryParseQr(text, out var address))
            {
                _closed = true;
                Vibrate();
                Close(new QrScanResult(null, PickFile: false, address));
            }
            else
            {
                IsWarning = true;
                Status = Loc["LobbyScanForeign"];
            }
            return;
        }
        try
        {
            var received = _collector.Received;
            if (_collector.Add(text) is { } package)
            {
                _closed = true;
                Vibrate();
                Close(new QrScanResult(package, PickFile: false));
                return;
            }
            IsWarning = false;
            Status = string.Format(Loc["QrScanProgress"], _collector.LastRead, _collector.Total, MissingText());
            // Un QR déjà lu (relu après un autre) ne compte pas : ni vibration ni fenêtre.
            if (_collector.Received > received) _ = ShowProgressAsync();
        }
        catch (ExchangeFormatException)
        {
            IsWarning = true;
            Status = Loc["QrScanForeign"];
        }
    }

    /// <summary>Un QR de plus sur plusieurs : la ligne d'état seule passait inaperçue, le téléphone tenu face à l'autre
    /// écran (recette du 2026-12-09) - vibration et fenêtre qui dit quoi faire ensuite.</summary>
    private async Task ShowProgressAsync()
    {
        _progressShown = true;
        Vibrate();
        try
        {
            await ShowInfoAsync(Title, string.Format(Loc["QrScanProgressPopup"], _collector.LastRead, _collector.Total, MissingText()));
        }
        finally
        {
            _progressShown = false;
        }
    }

    /// <summary>« QR 1/3, QR 3/3 » : les QR que l'autre appareil doit encore afficher.</summary>
    private string MissingText() => string.Join(", ", _collector.Missing.Select(i => $"QR {i}/{_collector.Total}"));

    private static void Vibrate()
    {
        try
        {
            Vibration.Default.Vibrate(TimeSpan.FromMilliseconds(200));
        }
        catch (Exception)
        {
            // Pas de vibreur (ou désactivé) : la fenêtre et la ligne d'état suffisent.
        }
    }

    [RelayCommand]
    private void PickFile() => Close(new QrScanResult(null, PickFile: true));
}

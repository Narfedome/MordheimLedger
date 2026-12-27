using MordheimLedgerApp.Components.FormPage;
using MordheimLedgerApp.Services;
using Plugin.Maui.Onboarding;

namespace MordheimLedgerApp.Features.Lobby;

/// <summary>
/// Salle d'attente d'une partie connectée (voir LobbyViewModel). Au premier passage, visite guidée de la salle
/// (cf. AppTourService.StartLobbyTourAsync) : le QR et le code chez l'hôte, les joueurs, puis le pied.
/// </summary>
public partial class LobbyForm : FormContent<bool>
{
    private readonly LobbyViewModel _viewModel;
    private bool _isClosed;

    public LobbyForm(LobbyViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
        _viewModel = viewModel;
        viewModel.CloseRequested += OnClosed;

        FormLayout.FooterView.Behaviors.Add(new OnboardingTargetBehavior { Key = AppTourService.LobbyFooterKey });
        Loaded += OnLoaded;
    }

    // Résolu ici (exception assumée, comme WarbandEditForm) : la forme est créée avec new, à la frontière de l'UI.
    private static AppTourService? TourService => IPlatformApplication.Current?.Services.GetService<AppTourService>();

    /// <summary>La visite encore affichée part avec la salle : sa page modale empêcherait de la retirer de l'écran.</summary>
    private void OnClosed(bool started)
    {
        _isClosed = true;
        if (TourService is { } tourService)
            _ = UiErrors.RunAsync(tourService.InterruptLobbyTourAsync, "LobbyForm.InterruptTour", showMessage: false);
    }

    private async void OnLoaded(object? sender, EventArgs e)
    {
        Loaded -= OnLoaded;
        if (TourService is not { IsLobbyTourPending: true } tourService) return;

        try
        {
            // Laisse la mise en page se poser (QR, liste des joueurs) : mesurées trop tôt, les cibles étaient décalées.
            await Task.Delay(300);
            await tourService.StartLobbyTourAsync(_viewModel.IsHost, () => !_isClosed && _viewModel.IsGameOpen);
        }
        catch (Exception ex)
        {
            // Une visite qui échoue ne doit jamais bloquer la partie : on la perd, sans plus.
            System.Diagnostics.Debug.WriteLine($"[Tour] {ex}");
        }
    }
}

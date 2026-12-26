using System.ComponentModel;
using MordheimLedgerApp.Components.FormPage;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Page de la Fin de partie : elle montre l'étape courante de l'assistant (<see cref="EndOfGameWizardViewModel"/>).</summary>
[QueryProperty(nameof(WarbandId), "warbandId")]
public partial class EndOfGamePage : ContentPage
{
    private readonly EndOfGameWizardViewModel _wizard;
    private int _warbandId;

    /// <param name="loading">Indicateur de chargement des dialogs de l'assistant (même instance, voir MauiProgram) : le voile de la page
    /// le suit.</param>
    public EndOfGamePage(EndOfGameWizardViewModel wizard, LoadingService loading)
    {
        InitializeComponent();
        _wizard = wizard;
        BindingContext = wizard;
        FormLayout.SetBinding(FormPageLayout.IsBusyProperty, new Binding(nameof(LoadingService.IsLoading), source: loading));
        wizard.PropertyChanged += OnWizardPropertyChanged;
    }

    /// <summary>Bande dont la partie se termine, posée par le Shell. Il la repose au retour d'une page ouverte par-dessus : la même bande
    /// ne se recharge pas.</summary>
    public int WarbandId
    {
        get => _warbandId;
        set
        {
            if (_warbandId == value) return;
            _warbandId = value;
            _ = UiErrors.RunAsync(() => _wizard.InitializeAsync(value), nameof(EndOfGamePage));
        }
    }

    // Chaque étape repart du haut : la vue change, mais le défilement de la page restait à la position de
    // l'étape précédente.
    private async void OnWizardPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EndOfGameWizardViewModel.StepIndex))
            await UiErrors.RunAsync(FormLayout.ScrollToTopAsync, GetType().Name, showMessage: false);
    }

    /// <summary>Geste retour OS/matériel (ex. Android) - route vers la même commande que le ✕ de l'en-tête
    /// plutôt que de laisser le framework naviguer tout seul, pour appliquer la même confirmation
    /// conditionnelle.</summary>
    protected override bool OnBackButtonPressed()
    {
        _wizard.ExitCommand.Execute(null);
        return true;
    }
}

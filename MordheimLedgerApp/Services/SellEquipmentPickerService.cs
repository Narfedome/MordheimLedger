using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Features.Warbands.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

namespace MordheimLedgerApp.Services;

public interface ISellEquipmentPickerService
{
    /// <summary>Ouvre le sélecteur sur les lignes vendables, calculées par l'appelant (TradingStepsViewModel), et rend celles que
    /// le joueur vend.</summary>
    Task<IReadOnlyList<SellableEquipmentCandidate>> PickSaleAsync(IReadOnlyList<SellableEquipmentCandidate> candidates);
}

public class SellEquipmentPickerService : ISellEquipmentPickerService
{
    private readonly IServiceProvider _provider;

    public SellEquipmentPickerService(IServiceProvider provider) => _provider = provider;

    public async Task<IReadOnlyList<SellableEquipmentCandidate>> PickSaleAsync(IReadOnlyList<SellableEquipmentCandidate> candidates)
    {
        var tcs = new TaskCompletionSource<IReadOnlyList<SellableEquipmentCandidate>>();

        var navigationService = _provider.GetRequiredService<ISellEquipmentPickerNavigationService>();
        navigationService.RegisterTaskSource(tcs);

        var viewModel = new SellEquipmentSelectorViewModel(candidates, navigationService.ClosePickerAsync, LocalizationService.Instance);
        // Poussée nue (pas de NavigationPage) - voir PickerSelectorLayout pour le pourquoi (un
        // NavigationPage déjà au sommet de la pile modale absorbait le push modal suivant).
        var page = new SellEquipmentSelectorPage(viewModel);

        // Filet de sécurité : si la modale est fermée sans passer par ClosePickerAsync (geste/bouton
        // retour), le TaskCompletionSource ne serait jamais résolu et l'appelant resterait bloqué.
        var window = Shell.Current.Window;
        void OnModalPopped(object? sender, ModalPoppedEventArgs e)
        {
            if (!ReferenceEquals(e.Modal, page))
                return;
            window.ModalPopped -= OnModalPopped;
            tcs.TrySetResult(Array.Empty<SellableEquipmentCandidate>());
        }
        window.ModalPopped += OnModalPopped;

        await DialogNavigationGate.RunAsync(() => Shell.Current.Navigation.PushModalAsync(page), "SellEquipmentPicker.Push");

        return await tcs.Task;
    }
}

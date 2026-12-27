using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Sélecteur de vente, page plein écran de l'appli : la réserve en premier, puis une section par guerrier porteur.
/// <paramref name="close"/> ferme la page et rend les lignes choisies (aucune si le joueur annule).</summary>
public sealed partial class SellEquipmentSelectorViewModel(IReadOnlyList<SellableEquipmentCandidate> candidates,
    Func<IReadOnlyList<SellableEquipmentCandidate>, Task> close, ILocalizer loc) : ObservableObject
{
    public IReadOnlyList<SellableEquipmentGroup> Groups { get; } =
        candidates.OrderBy(c => c.IsFromStash ? 0 : 1)
            .GroupBy(c => c.CarrierName)
            .Select(g => new SellableEquipmentGroup(g.Key ?? loc["EndOfGameEquipmentTradingStashSource"], g)).ToList();

    public int TotalSellPrice => candidates.Sum(c => c.SellPrice);

    [RelayCommand]
    private void Increment(SellableEquipmentCandidate candidate)
    {
        if (!candidate.CanIncrement) return;
        candidate.SelectedQuantity++;
        OnPropertyChanged(nameof(TotalSellPrice));
    }

    [RelayCommand]
    private void Decrement(SellableEquipmentCandidate candidate)
    {
        if (!candidate.CanDecrement) return;
        candidate.SelectedQuantity--;
        OnPropertyChanged(nameof(TotalSellPrice));
    }

    [RelayCommand]
    private Task Confirm() => close(candidates.Where(c => c.IsSelected).ToList());

    [RelayCommand]
    private Task Cancel() => close([]);
}

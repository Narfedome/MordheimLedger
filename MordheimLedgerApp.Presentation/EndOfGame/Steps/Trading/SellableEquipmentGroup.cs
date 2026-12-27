using System.Collections.ObjectModel;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Section du sélecteur de vente : la réserve, ou un guerrier porteur.</summary>
public sealed class SellableEquipmentGroup(string name, IEnumerable<SellableEquipmentCandidate> candidates)
    : ObservableCollection<SellableEquipmentCandidate>(candidates)
{
    public string Name { get; } = name;
}

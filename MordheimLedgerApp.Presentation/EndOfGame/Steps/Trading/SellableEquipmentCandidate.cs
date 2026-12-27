using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Une ligne que la bande peut vendre à l'étape Achat/Vente : une ligne de la réserve (<see cref="ReserveKey"/>) ou
/// un objet porté par un guerrier (<see cref="CarriedItem"/>). La vente peut être partielle : <see cref="SelectedQuantity"/> va
/// de 0 à <see cref="OwnedQuantity"/>, le reste demeure en place.</summary>
public sealed partial class SellableEquipmentCandidate : ObservableObject
{
    private readonly ILocalizer _loc;

    /// <summary>Clé de la ligne de réserve vendue (null pour un objet porté) : la réserve est reconstruite à chaque
    /// lecture, une ligne ne s'y désigne que par sa clé.</summary>
    public ReserveLineKey? ReserveKey { get; }

    public WarriorEquipment? CarriedItem { get; }
    public string? CarrierName { get; }

    public EquipmentItem Item { get; }
    public SpecialRule? MaterialRule { get; }

    /// <summary>Exemplaires encore à vendre sur cette ligne, ventes déjà confirmées retranchées.</summary>
    public int OwnedQuantity { get; }

    /// <summary>Figurines qui portent cette ligne : l'équipement d'un groupe d'Hommes de main se compte par modèle, chaque
    /// cran vendu retire donc un objet à chacune. 1 pour un Héros et pour la réserve.</summary>
    public int SaleQuantityMultiplier { get; }

    /// <summary>Nom, matériau et bénédiction, sans quantité.</summary>
    public string NameDisplay { get; }

    /// <summary>Nom lu par ChipView.</summary>
    public string Name => NameDisplay;

    /// <summary>Objets qui quittent la bande : la quantité choisie, pour chaque figurine.</summary>
    public int TotalPhysicalQuantitySold => SelectedQuantity * SaleQuantityMultiplier;

    /// <summary>Nom de la vente (puce, Récap, Historique) : « Épée », « Épée × 3 ».</summary>
    public string SoldLabel => TotalPhysicalQuantitySold > 1 ? $"{NameDisplay} × {TotalPhysicalQuantitySold}" : NameDisplay;

    /// <summary>Prix d'un cran, affiché sur la tuile.</summary>
    public string UnitSellPriceDisplay => $"{UnitSellPrice * SaleQuantityMultiplier} {_loc["LibGoldCrownsAbbr"]}";

    public bool IsFromStash => CarriedItem is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanIncrement))]
    [NotifyPropertyChangedFor(nameof(CanDecrement))]
    [NotifyPropertyChangedFor(nameof(SellPrice))]
    [NotifyPropertyChangedFor(nameof(IsSelected))]
    [NotifyPropertyChangedFor(nameof(CountDisplay))]
    [NotifyPropertyChangedFor(nameof(SoldLabel))]
    private int selectedQuantity;

    public bool CanIncrement => SelectedQuantity < OwnedQuantity;
    public bool CanDecrement => SelectedQuantity > 0;
    public bool IsSelected => SelectedQuantity > 0;

    /// <summary>« 2/5 », au centre du sélecteur de la tuile.</summary>
    public string CountDisplay => $"{SelectedQuantity}/{OwnedQuantity}";

    /// <summary>Livre des règles : la moitié du prix de liste, du seul prix de base pour un prix variable (jamais la valeur
    /// trouvée).</summary>
    public int SellPrice => UnitSellPrice * TotalPhysicalQuantitySold;

    private int UnitSellPrice => EquipmentPricing.CalculateSellPrice(Item.Cost, MaterialRule?.CostMultiplier);

    public SellableEquipmentCandidate(ReserveLine reserveLine, ILocalizer loc)
    {
        _loc = loc;
        ReserveKey = reserveLine.Key;
        Item = reserveLine.Item;
        MaterialRule = reserveLine.MaterialRule;
        OwnedQuantity = reserveLine.Quantity;
        SaleQuantityMultiplier = 1;
        NameDisplay = reserveLine.NameDisplay;
    }

    public SellableEquipmentCandidate(WarriorEquipment carriedItem, string carrierName, int ownedQuantity, int saleQuantityMultiplier, ILocalizer loc)
    {
        _loc = loc;
        CarriedItem = carriedItem;
        CarrierName = carrierName;
        Item = carriedItem.Item;
        MaterialRule = carriedItem.MaterialRule;
        OwnedQuantity = ownedQuantity;
        SaleQuantityMultiplier = saleQuantityMultiplier;
        NameDisplay = CarriedEquipment.NameOf(carriedItem, quantity: 1);
    }
}

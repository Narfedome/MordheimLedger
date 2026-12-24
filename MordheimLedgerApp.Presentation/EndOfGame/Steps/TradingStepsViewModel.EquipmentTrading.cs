using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Achat/Vente d'équipement (livre, étape 9 : « trade in weapons and equipment at the same time he buys new ones »),
/// juste avant le recrutement, qui se sert d'abord dans la réserve obtenue. Un achat rejoint la réserve, jamais un guerrier.
/// Une vente porte sur ce que la bande avait déjà : la réserve d'avant achats et l'équipement porté. Renoncer à un achat
/// n'est jamais une vente à moitié prix : il est seulement retiré.</summary>
public sealed partial class TradingStepsViewModel
{
    // --- Achat -------------------------------------------------------------------------------------------------------

    public ObservableCollection<EquipmentPick> PurchasedReserveItems { get; } = new();

    /// <summary>Net des réductions de Marchandage placées sur ces achats.</summary>
    public int PurchasedReserveItemsCost => PurchasedReserveItems.Sum(p => p.Cost) - ReserveHaggleSavings;

    /// <summary>Objets communs seulement, sans choix de matériau : le Gromril et l'Ithilmar se cherchent. La dague gratuite ne
    /// vaut qu'à l'équipement de départ. Chaque tuile d'arme ou d'armure dit qui, dans la bande, peut la porter.</summary>
    [RelayCommand]
    private async Task AddReserveEquipment()
    {
        await EnsureEquipmentListsAsync();
        var items = await Dialogs.PickEquipmentAsync(_catalog.WarbandArchetypeId, availableGold: RemainingTreasury, commonOnly: true,
            allowCreate: false, alreadyHasFreeDagger: true, carriers: RosterCarriers());
        foreach (var item in items) PurchasedReserveItems.Add(new EquipmentPick(item, materialRule: null));
        Session.NotifyDecisionsChanged();
    }

    [RelayCommand]
    private Task ShowReserveEquipmentDetail(EquipmentPick pick) => Dialogs.ShowEquipmentDetailAsync(pick.Item, pick.MaterialRule);

    [RelayCommand]
    private void RemoveReserveEquipment(EquipmentPick pick)
    {
        PurchasedReserveItems.Remove(pick);
        Session.NotifyDecisionsChanged();
    }

    // --- Vente -------------------------------------------------------------------------------------------------------

    public ObservableCollection<SellableEquipmentCandidate> PendingSales { get; } = new();

    public int PendingSalesTotal => PendingSales.Sum(c => c.SellPrice);

    /// <summary>Ventes moins achats.</summary>
    public int EquipmentTradingNetTotal => PendingSalesTotal - PurchasedReserveItemsCost;

    [RelayCommand]
    private async Task AddSaleEquipment()
    {
        var candidates = SellableCandidates().ToList();
        if (candidates.Count == 0)
        {
            await Dialogs.ShowInfoAsync(Loc["EndOfGameEquipmentTradingSellHeading"], Loc["EndOfGameNoSellableEquipment"]);
            return;
        }

        foreach (var candidate in await Dialogs.PickSaleAsync(candidates)) PendingSales.Add(candidate);
        Session.NotifyDecisionsChanged();
    }

    [RelayCommand]
    private void RemoveSaleEquipment(SellableEquipmentCandidate candidate)
    {
        PendingSales.Remove(candidate);
        Session.NotifyDecisionsChanged();
    }

    /// <summary>Ce qui reste à vendre, relu à chaque ouverture du sélecteur : la réserve de cette étape (trouvailles, objets du
    /// scénario et équipement des renvoyés compris, achats exclus), puis l'équipement porté. Un renvoyé a déjà rendu le
    /// sien à la réserve ; celui d'un mort ou d'un dépouillé est perdu. Un groupe vend celui de toutes ses figurines
    /// encore là (<see cref="ModelsLeft"/>). Un Franc-Tireur ou un Dramatis Persona garde le sien.</summary>
    private IEnumerable<SellableEquipmentCandidate> SellableCandidates()
    {
        foreach (var line in Session.Draft(DraftStage.AfterSales).Reserve.Lines
                     .Where(l => l.Origin is not (ReserveLineOrigin.Purchase or ReserveLineOrigin.RarePurchase)))
            yield return new SellableEquipmentCandidate(line, Loc);

        var draft = Session.Draft(DraftStage.AfterExploration);
        foreach (var row in _rows.Where(r => !r.LosesAllEquipment && !EquipmentEligibility.HasOnlyOwnEquipment(r.Warrior)))
        {
            var modelsLeft = ModelsLeft(row, draft);
            if (modelsLeft <= 0) continue;
            foreach (var equipment in row.Warrior.Equipment)
                if (equipment.Quantity - SoldQuantity(equipment) is > 0 and var left)
                    yield return new SellableEquipmentCandidate(equipment, row.Warrior.Name, left, modelsLeft, Loc);
        }
    }

    /// <summary>Figurines qui porteront l'équipement de cette ligne à Terminer. Un groupe a perdu ses morts et son promu, et gagné
    /// ceux que l'Exploration ou les captifs lui amènent : il peut survivre par eux seuls. Le brouillon ne retire pas les
    /// renvoyés de l'effectif.</summary>
    private static int ModelsLeft(WarriorOutcomeRow row, WarbandDraft afterExploration)
    {
        if (row.Warrior.IsHero) return row.IsDead || row.IsFullyDismissed ? 0 : 1;
        var group = afterExploration.Warriors.Single(w => w.WarriorId == row.Warrior.Id);
        return group.Status == WarriorStatus.Dead ? 0 : group.HeadCount - row.EffectiveDismissCount;
    }

    /// <summary>Exemplaires (par modèle) de cette ligne portée déjà vendus.</summary>
    private int SoldQuantity(WarriorEquipment equipment) =>
        PendingSales.Where(s => s.CarriedItem?.Id == equipment.Id).Sum(s => s.SelectedQuantity);

    // --- Qui peut porter quoi ----------------------------------------------------------------------------------------

    private readonly Dictionary<int, IReadOnlySet<int>> _equipmentListItemIds = new();
    private bool _equipmentListsLoaded;

    /// <summary>Charge une fois les listes d'équipement de la bande.</summary>
    private async Task EnsureEquipmentListsAsync()
    {
        if (_equipmentListsLoaded) return;
        var listIds = _catalog.EquipmentListIdsByArchetypeId.Values.Concat(_rows.Select(r => r.Warrior.EquipmentListId)).OfType<int>().Distinct();
        foreach (var listId in listIds) _equipmentListItemIds[listId] = await _catalog.GetListItemIdsAsync(listId);
        _equipmentListsLoaded = true;
    }

    /// <summary>Objets de la liste du guerrier, sinon de celle de son type ; null sans liste.</summary>
    private IReadOnlySet<int>? EquipmentListItemIdsFor(Warrior warrior)
    {
        var listId = warrior.EquipmentListId
            ?? (warrior.WarriorArchetypeId is { } archetypeId ? _catalog.EquipmentListIdsByArchetypeId.GetValueOrDefault(archetypeId) : null);
        return listId is { } id ? _equipmentListItemIds.GetValueOrDefault(id) : null;
    }

    /// <summary>Guerriers encore là, sans ceux qui n'ont que leur propre équipement (Francs-Tireurs, Dramatis Personae).</summary>
    private List<EquipmentCarrier> RosterCarriers()
    {
        var draft = Session.Draft(DraftStage.AfterExploration);
        return _rows.Where(r => ModelsLeft(r, draft) > 0 && !EquipmentEligibility.HasOnlyOwnEquipment(r.Warrior))
            .Select(r => new EquipmentCarrier(r.Warrior, EquipmentListItemIdsFor(r.Warrior))).ToList();
    }

    // --- Brouillon ---------------------------------------------------------------------------------------------------

    private void ContributePurchases(WarbandDraft draft)
    {
        foreach (var pick in PurchasedReserveItems)
            draft.Reserve.Add(pick.Item, pick.MaterialRule, 1, ReserveLineOrigin.Purchase);
    }

    private void ContributeSales(WarbandDraft draft)
    {
        foreach (var sale in PendingSales)
        {
            if (sale.ReserveKey is { } key) draft.Reserve.RemoveByKey(key, sale.SelectedQuantity);
            if (sale.CarriedItem is { } carried)
                draft.UpdateWarrior(carried.WarriorId, w => w.Without(carried.Item.Id, carried.MaterialRule?.Id, sale.SelectedQuantity));
        }
    }

    // --- Enregistrement -----------------------------------------------------------------------------------------------

    /// <summary>Or des achats et des ventes, équipement porté vendu ; ce que la réserve gagne ou perd est écrit avec elle
    /// (ReserveSaveStep).</summary>
    private async Task ApplyEquipmentTradingAsync(List<string> sentences)
    {
        foreach (var pick in PurchasedReserveItems)
            sentences.Add(string.Format(Loc["HistoryEquipmentPurchasedSentence"], pick.Name));

        // Une seule écriture par ligne portée : le service la recrée au reliquat, deux ventes de la même le recréeraient deux fois.
        foreach (var line in PendingSales.Where(s => s.CarriedItem is not null).GroupBy(s => s.CarriedItem!.Id))
            await _rosterChanges.SellCarriedAsync(line.First().CarriedItem!, line.Sum(s => s.SelectedQuantity));
        foreach (var sale in PendingSales)
            sentences.Add(string.Format(Loc["HistoryEquipmentSoldSentence"], sale.SoldLabel, sale.SellPrice));

        await _rosterChanges.AdjustTreasuryAsync(Warband, PendingSalesTotal - PurchasedReserveItems.Sum(p => p.Cost));
    }
}

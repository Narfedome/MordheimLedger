using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Achat/Vente : achats versés dans la réserve, ventes à moitié prix de ce que la bande avait déjà.</summary>
public partial class TradingStepsViewModelTests
{
    private static readonly SpecialRule Blessed = new() { Id = 51, Name = "Arme bénie", Abbreviation = "B" };

    private WarriorOutcomeRow Spearmen => _rows[2];

    private void SetSpearmenCount(int count) => _rows[2] = Row(new Warrior { Id = 3, Name = "Lanciers", HeadCount = count });

    private static WarriorEquipment Carry(WarriorOutcomeRow row, int id, EquipmentItem item, int quantity = 1, SpecialRule? material = null)
    {
        var line = new WarriorEquipment { Id = id, WarriorId = row.Warrior.Id, Item = item, Quantity = quantity, MaterialRule = material };
        row.Warrior.Equipment.Add(line);
        return line;
    }

    private static ReserveLine Reserve(EquipmentItem item, int quantity = 1, int sourceId = 21) =>
        new(item, null, quantity, ReserveLineOrigin.PreExisting, sourceId);

    private void Buy(TradingStepsViewModel vm, params EquipmentItem[] items)
    {
        _dialogs.PickedEquipment = () => items;
        vm.AddReserveEquipmentCommand.Execute(null);
    }

    /// <summary>Ouvre le sélecteur de vente et y règle la quantité de la ligne nommée ; ne vend rien si elle n'y est pas.</summary>
    private void Sell(TradingStepsViewModel vm, string name, int quantity)
    {
        _dialogs.Sell = lines =>
        {
            if (lines.FirstOrDefault(l => l.Name == name) is { } line) line.SelectedQuantity = quantity;
        };
        vm.AddSaleEquipmentCommand.Execute(null);
    }

    /// <summary>Lignes proposées à la dernière ouverture du sélecteur : porteur, nom, quantité ; aucune s'il ne s'ouvre pas.</summary>
    private List<(string? Carrier, string Name, int Owned)> Offered(TradingStepsViewModel vm)
    {
        _dialogs.SaleRequests.Clear();
        _dialogs.Sell = _ => { };
        vm.AddSaleEquipmentCommand.Execute(null);
        return _dialogs.SaleRequests.SelectMany(r => r).Select(c => (c.CarrierName, c.Name, c.OwnedQuantity)).ToList();
    }

    private List<(string Name, int Quantity)> ReserveAt(DraftStage stage) =>
        _session.Draft(stage).Reserve.Lines.Select(l => (l.Name, l.Quantity)).ToList();

    private List<(int ItemId, int? MaterialId, int Quantity)> CarriedAt(DraftStage stage, WarriorOutcomeRow row) =>
        _session.Draft(stage).Warriors.Single(w => w.WarriorId == row.Warrior.Id).Equipment.ToList();

    // --- Achat -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Purchase_PaidAndInTheReserve()
    {
        var vm = Open(100);

        Buy(vm, Sword, Shade);

        Assert.Equal((45, 55), (vm.PurchasedReserveItemsCost, vm.RemainingTreasury));
        Assert.Equal([("Épée", 1), ("Ombre cramoisie", 1)], ReserveAt(DraftStage.BeforeSales));

        vm.RemoveReserveEquipmentCommand.Execute(vm.PurchasedReserveItems[1]);

        Assert.Equal(90, vm.RemainingTreasury);
        Assert.Equal([("Épée", 1)], ReserveAt(DraftStage.BeforeSales));
    }

    /// <summary>Le sélecteur annonce le solde, les seuls objets communs, la dague au prix, et qui peut porter chaque arme.</summary>
    [Fact]
    public void Purchase_PickerRequest()
    {
        _karl.Warrior.WarriorArchetypeId = 40;
        _otto.Warrior.WarriorArchetypeId = 40;
        _otto.Warrior.EquipmentListId = 61;
        _rows.Add(Row(new Warrior { Id = 4, Name = "Johann", IsHero = true, DramatisPersonaId = 30 }));
        _rows.Add(Row(new Warrior { Id = 5, Name = "Mort", IsHero = true }));
        _rows.Add(Row(new Warrior { Id = 6, Name = "Renvoyé", IsHero = true }));
        var loaded = new List<int>();
        _catalog = _catalog with
        {
            EquipmentListIdsByArchetypeId = new Dictionary<int, int?> { [40] = 60, [41] = null },
            GetListItemIdsAsync = id =>
            {
                loaded.Add(id);
                return Task.FromResult<IReadOnlySet<int>>(new HashSet<int> { id });
            },
        };
        var vm = Open(80);
        _rows[4].IsKilledByExploration = true;
        _rows[5].DismissCount = 1;

        Buy(vm, Sword);
        Buy(vm);

        Assert.Equal([80, 70], _dialogs.PurchaseRequests.Select(r => r.AvailableGold));
        var request = _dialogs.PurchaseRequests[0];
        Assert.Equal((1, true, false, true), (request.WarbandArchetypeId, request.CommonOnly, request.AllowCreate, request.AlreadyHasFreeDagger));
        Assert.Equal(["Karl:60", "Otto:61", "Lanciers:"],
            request.Carriers.Select(c => $"{c.Warrior.Name}:{string.Join(",", c.EquipmentListItemIds ?? new HashSet<int>())}"));
        Assert.Null(request.Carriers[2].EquipmentListItemIds);
        Assert.Equal([60, 61], loaded);
    }

    /// <summary>On n'achète rien pour un Franc-Tireur ni pour un Dramatis Persona.</summary>
    [Fact]
    public void Purchase_HiredSwordAndDramatisPersona_NotCarriers()
    {
        _rows.Add(Row(new Warrior { Id = 4, Name = "Ogre", HiredSwordId = 20 }));
        _rows.Add(Row(new Warrior { Id = 5, Name = "Johann", IsHero = true, DramatisPersonaId = 30 }));
        var vm = Open(100);

        Buy(vm);

        Assert.Equal(["Karl", "Otto", "Lanciers"], _dialogs.PurchaseRequests[0].Carriers.Select(c => c.Warrior.Name));
    }

    [Fact]
    public void Purchase_Detail_ShowsTheItem()
    {
        var vm = Open();
        Buy(vm, Sword);

        vm.ShowReserveEquipmentDetailCommand.Execute(vm.PurchasedReserveItems[0]);

        Assert.Equal([Sword], _dialogs.ShownDetails);
    }

    /// <summary>Un solde négatif retient à l'étape ; un solde vide la laisse passer.</summary>
    [Fact]
    public void Purchase_NegativeTreasury_BlocksNextOnEquipmentTrading()
    {
        var vm = Open(10);
        Buy(vm, Sword);
        Assert.True(vm.CanGoNext(StepKind.EquipmentTrading));

        Buy(vm, Sword);

        Assert.True(vm.IsTreasuryBlocked);
        Assert.False(vm.CanGoNext(StepKind.EquipmentTrading));
    }

    /// <summary>Annuler un achat n'est jamais une vente à moitié prix : ni l'Achat ni l'objet rare ne se revendent.</summary>
    [Fact]
    public void Purchase_NeverSellable()
    {
        var vm = Open(100, 0, Reserve(Shade));
        Buy(vm, Sword);
        Find(vm.RareItemSearchEntries[0], Bow);

        Assert.Equal([(null, "Ombre cramoisie", 1)], Offered(vm));
    }

    /// <summary>Chaque achat, vente ou retrait refait le solde affiché par la page.</summary>
    [Fact]
    public void PurchasesAndSales_RefreshTheDraft()
    {
        var vm = Open(100, 0, Reserve(Shade));
        var log = new PropertyChangedLog(_session);
        void RefreshedBy(Action action)
        {
            log.Clear();
            action();
            Assert.True(log.Raised(nameof(_session.Draft)));
        }

        RefreshedBy(() => Buy(vm, Sword));
        RefreshedBy(() => Sell(vm, "Ombre cramoisie", 1));
        RefreshedBy(() => vm.RemoveSaleEquipmentCommand.Execute(vm.PendingSales[0]));
        RefreshedBy(() => vm.RemoveReserveEquipmentCommand.Execute(vm.PurchasedReserveItems[0]));
    }

    // --- Vente -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Sale_FromTheReserve_HalfPriceAndPartial()
    {
        var vm = Open(100, 0, Reserve(Sword, 3));

        Sell(vm, "Épée", 2);

        var sale = Assert.Single(vm.PendingSales);
        Assert.Equal(("Épée × 2", 10, "5 CO", "2/3"), (sale.SoldLabel, sale.SellPrice, sale.UnitSellPriceDisplay, sale.CountDisplay));
        Assert.Equal((10, 10, 110), (vm.PendingSalesTotal, vm.EquipmentTradingNetTotal, vm.RemainingTreasury));
        Assert.Equal([("Épée", 3)], ReserveAt(DraftStage.BeforeSales));
        Assert.Equal([("Épée", 1)], ReserveAt(DraftStage.AfterSales));
        Assert.Equal([(null, "Épée", 1)], Offered(vm));

        vm.RemoveSaleEquipmentCommand.Execute(sale);

        Assert.Equal(100, vm.RemainingTreasury);
        Assert.Equal([("Épée", 3)], ReserveAt(DraftStage.AfterSales));
    }

    [Fact]
    public void Sale_CarriedByAHero_LeavesHisDraft()
    {
        Carry(_karl, 71, Sword, 2, Gromril);
        Carry(_karl, 72, Shade);
        var vm = Open(100);

        Sell(vm, "Épée (G)", 1);

        Assert.Equal(("Épée (G)", 20), (vm.PendingSales[0].SoldLabel, vm.PendingSales[0].SellPrice));
        Assert.Equal([(2, 50, 1), (3, null, 1)], CarriedAt(DraftStage.AfterSales, _karl));
        Assert.Equal([(2, 50, 2), (3, null, 1)], CarriedAt(DraftStage.BeforeSales, _karl));
        Assert.Equal([("Karl", "Épée (G)", 1), ("Karl", "Ombre cramoisie", 1)], Offered(vm));
    }

    /// <summary>Un groupe porte son équipement par modèle : vendre une épée en retire une à chacune des trois figurines.</summary>
    [Fact]
    public void Sale_HenchmanGroup_CountsEveryModel()
    {
        SetSpearmenCount(3);
        Carry(Spearmen, 73, Sword);
        var vm = Open(100);

        Sell(vm, "Épée", 1);

        var sale = Assert.Single(vm.PendingSales);
        Assert.Equal(("Épée × 3", 15, "15 CO", 3), (sale.SoldLabel, sale.SellPrice, sale.UnitSellPriceDisplay, sale.TotalPhysicalQuantitySold));
        Assert.Empty(Offered(vm));
        Assert.Empty(CarriedAt(DraftStage.AfterSales, Spearmen));
    }

    /// <summary>Un mort de la bataille et un renvoyé du groupe n'ont plus rien à vendre : l'épée du premier est perdue, celle du
    /// second est déjà dans la réserve.</summary>
    [Fact]
    public void Sale_HenchmanGroup_OnlyTheModelsStillThere()
    {
        SetSpearmenCount(4);
        Carry(Spearmen, 73, Sword);
        var vm = Open(100);
        Spearmen.OutOfActionCount = 1;
        Spearmen.FigureInjuryRolls[0].ManualRoll = "1";
        Spearmen.DismissCount = 1;

        Sell(vm, "Épée", 1);

        Assert.Equal(("Épée × 2", 10), (vm.PendingSales[0].SoldLabel, vm.PendingSales[0].SellPrice));
    }

    /// <summary>L'Exploration ajoute des figurines aux Lanciers (prisonnier équipé, captif devenu Zombie).</summary>
    private void JoinSpearmen(int count) => _session.Register(new DelegateDraftContributor(DraftStage.AfterExploration,
        draft => draft.UpdateWarrior(Spearmen.Warrior.Id, w => w with { HeadCount = w.HeadCount + count })));

    /// <summary>Quatre figurines, un mort, un prisonnier équipé : quatre épées partent, quatre sont payées.</summary>
    [Fact]
    public void Sale_HenchmanGroup_CountsThePrisonerWhoJoined()
    {
        SetSpearmenCount(4);
        Carry(Spearmen, 73, Sword);
        var vm = Open(100);
        Spearmen.OutOfActionCount = 1;
        Spearmen.FigureInjuryRolls[0].ManualRoll = "1";
        JoinSpearmen(1);

        Sell(vm, "Épée", 1);

        Assert.Equal(("Épée × 4", 20), (vm.PendingSales[0].SoldLabel, vm.PendingSales[0].SellPrice));
    }

    /// <summary>Tous les anciens renvoyés : le groupe survit avec son prisonnier, qui peut porter et vendre.</summary>
    [Fact]
    public void Sale_HenchmanGroup_OnlyThePrisonerLeft()
    {
        SetSpearmenCount(2);
        Carry(Spearmen, 73, Sword);
        var vm = Open(100);
        Spearmen.DismissCount = 2;
        JoinSpearmen(1);

        Buy(vm);
        Sell(vm, "Épée", 1);

        Assert.Equal(["Karl", "Otto", "Lanciers"], _dialogs.PurchaseRequests[0].Carriers.Select(c => c.Warrior.Name));
        Assert.Equal(["Épée"], vm.PendingSales.Select(s => s.SoldLabel));
        Assert.Equal(5, vm.PendingSalesTotal);
    }

    /// <summary>Un mort et un renvoyé dans un groupe de deux : plus personne pour vendre, le reste de la bande si.</summary>
    [Fact]
    public void Sale_HenchmanGroup_NobodyLeft_NotOffered()
    {
        SetSpearmenCount(2);
        Carry(Spearmen, 73, Sword);
        _rows.Add(Row(new Warrior { Id = 4, Name = "Archers", HeadCount = 1 }));
        Carry(_rows[3], 74, Shade);
        var vm = Open(100);
        Spearmen.OutOfActionCount = 1;
        Spearmen.FigureInjuryRolls[0].ManualRoll = "1";
        Spearmen.DismissCount = 1;

        Assert.Equal([("Archers", "Ombre cramoisie", 1)], Offered(vm));
    }

    /// <summary>Perdu avec le guerrier (mort, dépouillé), ou déjà rendu à la réserve (renvoyé).</summary>
    [Fact]
    public void Sale_WarriorWithoutHisEquipment_NothingOffered()
    {
        foreach (var row in _rows) Carry(row, 70 + row.Warrior.Id, Sword);
        var vm = Open(100);
        _karl.IsKilledByExploration = true;
        _otto.IsOutOfAction = true;
        _otto.ManualRoll = "36";
        Spearmen.DismissCount = 1;

        Assert.Empty(Offered(vm));
        Assert.Equal([("Vente", "Aucun objet à vendre.")], _dialogs.InfoMessages);
    }

    /// <summary>Ni l'équipement d'un Franc-Tireur ni celui d'un Dramatis Persona ne se vend ; le reste de la bande, si.</summary>
    [Fact]
    public void Sale_HiredSwordAndDramatisPersona_NotOffered()
    {
        _rows.Add(Row(new Warrior { Id = 4, Name = "Ogre", HiredSwordId = 20 }));
        _rows.Add(Row(new Warrior { Id = 5, Name = "Johann", IsHero = true, DramatisPersonaId = 30 }));
        foreach (var row in _rows) Carry(row, 70 + row.Warrior.Id, Sword, 2);
        var vm = Open(100);

        Assert.Equal([("Karl", "Épée", 2), ("Otto", "Épée", 2), ("Lanciers", "Épée", 2)], Offered(vm));
    }

    [Fact]
    public void Sale_PickerClosed_NothingSold()
    {
        var vm = Open(100, 0, Reserve(Sword));

        Sell(vm, "Épée", 0);

        Assert.Empty(vm.PendingSales);
        Assert.Single(_dialogs.SaleRequests);
        Assert.Empty(_dialogs.InfoMessages);
    }

    /// <summary>Précédent annule les ventes, qui visent une ligne précise ; les achats restent.</summary>
    [Fact]
    public void Sales_ClearedOnBack()
    {
        var vm = Open(100, 0, Reserve(Sword));
        Buy(vm, Shade);
        Sell(vm, "Épée", 1);
        Assert.Equal(70, vm.RemainingTreasury);
        vm.OnLeavingBack(StepKind.RareItemPurchase);
        Assert.Single(vm.PendingSales);
        var log = new PropertyChangedLog(vm);

        vm.OnLeavingBack(StepKind.EquipmentTrading);

        Assert.Empty(vm.PendingSales);
        Assert.Equal(["Ombre cramoisie"], vm.PurchasedReserveItems.Select(p => p.Name));
        Assert.Equal((65, -35), (vm.RemainingTreasury, vm.EquipmentTradingNetTotal));
        foreach (var name in new[] { nameof(vm.PurchasedReserveItemsCost), nameof(vm.PendingSalesTotal), nameof(vm.EquipmentTradingNetTotal) })
            Assert.True(log.Raised(name), name);
    }

    // --- Sélecteur de vente ------------------------------------------------------------------------------------------

    [Fact]
    public async Task SaleSelector_ReserveFirst_CountersBounded_ReturnsTheChosenLines()
    {
        Carry(_karl, 71, Sword, 2);
        Carry(_karl, 72, Shade);
        var vm = Open(100, 0, Reserve(Shade));
        vm.AddSaleEquipmentCommand.Execute(null);
        var candidates = _dialogs.SaleRequests[0];
        IReadOnlyList<SellableEquipmentCandidate>? closedWith = null;
        var selector = new SellEquipmentSelectorViewModel(candidates.Reverse().ToList(), lines =>
        {
            closedWith = lines;
            return Task.CompletedTask;
        }, AppText.Instance);
        var log = new PropertyChangedLog(selector);
        Assert.Equal(["Réserve", "Karl"], selector.Groups.Select(g => g.Name));
        Assert.Equal([1, 2], selector.Groups.Select(g => g.Count));

        var sword = candidates.Single(c => c.Name == "Épée");
        selector.DecrementCommand.Execute(sword);
        Assert.Equal((0, false, true, false), (sword.SelectedQuantity, sword.CanDecrement, sword.CanIncrement, sword.IsSelected));
        Assert.False(log.Raised(nameof(selector.TotalSellPrice)));
        for (var i = 0; i < 3; i++) selector.IncrementCommand.Execute(sword);
        Assert.Equal((2, true, false, "2/2"), (sword.SelectedQuantity, sword.CanDecrement, sword.CanIncrement, sword.CountDisplay));
        Assert.Equal(10, selector.TotalSellPrice);
        Assert.True(log.Raised(nameof(selector.TotalSellPrice)));
        log.Clear();
        selector.DecrementCommand.Execute(sword);
        Assert.Equal(5, selector.TotalSellPrice);
        Assert.True(log.Raised(nameof(selector.TotalSellPrice)));

        await selector.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal([sword], closedWith);
        await selector.CancelCommand.ExecuteAsync(null);
        Assert.Empty(closedWith!);
    }

    // --- Enregistrement ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Trading_Saved_GoldAndSentences()
    {
        var sword = Carry(_karl, 71, Sword, 3);
        var vm = Open(100, 0, Reserve(Shade));
        Buy(vm, Sword);
        Sell(vm, "Épée", 2);
        Sell(vm, "Ombre cramoisie", 1);

        var context = await SaveAsync(vm, SaveStepName.EquipmentTrading);

        Assert.Equal(["Épée acheté et versé dans la réserve.", "Épée × 2 vendu pour 10 CO.", "Ombre cramoisie vendu pour 17 CO."], context.Sentences);
        Assert.Equal([[sword, 2]], _rosterCalls.CallsTo(nameof(_rosterChanges.SellCarriedAsync)));
        Assert.Equal([[_warband, 17]], _rosterCalls.CallsTo(nameof(_rosterChanges.AdjustTreasuryAsync)));
    }

    /// <summary>Deux ventes de la même ligne n'en font qu'une à l'écriture : la ligne est recréée au reliquat, une seconde
    /// écriture la recréerait encore.</summary>
    [Fact]
    public async Task Sale_SameLineTwice_WrittenOnce()
    {
        var sword = Carry(_karl, 71, Sword, 3);
        var vm = Open(100);
        Sell(vm, "Épée", 1);
        Sell(vm, "Épée", 1);

        var context = await SaveAsync(vm, SaveStepName.EquipmentTrading);

        Assert.Equal([[sword, 2]], _rosterCalls.CallsTo(nameof(_rosterChanges.SellCarriedAsync)));
        Assert.Equal(["Épée vendu pour 5 CO.", "Épée vendu pour 5 CO."], context.Sentences);
        Assert.Equal([(2, null, 1)], CarriedAt(DraftStage.Final, _karl));
    }
}

using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

[Collection(AppTextCollection.Name)]
public partial class TradingStepsViewModelTests
{
    private static readonly EquipmentItem Bow = new() { Id = 1, Name = "Arc elfique", Cost = 35, Rarity = 9 };
    private static readonly EquipmentItem Sword = new() { Id = 2, Name = "Épée", Cost = 10 };
    private static readonly EquipmentItem Shade = new() { Id = 3, Name = "Ombre cramoisie", Cost = 35, Rarity = 8 };
    private static readonly EquipmentItem Map = new() { Id = 4, Name = "Carte", Cost = 20, Rarity = 9, CostRandomMax = 6 };
    private static readonly SpecialRule Gromril = new() { Id = 50, Name = "Gromril", CostMultiplier = 4, Abbreviation = "G", Rarity = 11 };

    private readonly Warband _warband = new() { Id = 7, WarbandArchetypeId = 1, Treasury = 100 };
    private readonly WarriorOutcomeRow _karl = Row(new Warrior { Id = 1, Name = "Karl", IsHero = true, Initiative = 4 });
    private readonly WarriorOutcomeRow _otto = Row(new Warrior { Id = 2, Name = "Otto", IsHero = true, Initiative = 3 });
    private readonly List<WarriorOutcomeRow> _rows;
    private readonly FakeTradingRoster _roster = new();
    private readonly FakeTradingRecruits _recruits = new();
    private readonly FakeEndOfGameDialogs _dialogs = new();
    private readonly IPostBattleTradingService _trading;
    private readonly CallRecorder<IPostBattleTradingService> _tradingCalls;
    private readonly ISpellLearningService _spells;
    private readonly CallRecorder<ISpellLearningService> _spellCalls;
    private readonly IRosterChangeService _rosterChanges;
    private readonly CallRecorder<IRosterChangeService> _rosterCalls;
    private TradingCatalog _catalog = TradingCatalog.Empty with { WarbandArchetypeId = 1, Equipment = [Bow, Sword, Shade, Map] };
    private EndOfGameSession _session = null!;

    public TradingStepsViewModelTests()
    {
        _rows = [_karl, _otto, Row(new Warrior { Id = 3, Name = "Lanciers" })];
        (_spells, _spellCalls) = CallRecorder<ISpellLearningService>.Create();
        (_rosterChanges, _rosterCalls) = CallRecorder<IRosterChangeService>.Create();
        (_trading, _tradingCalls) = CallRecorder<IPostBattleTradingService>.Create();
    }

    private static WarriorOutcomeRow Row(Warrior warrior) => new(AppText.Instance, warrior, "Type", warrior.GainsExperience);

    private TradingStepsViewModel Open(int treasury = 100, int wyrdstone = 0, params ReserveLine[] reserve)
    {
        _session = new EndOfGameSession(new WarbandSnapshot(_warband.Id, treasury, wyrdstone, reserve)
        {
            Warriors = _rows.Select(r => WarriorDraft.From(r.Warrior)).ToList(),
        });
        var vm = new TradingStepsViewModel(_session, AppText.Instance, _dialogs, _trading, _spells, _rosterChanges);
        foreach (var row in _rows) row.RegisterIn(_session);
        foreach (var contributor in vm.Contributors) _session.Register(contributor);
        foreach (var contributor in vm.ReserveContributors) _session.Register(contributor);
        foreach (var contributor in vm.EquipmentContributors) _session.Register(contributor);
        // Comme l'assistant : une décision relit ce qui dépend du solde.
        _session.PropertyChanged += (_, _) => vm.RefreshTreasury();
        vm.Load(_warband, _rows, _catalog, _roster, _recruits);
        return vm;
    }

    private static async Task<SaveContext> SaveAsync(TradingStepsViewModel vm, SaveStepName name)
    {
        var context = new SaveContext { Language = "fr", FinalDraft = vm.Session.Draft(DraftStage.Final) };
        await vm.SaveSteps.Single(s => s.Name == name).RunAsync(context);
        return context;
    }

    /// <summary>Recherche réussie de cet objet : 12 aux dés.</summary>
    private static RareItemSearchEntry Find(RareItemSearchEntry entry, EquipmentItem item)
    {
        entry.SelectedItem = item;
        entry.Roll = "12";
        return entry;
    }

    [Fact]
    public void RareItem_FoundAndBought_PaidAndInTheReserve()
    {
        var vm = Open(treasury: 100);

        Find(vm.RareItemSearchEntries[0], Bow);

        Assert.Equal(65, _session.Draft(DraftStage.AfterExploration).Treasury);
        var line = Assert.Single(_session.Draft(DraftStage.Final).Reserve.Lines);
        Assert.Equal(("Arc elfique", 1, ReserveLineOrigin.RarePurchase), (line.Item.Name, line.Quantity, line.Origin));
    }

    private static readonly DramatisPersona Johann = new()
    {
        Id = 30,
        Name = "Johann",
        FeeKind = DramatisPersonaHireFeeKind.Gold,
        HireCost = 70,
        AlternativePaymentItemId = Shade.Id,
        AlternativePaymentItem = Shade,
    };

    private static ReserveLine ShadeInReserve(int quantity = 1) => new(Shade, null, quantity, ReserveLineOrigin.PreExisting, sourceId: 11);

    /// <summary>Personnage trouvé : 1 au dé, sous toute Initiative.</summary>
    private static RareItemSearchEntry Meet(RareItemSearchEntry entry, DramatisPersona persona)
    {
        entry.SetSearchModeCommand.Execute(true);
        entry.SelectedCharacter = persona;
        entry.CharacterRoll = "1";
        return entry;
    }

    /// <summary>Deux Héros recrutent Johann contre la seule Ombre cramoisie de la bande : le second est payé en or, comme à
    /// l'écriture.</summary>
    [Fact]
    public async Task PersonaPayment_SameItemPromisedTwice_SecondPaidInGold()
    {
        var vm = Open(100, 0, ShadeInReserve());
        foreach (var entry in vm.RareItemSearchEntries) Meet(entry, Johann).WantsToPayWithAlternativeItem = true;

        var context = await SaveAsync(vm, SaveStepName.RareItemSearch);

        Assert.Equal(["Karl retrouve Johann, qui rejoint la bande contre Ombre cramoisie.", "Otto retrouve Johann, qui rejoint la bande contre 70 CO."],
            context.Sentences);
        Assert.Equal(30, _session.Draft(DraftStage.Final).Treasury);
    }

    private static readonly DramatisPersona Ulli = new()
    {
        Id = 41,
        Name = "Ulli",
        FeeKind = DramatisPersonaHireFeeKind.Pair,
        HireCost = 30,
        Leadership = 8,
        StartingEquipmentIds = [Sword.Id],
    };

    private static readonly DramatisPersona Marquand = new()
    {
        Id = 40,
        Name = "Marquand",
        FeeKind = DramatisPersonaHireFeeKind.Pair,
        HireCost = 30,
        WeaponSkill = 5,
        PairedWithDramatisPersona = Ulli,
        StartingEquipmentIds = [Sword.Id, Sword.Id, 999],
        Skills = [new Skill { Id = 70, Name = "Parade" }],
    };

    /// <summary>Un duo trouvé rejoint la bande dans le brouillon, chacun avec son profil et son équipement de départ, pour un seul
    /// prix. Un objet absent du catalogue est ignoré.</summary>
    [Fact]
    public async Task PersonaPair_Recruited_BothJoinTheDraftForOnePrice()
    {
        var vm = Open(100);

        Meet(vm.RareItemSearchEntries[0], Marquand);

        var draft = _session.Draft(DraftStage.Final);
        Assert.Equal(70, draft.Treasury);
        var marquand = draft.Warriors.Single(w => w.CreationKey.Name == "Marquand");
        var ulli = draft.Warriors.Single(w => w.CreationKey.Name == "Ulli");
        Assert.Equal([(2, null, 2)], marquand.Equipment);
        Assert.Equal([70], marquand.SkillIds);
        Assert.Equal(5, marquand.Profile.WeaponSkill);
        Assert.Equal([(2, null, 1)], ulli.Equipment);
        Assert.Equal(8, ulli.Profile.Leadership);
        // Créés dans cet ordre, après les guerriers de l'Exploration et les captifs (WarbandDraftComparison).
        Assert.True(ulli.WarriorId < marquand.WarriorId && marquand.WarriorId < CreatedWarriorDraftIds.CaptiveZombies);

        var context = await SaveAsync(vm, SaveStepName.RareItemSearch);

        Assert.Equal(["Karl retrouve Marquand et Ulli, qui rejoignent la bande contre 30 CO."], context.Sentences);
        Assert.Equal([new PersonaRecruitment(Marquand, PersonaPayment.Gold, 30)], Recruitments());
    }

    private IEnumerable<PersonaRecruitment> Recruitments() =>
        (IEnumerable<PersonaRecruitment>)_tradingCalls.CallsTo(nameof(IPostBattleTradingService.ApplyRareItemSearchAsync)).Single()[2]!;

    private static readonly DramatisPersona Bertha = new() { Id = 31, Name = "Bertha", FeeKind = DramatisPersonaHireFeeKind.None };
    private static readonly DramatisPersona Nicodemus = new() { Id = 32, Name = "Nicodemus", FeeKind = DramatisPersonaHireFeeKind.Wyrdstone };

    [Fact]
    public void Searches_OnePerHero_NeverHenchmenNorDramatisPersonae()
    {
        _rows.Add(Row(new Warrior { Id = 4, Name = "Bertha", IsHero = true, DramatisPersonaId = 31 }));

        var vm = Open();

        Assert.Equal(["Karl", "Otto"], vm.RareItemSearchEntries.Select(e => e.HeroName));
        Assert.True(vm.HasEligibleHeroesForRareItems);
        _karl.IsOutOfAction = _otto.IsOutOfAction = true;
        Assert.False(vm.HasEligibleHeroesForRareItems);
        _roster.HasPromotedHeroes = true;
        Assert.True(vm.HasEligibleHeroesForRareItems);
    }

    /// <summary>Rareté 9 : 8 échoue, 9 suffit. Une recherche ratée n'a rien à acheter.</summary>
    [Fact]
    public async Task RareItem_BelowRarity_NothingToBuy()
    {
        var vm = Open(100);
        var entry = vm.RareItemSearchEntries[0];
        entry.SelectedItem = Bow;

        entry.Roll = "8";

        Assert.False(entry.IsSuccess);
        Assert.Equal("Introuvable cette fois (jet total 8)", entry.ResultDisplay);
        Assert.Empty(vm.RareItemsWithResults);
        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
        Assert.Empty((await SaveAsync(vm, SaveStepName.RareItemSearch)).Sentences);

        entry.Roll = "9";

        Assert.Equal("Trouvé ! (jet total 9)", entry.ResultDisplay);
        Assert.Same(entry, Assert.Single(vm.RareItemsWithResults));
    }

    /// <summary>Le Héros est mis hors de combat après coup (retour en arrière) : sa trouvaille ne compte plus, et revient avec
    /// lui.</summary>
    [Fact]
    public void RareItem_HeroOutOfAction_FindIgnoredThenBack()
    {
        var vm = Open(100);
        Find(vm.RareItemSearchEntries[0], Bow);

        _karl.IsOutOfAction = true;

        Assert.Empty(vm.RareItemsWithResults);
        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
        Assert.Empty(_session.Draft(DraftStage.Final).Reserve.Lines);

        _karl.IsOutOfAction = false;

        Assert.Equal(65, _session.Draft(DraftStage.Final).Treasury);
    }

    [Fact]
    public async Task RareItem_Bought_WritesPriceAndSentence()
    {
        var vm = Open(100);
        var entry = Find(vm.RareItemSearchEntries[0], Sword);
        entry.SelectedMaterial = Gromril;
        entry.Roll = "12";

        var context = await SaveAsync(vm, SaveStepName.RareItemSearch);

        Assert.Equal(["Karl déniche un objet rare : Épée (G)."], context.Sentences);
        var call = _tradingCalls.CallsTo(nameof(IPostBattleTradingService.ApplyRareItemSearchAsync)).Single();
        Assert.Same(_warband, call[0]);
        Assert.Equal([40], (IEnumerable<int>)call[1]!);
        Assert.Empty((IEnumerable<PersonaRecruitment>)call[2]!);
        Assert.Same(Gromril, Assert.Single(_session.Draft(DraftStage.Final).Reserve.Lines).MaterialRule);
    }

    [Fact]
    public async Task RareItem_NotBought_CostsNothing()
    {
        var vm = Open(100);
        Find(vm.RareItemSearchEntries[0], Bow).WantsToBuy = false;

        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
        Assert.Empty(_session.Draft(DraftStage.Final).Reserve.Lines);
        Assert.Empty((await SaveAsync(vm, SaveStepName.RareItemSearch)).Sentences);
    }

    [Fact]
    public void RareItemsStep_StartedSearchWithoutRoll_BlocksNext()
    {
        var vm = Open();
        Assert.True(vm.CanGoNext(StepKind.RareItems));

        var item = vm.RareItemSearchEntries[0];
        item.SelectedItem = Bow;
        var character = vm.RareItemSearchEntries[1];
        character.SetSearchModeCommand.Execute(true);
        character.SelectedCharacter = Bertha;

        Assert.False(vm.CanGoNext(StepKind.RareItems));
        Assert.Equal("Jet requis avant de continuer.", item.RollError);
        Assert.Equal("Jet requis avant de continuer.", character.CharacterRollError);

        item.Roll = "2";
        Assert.Null(item.RollError);
        Assert.False(vm.CanGoNext(StepKind.RareItems));
        character.CharacterRoll = "6";
        Assert.Null(character.CharacterRollError);
        Assert.True(vm.CanGoNext(StepKind.RareItems));
    }

    /// <summary>Objet commun sans matériau : rien à chercher, donc aucun jet exigé. Un Héros hors de combat ne bloque pas non
    /// plus.</summary>
    [Fact]
    public void RareItemsStep_NothingToRoll_DoesNotBlock()
    {
        var vm = Open();
        vm.RareItemSearchEntries[0].SelectedItem = Sword;
        vm.RareItemSearchEntries[1].SelectedItem = Bow;
        _otto.IsOutOfAction = true;

        Assert.True(vm.CanGoNext(StepKind.RareItems));
        Assert.False(vm.RareItemSearchEntries[0].HasRarity);
    }

    [Fact]
    public void VariablePrice_NotRolled_BlocksNext()
    {
        var vm = Open(100);
        var entry = Find(vm.RareItemSearchEntries[0], Map);

        Assert.Equal("Effectuer le jet de valeur (1D6)", entry.CostDisplay);
        Assert.False(vm.CanGoNext(StepKind.RareItemPurchase));
        Assert.Equal("Jet requis avant de continuer.", entry.PriceRollError);
        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);

        entry.PriceRoll = "5";

        Assert.Null(entry.PriceRollError);
        Assert.Equal("25 CO", entry.CostDisplay);
        Assert.Equal(75, _session.Draft(DraftStage.Final).Treasury);
        Assert.True(vm.CanGoNext(StepKind.RareItemPurchase));
    }

    [Fact]
    public void VariablePrice_NotBought_DoesNotBlock()
    {
        var vm = Open(100);
        Find(vm.RareItemSearchEntries[0], Map).WantsToBuy = false;

        Assert.True(vm.CanGoNext(StepKind.RareItemPurchase));
    }

    [Fact]
    public void Purchase_NegativeBalance_BlocksNext()
    {
        var vm = Open(treasury: 34);
        var entry = Find(vm.RareItemSearchEntries[0], Bow);

        Assert.True(vm.IsTreasuryBlocked);
        Assert.Equal("Trésorerie restante : -1 CO", vm.RemainingTreasuryDisplay);
        Assert.False(vm.CanGoNext(StepKind.RareItemPurchase));

        entry.WantsToBuy = false;

        Assert.True(vm.CanGoNext(StepKind.RareItemPurchase));
    }

    /// <summary>Un achat qui vide la trésorerie passe.</summary>
    [Fact]
    public void Purchase_BalanceAtZero_DoesNotBlock()
    {
        var vm = Open(treasury: 35);
        Find(vm.RareItemSearchEntries[0], Bow);

        Assert.False(vm.IsTreasuryBlocked);
        Assert.True(vm.CanGoNext(StepKind.RareItemPurchase));
    }

    /// <summary>Strictement sous l'Initiative : 4 échoue pour Karl (Initiative 4), 3 réussit.</summary>
    [Fact]
    public void Character_FoundUnderInitiative()
    {
        var vm = Open();
        var entry = Meet(vm.RareItemSearchEntries[0], Bertha);

        entry.CharacterRoll = "4";
        Assert.False(entry.IsFound);
        Assert.Equal("Introuvable cette fois (jet total 4)", entry.CharacterResultDisplay);

        entry.CharacterRoll = "3";
        Assert.True(entry.IsFound);
        Assert.Equal("Trouvé ! (jet total 3)", entry.CharacterResultDisplay);
        Assert.Equal("Initiative 4", entry.CharacterInitiativeDisplay);
    }

    [Fact]
    public async Task Persona_WithoutFee_JoinsForFree()
    {
        var vm = Open(100, 2);
        var entry = Meet(vm.RareItemSearchEntries[0], Bertha);

        Assert.False(entry.HasEngagementCost);
        Assert.Equal(["Karl retrouve Bertha, qui rejoint la bande."], (await SaveAsync(vm, SaveStepName.RareItemSearch)).Sentences);
        Assert.Equal([new PersonaRecruitment(Bertha, PersonaPayment.None, 0)], Recruitments());
        var draft = _session.Draft(DraftStage.Final);
        Assert.Equal((100, 2), (draft.Treasury, draft.Wyrdstone));
        Assert.Contains(draft.Warriors, w => w.CreationKey.Name == "Bertha");
    }

    [Fact]
    public async Task Persona_PaidInGold_LeavesTreasury()
    {
        var vm = Open(100, 0, ShadeInReserve());
        var entry = Meet(vm.RareItemSearchEntries[0], Johann);

        Assert.Equal("70 CO", entry.EngagementCostDisplay);
        Assert.Equal("Payer avec Ombre cramoisie à la place", entry.AlternativePaymentItemLabel);
        Assert.Equal(30, _session.Draft(DraftStage.AfterExploration).Treasury);
        Assert.Single(_session.Draft(DraftStage.Final).Reserve.Lines);
        Assert.Equal(["Karl retrouve Johann, qui rejoint la bande contre 70 CO."], (await SaveAsync(vm, SaveStepName.RareItemSearch)).Sentences);
        Assert.Equal([new PersonaRecruitment(Johann, PersonaPayment.Gold, 70)], Recruitments());
    }

    /// <summary>Johann accepte l'Ombre cramoisie : la pile entière quitte la réserve, aucun or.</summary>
    [Fact]
    public async Task Persona_PaidWithItem_ItemLeavesTheReserve()
    {
        var vm = Open(100, 0, ShadeInReserve(quantity: 2));
        var entry = Meet(vm.RareItemSearchEntries[0], Johann);

        entry.WantsToPayWithAlternativeItem = true;

        Assert.Equal("Gratuit", entry.EngagementCostDisplay);
        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
        Assert.Single(_session.Draft(DraftStage.AfterExploration).Reserve.Lines);
        Assert.Empty(_session.Draft(DraftStage.BeforeSales).Reserve.Lines);
        Assert.Equal(["Karl retrouve Johann, qui rejoint la bande contre Ombre cramoisie."], (await SaveAsync(vm, SaveStepName.RareItemSearch)).Sentences);
        Assert.Equal([new PersonaRecruitment(Johann, PersonaPayment.None, 0)], Recruitments());
    }

    [Fact]
    public void Persona_ItemNotOwned_NoAlternativePayment()
    {
        var vm = Open(100);
        var entry = Meet(vm.RareItemSearchEntries[0], Johann);

        entry.WantsToPayWithAlternativeItem = true;

        Assert.False(entry.HasAlternativePaymentOption);
        Assert.Equal(string.Empty, entry.AlternativePaymentItemLabel);
        Assert.Equal(30, _session.Draft(DraftStage.Final).Treasury);
    }

    /// <summary>Nicodemus coûte une pierre, qui quitte le brouillon une seule fois, au stade BeforeSales.</summary>
    [Fact]
    public async Task Persona_PaidInWyrdstone_ShardLeavesTheDraftOnce()
    {
        var vm = Open(100, wyrdstone: 1);
        Assert.False(vm.HasWyrdstoneCostEntries);

        var entry = Meet(vm.RareItemSearchEntries[0], Nicodemus);

        Assert.True(vm.HasWyrdstoneCostEntries);
        Assert.Equal("1 pierre magique", entry.EngagementCostDisplay);
        Assert.Equal("Pierres magiques restantes : 0", vm.RareItemPurchaseRemainingWyrdstoneShardsDisplay);
        Assert.True(vm.CanGoNext(StepKind.RareItemPurchase));
        Assert.Equal((1, 0), (_session.Draft(DraftStage.AfterExploration).Wyrdstone, _session.Draft(DraftStage.Final).Wyrdstone));
        Assert.Equal(["Karl retrouve Nicodemus, qui rejoint la bande contre un éclat de pierre magique."],
            (await SaveAsync(vm, SaveStepName.RareItemSearch)).Sentences);
        Assert.Equal([new PersonaRecruitment(Nicodemus, PersonaPayment.Wyrdstone, 1)], Recruitments());
    }

    [Fact]
    public void Persona_PaidInWyrdstone_NoneLeft_BlocksNext()
    {
        var vm = Open(100, wyrdstone: 0);
        var entry = Meet(vm.RareItemSearchEntries[0], Nicodemus);

        Assert.True(vm.IsRareItemPurchaseWyrdstoneBlocked);
        Assert.False(vm.CanGoNext(StepKind.RareItemPurchase));

        entry.WantsToRecruit = false;

        Assert.True(vm.CanGoNext(StepKind.RareItemPurchase));
        Assert.DoesNotContain(_session.Draft(DraftStage.Final).Warriors, w => w.CreationKey.Name == "Nicodemus");
    }

    /// <summary>Changer de mode efface la recherche des deux côtés.</summary>
    [Fact]
    public void SearchMode_Changed_ClearsBothSides()
    {
        var vm = Open(100);
        var entry = Find(vm.RareItemSearchEntries[0], Bow);

        Meet(entry, Johann).WantsToPayWithAlternativeItem = true;
        Assert.Null(entry.SelectedItem);
        entry.SetSearchModeCommand.Execute(false);

        Assert.Null(entry.SelectedCharacter);
        Assert.Equal((string.Empty, string.Empty, false), (entry.Roll, entry.CharacterRoll, entry.WantsToPayWithAlternativeItem));
        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
    }

    [Fact]
    public void SelectedItem_Replaced_ClearsRollsAndPurchase()
    {
        var vm = Open(100);
        var entry = Find(vm.RareItemSearchEntries[0], Map);
        entry.SelectedMaterial = Gromril;
        entry.PriceRoll = "3";
        entry.WantsToBuy = false;

        entry.SelectedItem = Bow;

        Assert.Equal((null, string.Empty, string.Empty, true), (entry.SelectedMaterial, entry.Roll, entry.PriceRoll, entry.WantsToBuy));
        vm.ClearRareItemCommand.Execute(entry);
        Assert.False(entry.HasSelectedItem);
    }

    /// <summary>La plus haute des deux raretés : Gromril (11) sur une arme commune ou rare 9.</summary>
    [Fact]
    public void Rarity_TakesTheHighestOfItemAndMaterial()
    {
        var entry = Open().RareItemSearchEntries[0];

        entry.SelectedItem = Bow;
        Assert.Equal("Rare 9", entry.RarityDisplay);
        entry.SelectedMaterial = Gromril;
        Assert.Equal("Rare 11", entry.RarityDisplay);
        entry.SelectedItem = Sword;
        Assert.Equal(string.Empty, entry.RarityDisplay);
        entry.SelectedMaterial = Gromril;
        Assert.Equal(11, entry.EffectiveRarity);
        Assert.Equal("Épée (G)", entry.SelectedItemDisplayName);
    }

    /// <summary>Débrouillard (+2) pré-coché et décochable, modificateur libre en plus ; la case du joueur survit à un aller-retour.</summary>
    [Fact]
    public void Bonus_DetectedAndFree_AddToTheRoll()
    {
        _karl.Warrior.Skills.Add(new WarriorSkill
        {
            Item = new Skill { Id = 71, Name = "Débrouillard", Effects = [new SkillEffect { Moment = EffectMoment.RareItemSearch, Kind = EffectKind.Modifier, Value = "+2" }] },
        });
        var vm = Open();
        vm.PrepareRareItemsStep();
        var entry = vm.RareItemSearchEntries[0];
        entry.SelectedItem = Bow;

        entry.Roll = "7";

        Assert.True(entry.IsSuccess);
        Assert.Equal("7 + 2 = 9", entry.RollBreakdown);
        entry.DecrementFreeModifierCommand.Execute(null);
        Assert.Equal((8, "-1"), (entry.TotalRoll, entry.FreeModifierDisplay));
        Assert.False(entry.IsSuccess);
        entry.BonusToggles.Single().IsOn = false;
        Assert.Equal("7 − 1 = 6", entry.RollBreakdown);

        vm.PrepareRareItemsStep();

        Assert.False(entry.BonusToggles.Single().IsOn);
        entry.IncrementFreeModifierCommand.Execute(null);
        Assert.Null(entry.RollBreakdown);
        Assert.False(vm.RareItemSearchEntries[1].HasBonusToggles);
    }

    [Fact]
    public void FreeModifier_StaysWithinTwelve()
    {
        var entry = Open().RareItemSearchEntries[0];

        for (var i = 0; i < 13; i++) entry.IncrementFreeModifierCommand.Execute(null);
        Assert.Equal(12, entry.FreeModifier);
        for (var i = 0; i < 25; i++) entry.DecrementFreeModifierCommand.Execute(null);
        Assert.Equal(-12, entry.FreeModifier);
    }

    /// <summary>Le sélecteur propose les objets des listes des types de guerriers de la bande et affiche le solde ; le matériau de la tuile est
    /// gardé.</summary>
    [Fact]
    public async Task SelectRareItem_KeepsTheTileMaterial()
    {
        _karl.Warrior.EquipmentListId = 62;
        _catalog = _catalog with
        {
            EquipmentListIdsByArchetypeId = new Dictionary<int, int?> { [40] = 60, [41] = null, [42] = 61, [43] = 60 },
            GetListItemIdsAsync = id => Task.FromResult<IReadOnlySet<int>>(id switch
            {
                60 => new HashSet<int> { 1, 2 },
                61 => new HashSet<int> { 2, 3 },
                _ => new HashSet<int> { 4 },
            }),
        };
        var vm = Open(treasury: 80);
        var entry = vm.RareItemSearchEntries[0];

        await vm.SelectRareItemCommand.ExecuteAsync(entry);
        Assert.Null(entry.SelectedItem);
        _dialogs.PickedRareEquipment = (Sword, Gromril);
        await vm.SelectRareItemCommand.ExecuteAsync(entry);
        await vm.ShowRareItemDetailCommand.ExecuteAsync(entry);

        Assert.Equal((Sword, Gromril), (entry.SelectedItem, entry.SelectedMaterial));
        var request = _dialogs.RareEquipmentRequests[0];
        Assert.Equal((1, 80), (request.WarbandArchetypeId, request.AvailableGold));
        Assert.Equal([1, 2, 3], request.AllowedItemIds.Order());
        Assert.Equal([Sword], _dialogs.ShownDetails);
    }

    [Fact]
    public async Task SelectCharacter_ExcludesThoseOnCooldown()
    {
        _catalog = _catalog with { CooldownPersonaIds = [40] };
        var vm = Open();
        var entry = vm.RareItemSearchEntries[0];

        await vm.SelectCharacterCommand.ExecuteAsync(entry);
        Assert.Null(entry.SelectedCharacter);
        _dialogs.PickedDramatisPersona = Bertha;
        await vm.SelectCharacterCommand.ExecuteAsync(entry);
        await vm.ShowCharacterDetailCommand.ExecuteAsync(Bertha);
        await vm.ShowCharacterDetailCommand.ExecuteAsync(Marquand);

        Assert.Same(Bertha, entry.SelectedCharacter);
        Assert.Equal((1, 40), (_dialogs.DramatisPersonaRequests[0].WarbandArchetypeId, _dialogs.DramatisPersonaRequests[0].Excluded!.Single()));
        Assert.Equal([(Bertha, false), (Marquand, true)], _dialogs.ShownPersonae);
        vm.ClearCharacterCommand.Execute(entry);
        Assert.False(entry.HasSelectedCharacter);
    }

    [Fact]
    public void SelectedCharacter_Pair_NamesBoth()
    {
        var entry = Meet(Open().RareItemSearchEntries[0], Marquand);

        Assert.Equal("Marquand & Ulli", entry.SelectedCharacterDisplayName);
        entry.SelectedCharacter = Bertha;
        Assert.Null(entry.SelectedCharacterDisplayName);
    }

    /// <summary>Un Héros promu cherche comme les autres ; sa promotion annulée, sa recherche et son achat disparaissent.</summary>
    [Fact]
    public void PromotedHero_Searches_ThenPromotionCancelled()
    {
        var vm = Open(100);
        var promoted = Row(new Warrior { Id = 0, Name = "Hans", IsHero = true, Initiative = 3 });

        vm.AddSearch(promoted);
        Find(vm.RareItemSearchEntries[2], Bow);
        Assert.Equal(65, _session.Draft(DraftStage.Final).Treasury);

        vm.RemoveSearch(promoted);

        Assert.Equal(["Karl", "Otto"], vm.RareItemSearchEntries.Select(e => e.HeroName));
        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
    }

    /// <summary>La carte d'achat du promu disparaît avec sa promotion.</summary>
    [Fact]
    public void RemoveSearch_FoundItem_PurchaseCardGone()
    {
        var vm = Open();
        Find(vm.RareItemSearchEntries[0], Bow);
        var log = new PropertyChangedLog(vm);

        vm.RemoveSearch(_karl);

        Assert.True(log.Raised(nameof(vm.RareItemsWithResults)));
        Assert.Empty(vm.RareItemsWithResults);
    }

    [Fact]
    public void IsPersonaRecruited_OnlyWhileChecked()
    {
        var vm = Open(100);
        var entry = Meet(vm.RareItemSearchEntries[0], Marquand);

        Assert.True(vm.IsPersonaRecruited(40));
        Assert.False(vm.IsPersonaRecruited(41));
        entry.WantsToRecruit = false;
        Assert.False(vm.IsPersonaRecruited(40));
    }

    /// <summary>Une trouvaille, un achat ou un engagement prévient l'assistant et relit les cartes, le solde et les pierres.</summary>
    [Fact]
    public void Purchases_NotifyTheWizardAndTheView()
    {
        var vm = Open(100, wyrdstone: 1);
        var session = new PropertyChangedLog(_session);
        var log = new PropertyChangedLog(vm);

        Find(vm.RareItemSearchEntries[0], Bow);

        Assert.True(session.Raised(nameof(EndOfGameSession.Draft)));
        Assert.True(log.Raised(nameof(vm.RareItemsWithResults)));
        Assert.True(log.Raised(nameof(vm.RareItemPurchaseTotalCost)));

        session.Clear();
        log.Clear();
        vm.RareItemSearchEntries[0].WantsToBuy = false;
        Assert.True(session.Raised(nameof(EndOfGameSession.Draft)));
        Assert.True(log.Raised(nameof(vm.RareItemPurchaseTotalCost)));

        Meet(vm.RareItemSearchEntries[1], Nicodemus);
        foreach (var name in new[] { nameof(vm.HasWyrdstoneCostEntries), nameof(vm.RareItemPurchaseTotalWyrdstoneCost),
                     nameof(vm.RareItemPurchaseRemainingWyrdstoneShards), nameof(vm.RareItemPurchaseRemainingWyrdstoneShardsDisplay),
                     nameof(vm.IsRareItemPurchaseWyrdstoneBlocked) })
            Assert.True(log.Raised(name), name);

        log.Clear();
        vm.RefreshTreasury();
        foreach (var name in new[] { nameof(vm.RemainingTreasury), nameof(vm.RemainingTreasuryDisplay),
                     nameof(vm.IsTreasuryBlocked) })
            Assert.True(log.Raised(name), name);
    }

    [Fact]
    public void AutoRolls_StayWithinTheirDice()
    {
        var vm = Open();
        var entry = vm.RareItemSearchEntries[0];
        entry.SelectedItem = Map;

        for (var i = 0; i < 50; i++)
        {
            vm.AutoRollRareItemCommand.Execute(entry);
            vm.AutoRollRarePriceCommand.Execute(entry);
            entry.AutoRollCharacterCommand.Execute(null);

            Assert.InRange(int.Parse(entry.Roll), 2, 12);
            Assert.InRange(int.Parse(entry.PriceRoll), 1, 6);
            Assert.InRange(int.Parse(entry.CharacterRoll), 1, 6);
        }
    }

    /// <summary>« 100 + D6x10 », « 20 + 4D6 »… : le dé du supplément est celui du livre, et l'invitation le dit.</summary>
    [Theory]
    [InlineData(6, "1D6", 1, 6, 1)]
    [InlineData(18, "3D6", 3, 18, 1)]
    [InlineData(24, "4D6", 4, 24, 1)]
    [InlineData(60, "1D6x10", 10, 60, 10)]
    [InlineData(150, "1D6x25", 25, 150, 25)]
    public void AutoRollRarePrice_RollsTheItemsOwnDice(int costRandomMax, string dice, int min, int max, int step)
    {
        var vm = Open();
        var entry = Find(vm.RareItemSearchEntries[0], new EquipmentItem { Id = 77, Name = "Rare", Cost = 10, Rarity = 5, CostRandomMax = costRandomMax });
        Assert.Equal($"Effectuer le jet de valeur ({dice})", entry.CostDisplay);

        var rolls = Enumerable.Range(0, 400).Select(_ =>
        {
            vm.AutoRollRarePriceCommand.Execute(entry);
            return int.Parse(entry.PriceRoll);
        }).ToList();

        Assert.All(rolls, r => Assert.True(r >= min && r <= max && r % step == 0, $"{r}"));
        Assert.True(rolls.Distinct().Count() >= 6);
        Assert.Contains(rolls, r => r > max / 2);
    }

    /// <summary>Le modificateur libre, sans quitter l'étape, fait relire à la carte tout ce qui dépend du jet.</summary>
    [Fact]
    public void Bonus_Changed_RefreshesTheCard()
    {
        var vm = Open();
        vm.PrepareRareItemsStep();
        var entry = vm.RareItemSearchEntries[0];
        entry.SelectedItem = Bow;
        entry.Roll = "9";
        Assert.Equal((null, false), (entry.RollBreakdown, entry.HasRollBreakdown));
        var log = new PropertyChangedLog(entry);

        entry.DecrementFreeModifierCommand.Execute(null);

        Assert.Equal(("9 − 1 = 8", true, false), (entry.RollBreakdown, entry.HasRollBreakdown, entry.IsFound));
        string[] shown = [nameof(entry.Bonus), nameof(entry.TotalRoll), nameof(entry.HasResult),
            nameof(entry.IsSuccess), nameof(entry.IsFound), nameof(entry.IsPurchased), nameof(entry.ResultDisplay), nameof(entry.RollBreakdown),
            nameof(entry.HasRollBreakdown)];
        Assert.All(shown, name => Assert.True(log.Raised(name), name));
    }

    /// <summary>Décocher un bonus détecté compte tout de suite ; la case décochée le reste quand l'étape est rouverte, sauf si
    /// la condition du bonus a changé.</summary>
    [Fact]
    public void BonusToggle_Unchecked_KeptUntilItsConditionChanges()
    {
        var effect = new SkillEffect { Moment = EffectMoment.RareItemSearch, Kind = EffectKind.Modifier, Value = "2" };
        ActiveEffect Resourceful(bool conditionMet) => new(_karl.Warrior, EffectSourceKind.Skill, "Débrouillard", null, 71, 0, effect, conditionMet);
        var entry = Open().RareItemSearchEntries[0];
        var log = new PropertyChangedLog(entry);
        entry.SetBonusEffects([Resourceful(true)]);
        Assert.True(log.Raised(nameof(entry.HasBonusToggles)));
        Assert.True(log.Raised(nameof(entry.Bonus)));
        Assert.Equal(2, entry.Bonus);

        log.Clear();
        entry.BonusToggles[0].IsOn = false;
        Assert.True(log.Raised(nameof(entry.Bonus)));
        Assert.Equal(0, entry.Bonus);

        entry.SetBonusEffects([Resourceful(true)]);
        Assert.False(entry.BonusToggles[0].IsOn);
        entry.BonusToggles[0].IsOn = true;
        entry.SetBonusEffects([Resourceful(false)]);
        Assert.False(entry.BonusToggles[0].IsOn);
    }

    /// <summary>Carte neuve : rien de saisi, rien d'affiché.</summary>
    [Fact]
    public void Search_Untouched_ShowsNothing()
    {
        var entry = Open().RareItemSearchEntries[0];

        Assert.Equal(("", "", ""), (entry.Roll, entry.PriceRoll, entry.CharacterRoll));
        Assert.Equal(("", "", ""), (entry.ResultDisplay, entry.CharacterResultDisplay, entry.CostDisplay));
        Assert.Equal(("", false), (entry.HireCostDisplay, entry.HasEngagementCost));
        entry.SelectedItem = Bow;
        Assert.Equal(("", false), (entry.ResultDisplay, entry.HasResult));
        entry.SetSearchModeCommand.Execute(true);
        entry.SelectedCharacter = Johann;
        Assert.Equal(("", false, false), (entry.CharacterResultDisplay, entry.HasCharacterResult, entry.IsCharacterFound));
        Assert.True(entry.HasEngagementCost);
    }

    /// <summary>Une seule Ombre cramoisie pour deux Johann : la seconde carte montre l'or qu'elle coûte et ne propose plus
    /// l'objet ; dès que la première y renonce, il lui revient.</summary>
    [Fact]
    public async Task PersonaPayment_SameItemPromisedTwice_CardsMatchTheBalance()
    {
        var vm = Open(100, 0, ShadeInReserve());
        foreach (var entry in vm.RareItemSearchEntries) Meet(entry, Johann).WantsToPayWithAlternativeItem = true;
        var (first, second) = (vm.RareItemSearchEntries[0], vm.RareItemSearchEntries[1]);

        Assert.Equal(("Gratuit", "Gratuit", true), (first.HireCostDisplay, first.EngagementCostDisplay, first.HasAlternativePaymentOption));
        Assert.Equal(("70 CO", "70 CO"), (second.HireCostDisplay, second.EngagementCostDisplay));
        Assert.Equal((false, false, ""), (second.HasAlternativePaymentOption, second.IsPayingWithAlternativeItem, second.AlternativePaymentItemLabel));
        Assert.Equal(30, _session.Draft(DraftStage.Final).Treasury);

        var log = new PropertyChangedLog(second);
        first.WantsToPayWithAlternativeItem = false;

        string[] shown = [nameof(second.HasAlternativePaymentOption), nameof(second.AlternativePaymentItemLabel), nameof(second.IsPayingWithAlternativeItem),
            nameof(second.HireCostDisplay), nameof(second.EngagementCostDisplay)];
        Assert.All(shown, name => Assert.True(log.Raised(name), name));
        Assert.Equal(("70 CO", false), (first.EngagementCostDisplay, first.HasAlternativePaymentOption));
        Assert.Equal(("Gratuit", true), (second.EngagementCostDisplay, second.HasAlternativePaymentOption));
        Assert.Equal(30, _session.Draft(DraftStage.Final).Treasury);
        Assert.Equal(["Karl retrouve Johann, qui rejoint la bande contre 70 CO.", "Otto retrouve Johann, qui rejoint la bande contre Ombre cramoisie."],
            (await SaveAsync(vm, SaveStepName.RareItemSearch)).Sentences);
    }

    /// <summary>La première carte renonce au personnage, ou sa recherche disparaît (promotion annulée) : l'objet revient à
    /// l'autre.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PersonaPayment_FirstCardGone_ItemGoesToTheOther(bool searchRemoved)
    {
        var vm = Open(100, 0, ShadeInReserve());
        foreach (var entry in vm.RareItemSearchEntries) Meet(entry, Johann).WantsToPayWithAlternativeItem = true;
        var second = vm.RareItemSearchEntries[1];
        var log = new PropertyChangedLog(second);

        if (searchRemoved) vm.RemoveSearch(_karl);
        else vm.RareItemSearchEntries[0].WantsToRecruit = false;

        Assert.True(log.Raised(nameof(second.EngagementCostDisplay)));
        Assert.Equal("Gratuit", second.EngagementCostDisplay);
        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
    }
}

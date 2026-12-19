using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Groupe Exploration : dés, résultat déclenché par les doubles, branches au choix, choix réservés aux Héros et
/// ce que l'Exploration publie dans le brouillon.</summary>
[Collection(AppTextCollection.Name)]
public class ExplorationStepsViewModelTests
{
    private readonly Warband _warband = new() { Id = 7, Name = "Les Loups", WarbandArchetypeId = 3, Treasury = 100, WyrdstoneShards = 1 };
    private readonly FakeEndOfGameDialogs _dialogs = new();
    private readonly FakeExplorationRoster _roster = new();
    private EndOfGameSession _session = null!;

    private static ILocalizer Loc => AppText.Instance;

    private static Warrior Hero(int id, string name, bool isLeader = false, int experience = 8) => new()
    {
        Id = id,
        Name = name,
        IsHero = true,
        IsLeader = isLeader,
        Experience = experience,
        Toughness = 3,
        Leadership = 7,
    };

    private static Warrior Henchmen(int id = 30) => new() { Id = id, Name = "Gardes", HeadCount = 3, Experience = 2 };

    private static WarriorOutcomeRow Row(Warrior warrior) => new(Loc, warrior, warrior.IsHero ? "Capitaine" : "Gardes", gainsExperience: true);

    private readonly Dictionary<string, EquipmentItem> _items = new();
    private readonly Dictionary<string, SpecialRule> _rules = new();

    private ExplorationStepsViewModel Open(IReadOnlyList<WarriorOutcomeRow> rows, IReadOnlyList<ExplorationResult>? results = null,
        string warbandOfficialId = "warband.reiklanders")
    {
        _session = new EndOfGameSession(new WarbandSnapshot(_warband.Id, _warband.Treasury, _warband.WyrdstoneShards, new List<ReserveLine>())
        {
            Warriors = rows.Select(r => WarriorDraft.From(r.Warrior)).ToList(),
        });
        var vm = new ExplorationStepsViewModel(_session, Loc, _dialogs);
        vm.Load(_warband, rows, new ExplorationCatalog(results ?? [], _items, _rules, new Dictionary<string, WarriorArchetype>(),
            new Dictionary<string, string> { ["warband.undead"] = "Morts-Vivants" }, warbandOfficialId, [],
            (_, _) => Task.FromResult<WarriorArchetype?>(null)), _roster);
        foreach (var contributor in vm.Contributors) _session.Register(contributor);
        return vm;
    }

    // --- Jet ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void DiceCount_HeroesAndPromoted()
    {
        var standing = Row(Hero(21, "Hans"));
        var outOfAction = Row(Hero(22, "Otto"));
        outOfAction.IsOutOfAction = true;
        var vm = Open([standing, outOfAction, Row(Henchmen())]);
        _roster.IsVictory = true;
        _roster.PromotionCount = 1;

        vm.PrepareRollStep();

        // Hans debout, un Héros promu, la victoire ; ni Otto (hors de combat) ni les Hommes de main.
        Assert.Equal(3, vm.EffectiveExplorationDiceCount);
        Assert.Equal(3, vm.ExplorationDice.Count);
    }

    private static void Roll(ExplorationStepsViewModel vm, params int[] dice)
    {
        for (var i = 0; i < dice.Length; i++) vm.ExplorationDice[i].ManualRoll = dice[i].ToString();
    }

    /// <summary>Résultat d'un double (Masures en Ruine) : une seule branche, sans sous-jet.</summary>
    private static ExplorationResult Double(int value, params ExplorationOutcome[] outcomes) => new()
    {
        DiceCount = 2,
        Value = value,
        Name = $"Double {value}",
        Outcomes = outcomes.ToList(),
    };

    [Fact]
    public void Doubles_ResolvedResult()
    {
        var gold = new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" };
        var masures = Double(3, gold);
        var vm = Open([Row(Hero(21, "Hans")), Row(Hero(22, "Otto"))], [Double(1), masures]);
        vm.PrepareRollStep();

        Roll(vm, 3, 4);
        Assert.Null(vm.TriggeredExplorationResult);

        Roll(vm, 3, 3);
        Assert.Same(masures, vm.TriggeredExplorationResult);
        Assert.Same(gold, vm.ResolvedExplorationOutcome);
        Assert.True(vm.IsExplorationGold);
        // Le barème des pierres s'applique au total des dés, doublon ou non.
        Assert.Equal(WyrdstoneShardsTable.GetShards(6), vm.BaselineWyrdstoneShardsFound);
    }

    // --- Branches et choix --------------------------------------------------------------------------------------------

    [Fact]
    public void Branch_OtherThanWarband_ShowsWarning_NotBlocking()
    {
        var undead = new ExplorationOutcome
        {
            Kind = ExplorationOutcomeKind.None,
            Note = "Un Zombie",
            BranchText = "Morts-Vivants",
            RestrictedToWarbandArchetypeOfficialIds = ["warband.undead"],
        };
        var others = new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, Note = "Rien", BranchText = "Autres bandes" };
        var straggler = Double(5, undead, others);
        straggler.RollsIndependently = true;
        var vm = Open([Row(Hero(21, "Hans")), Row(Hero(22, "Otto"))], [straggler]);
        vm.PrepareRollStep();
        Roll(vm, 5, 5);

        // La branche du livre pour cette bande est pré-cochée, sans message.
        Assert.Same(others, vm.SelectedWarbandBranch!.Outcome);
        Assert.False(vm.HasWarbandBranchWarning);

        vm.SelectWarbandBranchCommand.Execute(vm.WarbandBranchOptions.Single(b => b.Outcome == undead));

        Assert.Same(undead, vm.ResolvedExplorationOutcome);
        Assert.Contains("Morts-Vivants", vm.WarbandBranchWarning);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    [Fact]
    public void HeroOnlyChoices_RestrictedToHeroes()
    {
        var hans = Row(Hero(21, "Hans"));
        var deadWarrior = Hero(22, "Otto");
        deadWarrior.Status = WarriorStatus.Dead;
        var dead = Row(deadWarrior);
        var promoted = Row(Hero(40, "Promu"));
        _roster.PromotedHeroRows.Add(promoted);
        var pit = Double(6, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, SubRollMin = 1, SubRollMax = 6 });
        pit.RequiresSentHero = true;
        var vm = Open([hans, dead, Row(Henchmen())], [pit]);

        // « Passer son chemin », puis les Héros vivants, promus compris ; jamais un groupe d'Hommes de main.
        Assert.Equal([null, hans, promoted], vm.SentHeroOptions.Select(o => o.Hero));
        Assert.Equal([hans, promoted], vm.DistributedExperienceEligibleHeroes);
        Assert.Equal([null, hans, promoted], vm.StatTestHeroOptions.Select(o => o.Hero));
    }

    // --- Brouillon ----------------------------------------------------------------------------------------------------

    [Fact]
    public void ExplorationXp_ReachesDraftAfterExploration()
    {
        var hans = Row(Hero(21, "Hans", experience: 8));
        var otto = Row(Hero(22, "Otto", experience: 5));
        var promoted = Row(Hero(40, "Promu"));
        _roster.PromotedHeroRows.Add(promoted);
        var prisoners = Double(4, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsDistributedHeroExperienceFormula = "D3" });
        var vm = Open([hans, otto], [prisoners]);
        vm.PrepareRollStep();
        Roll(vm, 4, 4);

        vm.DistributedExperienceTotal = "3";
        vm.IncrementDistributedExperienceCommand.Execute(hans);
        vm.IncrementDistributedExperienceCommand.Execute(hans);
        vm.IncrementDistributedExperienceCommand.Execute(promoted);

        Assert.Equal(8, _session.Draft(DraftStage.AfterExperience).Warriors.Single(w => w.WarriorId == 21).Experience);
        var draft = _session.Draft(DraftStage.AfterExploration);
        Assert.Equal(10, draft.Warriors.Single(w => w.WarriorId == 21).Experience);
        Assert.Equal(5, draft.Warriors.Single(w => w.WarriorId == 22).Experience);
        // Le promu n'est pas un guerrier engagé : son XP arrive avec sa promotion (groupe Progression).
        Assert.DoesNotContain(draft.Warriors, w => w.WarriorId == 40);
    }

    [Fact]
    public void LeaderXp_ReachesDraftAfterExploration()
    {
        var leader = Hero(21, "Hans", isLeader: true, experience: 20);
        _roster.SurvivingLeader = leader;
        var straggler = Double(2, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsLeaderExperience = 1 });
        var vm = Open([Row(leader), Row(Hero(22, "Otto"))], [straggler]);
        vm.PrepareRollStep();
        Roll(vm, 2, 2);

        Assert.Equal(21, _session.Draft(DraftStage.AfterExploration).Warriors.Single(w => w.WarriorId == 21).Experience);
    }

    [Fact]
    public void FoundGoldAndShards_ReachDraftAfterExploration()
    {
        var gold = new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" };
        var vm = Open([Row(Hero(21, "Hans")), Row(Hero(22, "Otto"))], [Double(3, gold)]);
        var before = _session.Draft(DraftStage.AfterExploration);
        vm.PrepareRollStep();
        Roll(vm, 3, 3);

        vm.ExplorationGoldAmount = "5";

        var draft = _session.Draft(DraftStage.AfterExploration);
        Assert.Equal(before.Treasury + 5, draft.Treasury);
        Assert.Equal(before.Wyrdstone + WyrdstoneShardsTable.GetShards(6), draft.Wyrdstone);
    }

    private EquipmentItem Item(string officialId, string name, EquipmentCategory category = EquipmentCategory.MeleeWeapon, int cost = 10)
    {
        var item = new EquipmentItem { Id = _items.Count + 1, OfficialId = officialId, Name = name, Category = category, Cost = cost };
        _items[officialId] = item;
        return item;
    }

    private ExplorationStepsViewModel Rolled(IReadOnlyList<WarriorOutcomeRow> rows, ExplorationResult result, int value)
    {
        var vm = Open(rows, [result]);
        vm.PrepareRollStep();
        Roll(vm, Enumerable.Repeat(value, vm.ExplorationDice.Count).ToArray());
        return vm;
    }

    private static WarriorOutcomeRow[] TwoHeroes() => [Row(Hero(21, "Hans")), Row(Hero(22, "Otto"))];

    // --- Jet : nombre de dés et dés vides -----------------------------------------------------------------------------

    [Fact]
    public void DiceCount_Adjustable_WarnsWithoutBlocking()
    {
        var vm = Open(TwoHeroes());
        vm.PrepareRollStep();

        vm.IncrementExplorationDiceCommand.Execute(null);
        Assert.Equal(3, vm.EffectiveExplorationDiceCount);
        Assert.Equal(3, vm.ExplorationDice.Count);
        Assert.True(vm.HasExplorationDiceCountWarning);

        vm.DecrementExplorationDiceCommand.Execute(null);
        Assert.Null(vm.ChosenExplorationDiceCount);
        Assert.False(vm.HasExplorationDiceCountWarning);
        Assert.Equal(2, vm.ExplorationDice.Count);

        vm.DecrementExplorationDiceCommand.Execute(null);
        vm.DecrementExplorationDiceCommand.Execute(null);
        Assert.Equal(1, vm.EffectiveExplorationDiceCount);
    }

    [Fact]
    public void RollStep_EmptyDie_Blocks()
    {
        var vm = Open(TwoHeroes());
        vm.PrepareRollStep();
        Roll(vm, 2);

        Assert.False(vm.CanGoNext(StepKind.ExplorationRoll));
        Assert.Null(vm.ExplorationDice[0].RollError);
        Assert.NotNull(vm.ExplorationDice[1].RollError);

        Roll(vm, 2, 5);
        Assert.True(vm.CanGoNext(StepKind.ExplorationRoll));
    }

    [Fact]
    public void ExtraDieEffect_AddsDie_UncheckRemovesIt()
    {
        var hero = Hero(21, "Hans");
        hero.Skills.Add(new WarriorSkill
        {
            Item = new Skill { Id = 1, Name = "Chercheur", Effects = [new SkillEffect { Moment = EffectMoment.ExplorationRoll, Kind = EffectKind.ExtraDie, Value = "1" }] },
        });
        var vm = Open([Row(hero), Row(Hero(22, "Otto"))]);
        vm.PrepareRollStep();

        var toggle = Assert.Single(vm.ExplorationDiceToggles);
        Assert.Equal(3, vm.ExplorationDice.Count);

        toggle.IsOn = false;
        Assert.Equal(2, vm.ExplorationDice.Count);
    }

    // --- Résultat : sous-jet, tests, double ----------------------------------------------------------------------------

    [Fact]
    public void SubRoll_ResolvesBranch_AmountRequired()
    {
        var gold = new ExplorationOutcome { SubRollMin = 1, SubRollMax = 3, Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" };
        var shards = new ExplorationOutcome { SubRollMin = 4, SubRollMax = 6, Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "D3" };
        var vm = Rolled(TwoHeroes(), Double(2, gold, shards), 2);

        Assert.True(vm.ShowExplorationSubRoll);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.NotNull(vm.ExplorationSubRollError);

        vm.ExplorationSubRoll = "5";
        Assert.Same(shards, vm.ResolvedExplorationOutcome);
        Assert.True(vm.ShowExplorationWyrdstoneRoll);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.NotNull(vm.ExplorationAmountError);

        var before = vm.FoundWyrdstoneShards;
        vm.ExplorationWyrdstoneAmount = "2";
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(before + 2, vm.FoundWyrdstoneShards);
    }

    [Fact]
    public void StatTest_FailedWell_MakesTesterSick()
    {
        var well = Double(3,
            new ExplorationOutcome { StatTestPass = true, Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "1" },
            new ExplorationOutcome { StatTestPass = false, Kind = ExplorationOutcomeKind.None, CausesSickness = true });
        well.StatTestField = ExplorationStatField.Toughness;
        var heroes = TwoHeroes();
        var vm = Rolled(heroes, well, 3);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));

        vm.SelectedStatTestHeroOption = vm.StatTestHeroOptions.Single(o => o.Hero == heroes[1]);
        vm.StatTestRoll = "6";
        Assert.Same(heroes[1], vm.StatTestSickHero);

        vm.StatTestRoll = "2";
        Assert.Null(vm.StatTestSickHero);
        Assert.Equal("1", vm.ExplorationWyrdstoneAmount);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    [Fact]
    public void LeaderTest_LeaderPreselected_AutoPassForBookWarbands()
    {
        var leader = Row(Hero(21, "Hans", isLeader: true));
        var other = Row(Hero(22, "Otto"));
        var pass = new ExplorationOutcome { StatTestPass = true, Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" };
        var tavern = Double(4, pass);
        tavern.StatTestField = ExplorationStatField.Leadership;
        tavern.StatTestTargetsLeader = true;
        tavern.AutoPassStatTestWarbandArchetypeOfficialIds = ["warband.reiklanders"];
        var vm = Rolled([leader, other], tavern, 4);

        Assert.Same(leader, vm.StatTestHero);
        Assert.True(vm.StatTestAutoPasses);
        Assert.Same(pass, vm.ResolvedExplorationOutcome);
        Assert.False(vm.HasStatTestAutoPassWarning);

        vm.SelectedStatTestHeroOption = vm.StatTestHeroOptions.Single(o => o.Hero == other);
        Assert.True(vm.HasStatTestTesterWarning);
    }

    [Fact]
    public void AutoPass_OutsideBook_ShowsWarning()
    {
        var tavern = Double(4, new ExplorationOutcome { StatTestPass = true, Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" });
        tavern.StatTestField = ExplorationStatField.Leadership;
        tavern.AutoPassStatTestWarbandArchetypeOfficialIds = ["warband.undead"];
        var vm = Rolled(TwoHeroes(), tavern, 4);
        Assert.False(vm.StatTestAutoPasses);

        vm.StatTestUseAutoPass = true;

        Assert.Contains("Morts-Vivants", vm.StatTestAutoPassWarning);
        Assert.NotNull(vm.ResolvedExplorationOutcome);
    }

    [Fact]
    public void DoubleRoll_GoldFromBothDice()
    {
        var merchant = Double(5,
            new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "2D6x5" },
            new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, RequiresDoubleRoll = true, Note = "Symbole" });
        merchant.RequiresDoubleRoll = true;
        var vm = Rolled(TwoHeroes(), merchant, 5);
        Assert.False(vm.ShowExplorationGoldRoll);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));

        vm.ExplorationDoubleDie1 = "2";
        vm.ExplorationDoubleDie2 = "5";
        Assert.Equal("35", vm.ExplorationGoldAmount);
        Assert.Equal(35, vm.FoundGold);

        vm.ExplorationDoubleDie2 = "2";
        Assert.True(vm.IsExplorationNone);
        Assert.Equal(0, vm.FoundGold);
    }

    [Fact]
    public void Pit_SentHeroDevoured()
    {
        var heroes = TwoHeroes();
        var pit = Double(6,
            new ExplorationOutcome { SubRollMin = 1, SubRollMax = 1, Kind = ExplorationOutcomeKind.None, CausesDeath = true },
            new ExplorationOutcome { SubRollMin = 2, SubRollMax = 6, Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "D3" });
        pit.RequiresSentHero = true;
        var vm = Rolled(heroes, pit, 6);
        Assert.False(vm.ShowExplorationSubRoll);

        vm.SelectedSentHeroOption = vm.SentHeroOptions.Single(o => o.Hero == heroes[0]);
        vm.ExplorationSubRoll = "1";

        Assert.Same(heroes[0], vm.PitDevouredHero);
    }

    // --- Choix accordés ------------------------------------------------------------------------------------------------

    [Fact]
    public void DistributedXp_MustBeFullyAssigned()
    {
        var heroes = TwoHeroes();
        var vm = Rolled(heroes, Double(4, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsDistributedHeroExperienceFormula = "D3" }), 4);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));

        vm.DistributedExperienceTotal = "2";
        vm.IncrementDistributedExperienceCommand.Execute(heroes[0]);
        Assert.Equal(1, vm.DistributedExperienceRemaining);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.NotNull(vm.DistributedExperienceError);

        vm.IncrementDistributedExperienceCommand.Execute(heroes[1]);
        vm.IncrementDistributedExperienceCommand.Execute(heroes[1]);
        Assert.Equal(1, heroes[1].DistributedExplorationExperience);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));

        vm.DecrementDistributedExperienceCommand.Execute(heroes[1]);
        vm.DecrementDistributedExperienceCommand.Execute(heroes[1]);
        Assert.Equal(0, heroes[1].DistributedExplorationExperience);
    }

    [Fact]
    public void BranchChange_ClearsPreviousInput()
    {
        var gold = new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6", BranchText = "Or" };
        var xp = new ExplorationOutcome
        {
            Kind = ExplorationOutcomeKind.None,
            GrantsDistributedHeroExperienceFormula = "D3",
            BranchText = "XP",
            RestrictedToWarbandArchetypeOfficialIds = ["warband.undead"],
        };
        var prisoners = Double(5, xp, gold);
        prisoners.RollsIndependently = true;
        var vm = Rolled(TwoHeroes(), prisoners, 5);
        vm.ExplorationGoldAmount = "4";

        vm.SelectedWarbandBranch = vm.WarbandBranchOptions.Single(b => b.Outcome == xp);

        Assert.Equal(string.Empty, vm.ExplorationGoldAmount);
        Assert.Equal(0, vm.FoundGold);
        Assert.True(vm.HasDistributedHeroExperienceGrant);
    }

    [Fact]
    public void EquippedHenchman_CostInDraft_UnaffordableBlocks()
    {
        var guards = Henchmen();
        guards.Equipment.Add(new WarriorEquipment { Item = new EquipmentItem { Name = "Hallebarde", Cost = 150 } });
        var prisoners = Double(5, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsOptionalEquippedHenchman = true });
        var vm = Rolled([Row(Hero(21, "Hans")), Row(Hero(22, "Otto")), Row(guards)], prisoners, 5);
        var before = _session.Draft(DraftStage.AfterExploration).Treasury;
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));

        vm.SelectedEquippedHenchmanGroupOption = vm.EquippedHenchmanGroupOptions[1];

        Assert.Equal(before - 150, _session.Draft(DraftStage.AfterExploration).Treasury);
        Assert.False(vm.CanAffordEquippedHenchman);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.NotNull(vm.EquippedHenchmanError);
        Assert.Equal(1, vm.ExplorationJoinedHeadCount);
    }

    [Fact]
    public void WeaponBlessing_HeroWeaponsOnly_PreviewBlessed()
    {
        _rules[OfficialIds.BlessedWeaponRule] = new SpecialRule { Id = 9, Name = "Arme bénie" };
        var hero = Hero(21, "Hans");
        var sword = new WarriorEquipment { Id = 1, Item = new EquipmentItem { Name = "Épée", Category = EquipmentCategory.MeleeWeapon } };
        hero.Equipment.Add(sword);
        hero.Equipment.Add(new WarriorEquipment { Id = 2, Item = new EquipmentItem { Name = "Armure", Category = EquipmentCategory.Armour } });
        var guards = Henchmen();
        guards.Equipment.Add(new WarriorEquipment { Item = new EquipmentItem { Name = "Lance", Category = EquipmentCategory.MeleeWeapon } });
        var shrine = Double(6, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsWeaponBlessing = true });
        var vm = Rolled([Row(hero), Row(Hero(22, "Otto")), Row(guards)], shrine, 6);

        Assert.Equal([null, sword], vm.WeaponBlessingOptions.Select(o => o.Equipment));

        vm.SelectedWeaponBlessingOption = vm.WeaponBlessingOptions[1];
        Assert.Equal("Arme bénie", vm.BlessedWeaponPreview!.BlessingRule!.Name);
    }

    [Fact]
    public async Task FreeHiredSword_ExcludesEngagedAndHired_TellsMercenaries()
    {
        var engaged = new Warrior { Id = 50, Name = "Ogre", IsHero = true, HiredSwordId = 5 };
        _roster.HiredSwordChosenForHire = new HiredSword { Id = 6, Name = "Elfe" };
        _roster.EligibleHiredSwords.Add(new HiredSword { Id = 8, Name = "Tueur" });
        var outsider = new HiredSword { Id = 7, Name = "Démon", RestrictedToWarbandArchetypeIds = [99] };
        _dialogs.PickedHiredSword = outsider;
        var favour = Double(3, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsFreeHiredSword = true });
        var vm = Rolled([Row(Hero(21, "Hans")), Row(engaged)], favour, 3);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));

        await vm.AddFreeHiredSwordCommand.ExecuteAsync(null);

        Assert.Equal([5, 6], _dialogs.HiredSwordExclusions.Single());
        Assert.Same(outsider, vm.FreeHiredSword);
        Assert.Equal(7, _roster.FreeHiredSwordId);
        Assert.True(vm.HasFreeHiredSwordWarning);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));

        vm.RemoveFreeHiredSwordCommand.Execute(outsider);
        Assert.Null(_roster.FreeHiredSwordId);
    }

    // --- Objets trouvés ------------------------------------------------------------------------------------------------

    [Fact]
    public void FoundItems_GoToReserveBeforeSales()
    {
        var sword = Item("equipment.sword", "Épée");
        var dagger = Item("equipment.dagger", "Dague");
        var cart = Double(2, new ExplorationOutcome
        {
            Kind = ExplorationOutcomeKind.Item,
            EquipmentItemOfficialId = sword.OfficialId,
            SecondaryEquipmentItemOfficialId = dagger.OfficialId,
            ItemQuantityFormula = "D3",
        });
        var vm = Rolled(TwoHeroes(), cart, 2);
        _session.Register(vm.ReserveItemsContributor);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));

        vm.ExplorationItemQuantity = "2";

        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
        var reserve = _session.Draft(DraftStage.BeforeSales).Reserve.Lines;
        Assert.Equal(2, reserve.Single(l => l.Item == sword).Quantity);
        Assert.Equal(1, reserve.Single(l => l.Item == dagger).Quantity);
        Assert.Empty(_session.Draft(DraftStage.AfterExploration).Reserve.Lines);
    }

    [Fact]
    public void BonusItem_OnTheGoldDie()
    {
        var charm = Item("equipment.lucky-charm", "Porte-bonheur", EquipmentCategory.MiscellaneousEquipment);
        var shop = Double(2,
            new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" },
            new ExplorationOutcome { SubRollMin = 1, SubRollMax = 1, Kind = ExplorationOutcomeKind.Item, EquipmentItemOfficialId = charm.OfficialId });
        var vm = Rolled(TwoHeroes(), shop, 2);

        vm.ExplorationGoldAmount = "3";
        Assert.False(vm.HasBonusItem);

        vm.ExplorationGoldAmount = "1";
        Assert.Same(charm, vm.BonusItem!.Item);
        Assert.Contains(vm.PendingExplorationItems(), i => i.Item == charm);
    }

    [Fact]
    public void IndependentOutcomes_GoldOfPassedLines()
    {
        var hoard = new ExplorationResult
        {
            DiceCount = 3,
            Value = 4,
            Name = "Trésor caché",
            RollsIndependently = true,
            Outcomes =
            [
                new ExplorationOutcome { SubRollMin = 5, Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D3x10" },
                new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "5D6" },
            ],
        };
        _roster.IsVictory = true;
        var vm = Rolled(TwoHeroes(), hoard, 4);

        Assert.True(vm.IsIndependentThresholdResult);
        var auto = vm.IndependentOutcomeEntries[0];
        var threshold = vm.IndependentOutcomeEntries[1];
        Assert.True(auto.IsAuto);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));

        auto.AmountRoll = "18";
        threshold.CheckRoll = "2";
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(18, vm.FoundGold);

        threshold.CheckRoll = "6";
        threshold.AmountRoll = "20";
        Assert.Equal(38, vm.FoundGold);
    }
}

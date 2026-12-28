using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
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
    private readonly IExplorationRewardService _rewards = CallRecorder<IExplorationRewardService>.Create().Service;
    private readonly IPostBattleSequenceService _sequence = CallRecorder<IPostBattleSequenceService>.Create().Service;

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
        var vm = new ExplorationStepsViewModel(_session, Loc, _dialogs, _rewards, _sequence);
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
        Assert.Equal(2, vm.BaselineWyrdstoneShardsFound);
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
        Assert.Equal(before.Wyrdstone + 2, draft.Wyrdstone);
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

    // --- Mutation : saisies, messages, notifications ------------------------------------------------------------------

    private static string Required => Loc["EndOfGameRollRequired"];

    private static Warrior HeroWithEffects(int id, string name, params SkillEffect[] effects)
    {
        var hero = Hero(id, name);
        hero.Skills.Add(new WarriorSkill { Item = new Skill { Id = id, Name = "Flair", Effects = effects.ToList() } });
        return hero;
    }

    private static SkillEffect Effect(EffectKind kind, string? value = null) =>
        new() { Moment = EffectMoment.ExplorationRoll, Kind = kind, Value = value };

    private static List<string> Notifications(ExplorationStepsViewModel vm)
    {
        var names = new List<string>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName!);
        return names;
    }

    private static string[] Inputs(ExplorationStepsViewModel vm) =>
    [
        vm.ExplorationSubRoll, vm.ArtefactRoll, vm.StatTestRoll, vm.BonusStatTestRoll, vm.ExplorationDoubleDie1,
        vm.ExplorationDoubleDie2, vm.ExplorationGoldAmount, vm.ExplorationItemQuantity, vm.ExplorationItemFoundValue,
        vm.ExplorationWyrdstoneAmount, vm.DistributedExperienceTotal,
    ];

    [Fact]
    public void Inputs_StartEmpty()
    {
        var vm = Open(TwoHeroes());

        Assert.All(Inputs(vm), value => Assert.Equal(string.Empty, value));
        vm.PrepareRollStep();
        Assert.All(vm.ExplorationDice, d => Assert.Equal(string.Empty, d.ManualRoll));
    }

    [Fact]
    public void NewRoll_ClearsEveryInput()
    {
        var gold = new ExplorationOutcome { SubRollMin = 1, SubRollMax = 3, Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" };
        var shards = new ExplorationOutcome { SubRollMin = 4, SubRollMax = 6, Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "D3" };
        var vm = Rolled(TwoHeroes(), Double(2, gold, shards), 2);
        vm.StatTestRoll = "3";
        vm.BonusStatTestRoll = "4";
        vm.ExplorationDoubleDie1 = "2";
        vm.ExplorationDoubleDie2 = "2";
        vm.DistributedExperienceTotal = "2";
        vm.ExplorationSubRoll = "5";
        vm.ArtefactRoll = "3";
        vm.ExplorationWyrdstoneAmount = "2";
        vm.ExplorationGoldAmount = "4";
        vm.ExplorationItemQuantity = "1";
        vm.ExplorationItemFoundValue = "10";

        Roll(vm, 3, 4);

        Assert.All(Inputs(vm), value => Assert.Equal(string.Empty, value));
        Assert.False(vm.HasExplorationResult);
    }

    [Fact]
    public void Die_OnlyOneToSixCounts_ErrorClearedByAValidRoll()
    {
        var vm = Open(TwoHeroes());
        vm.PrepareRollStep();
        Assert.False(vm.CanGoNext(StepKind.ExplorationRoll));
        var die = vm.ExplorationDice[0];
        Assert.Equal(Required, die.RollError);

        die.ManualRoll = "0";
        Assert.Null(die.Value);
        die.ManualRoll = "7";
        Assert.Null(die.Value);
        Assert.Equal(Required, die.RollError);

        die.ManualRoll = "1";
        Assert.Equal(1, die.Value);
        Assert.Null(die.RollError);
        die.ManualRoll = "6";
        Assert.Equal(6, die.Value);
    }

    [Fact]
    public void GoldAmount_BlankStillMissing_ValueClearsError()
    {
        var vm = Rolled(TwoHeroes(), Double(4, new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" }), 4);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Required, vm.ExplorationAmountError);

        vm.ExplorationGoldAmount = "  ";
        Assert.Equal(Required, vm.ExplorationAmountError);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));

        vm.ExplorationGoldAmount = "3";
        Assert.Null(vm.ExplorationAmountError);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    [Fact]
    public void ItemQuantityAndFoundValue_BothRequired()
    {
        var ring = Item("equipment.ring", "Bague", EquipmentCategory.MiscellaneousEquipment);
        var jeweller = Double(3, new ExplorationOutcome
        {
            Kind = ExplorationOutcomeKind.Item,
            EquipmentItemOfficialId = ring.OfficialId,
            ItemQuantityFormula = "D3",
            FoundValueFormula = "D6x10",
        });
        var vm = Rolled(TwoHeroes(), jeweller, 3);
        Assert.True(vm.ShowExplorationItemFoundValueRoll);

        vm.ExplorationItemQuantity = "  ";
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Required, vm.ExplorationAmountError);
        vm.ExplorationItemQuantity = "2";
        Assert.Null(vm.ExplorationAmountError);

        vm.ExplorationItemFoundValue = "  ";
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        vm.ExplorationItemFoundValue = "30";
        Assert.Null(vm.ExplorationAmountError);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(30, vm.ResolvedExplorationItem!.FoundValueOverride);
        Assert.Equal(2, vm.PendingExplorationItems().Single().Quantity);
    }

    [Fact]
    public void WyrdstoneAmount_BlankStillMissing_NotifiesShards()
    {
        var vm = Rolled(TwoHeroes(), Double(4, new ExplorationOutcome { Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "D3" }), 4);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        var names = Notifications(vm);

        vm.ExplorationWyrdstoneAmount = "  ";
        Assert.Equal(Required, vm.ExplorationAmountError);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));

        vm.ExplorationWyrdstoneAmount = "2";
        Assert.Null(vm.ExplorationAmountError);
        Assert.Contains(nameof(vm.FoundWyrdstoneShards), names);
    }

    [Fact]
    public void FixedWyrdstoneOrQuantity_FilledWithoutRoll()
    {
        var vm = Rolled(TwoHeroes(), Double(4, new ExplorationOutcome { Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "1" }), 4);
        Assert.Equal("1", vm.ExplorationWyrdstoneAmount);
        Assert.False(vm.ShowExplorationWyrdstoneRoll);

        var axe = Item("equipment.axe", "Hache");
        vm = Rolled(TwoHeroes(), Double(4, new ExplorationOutcome
        {
            Kind = ExplorationOutcomeKind.Item,
            EquipmentItemOfficialId = axe.OfficialId,
            ItemQuantityFormula = "1",
        }), 4);
        Assert.Equal("1", vm.ExplorationItemQuantity);
        Assert.False(vm.ShowExplorationItemQuantityRoll);
        Assert.True(vm.IsExplorationItem);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    [Fact]
    public void SubRoll_ErrorText()
    {
        var vm = Rolled(TwoHeroes(), Double(2,
            new ExplorationOutcome { SubRollMin = 1, SubRollMax = 3, Kind = ExplorationOutcomeKind.None, Note = "Rien" },
            new ExplorationOutcome { SubRollMin = 4, SubRollMax = 5, Kind = ExplorationOutcomeKind.None, Note = "Rat" },
            new ExplorationOutcome { SubRollMin = 6, SubRollMax = 6, Kind = ExplorationOutcomeKind.None, Note = "Chat", BranchText = "A cat." }), 2);

        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Required, vm.ExplorationSubRollError);

        vm.ExplorationSubRoll = "4";
        Assert.Null(vm.ExplorationSubRollError);
        Assert.Equal("Rat", vm.ExplorationNoteText);
        // Le texte traduit passe avant l'étiquette, écrite en français seulement.
        vm.ExplorationSubRoll = "6";
        Assert.Equal("A cat.", vm.ExplorationNoteText);
        Assert.True(vm.ShowExplorationNoteInBranchSection);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    [Fact]
    public void StatTestRoll_BlankKeepsError()
    {
        var well = Double(3,
            new ExplorationOutcome { StatTestPass = true, Kind = ExplorationOutcomeKind.None, Note = "Rien" },
            new ExplorationOutcome { StatTestPass = false, Kind = ExplorationOutcomeKind.None, CausesSickness = true });
        well.StatTestField = ExplorationStatField.Toughness;
        var vm = Rolled(TwoHeroes(), well, 3);
        vm.SelectedStatTestHeroOption = vm.StatTestHeroOptions[1];
        Assert.True(vm.ShowStatTestRoll);
        Assert.Equal("D6", vm.StatTestRollPlaceholder);
        Assert.Equal(3, vm.StatTestStatValue);
        Assert.Equal(Loc["EndOfGameStatFieldToughness"], vm.StatTestFieldLabel);

        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Required, vm.StatTestError);
        vm.StatTestRoll = "  ";
        Assert.Equal(Required, vm.StatTestError);
        vm.StatTestRoll = "2";
        Assert.Null(vm.StatTestError);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    [Fact]
    public void LeadershipTest_PlaceholderAndLabel()
    {
        var tavern = Double(4, new ExplorationOutcome { StatTestPass = true, Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" });
        tavern.StatTestField = ExplorationStatField.Leadership;
        var vm = Rolled(TwoHeroes(), tavern, 4);

        Assert.Equal("2D6", vm.StatTestRollPlaceholder);
        Assert.Equal(Loc["EndOfGameStatFieldLeadership"], vm.StatTestFieldLabel);
        Assert.False(vm.ShowStatTestRoll);
        Assert.False(vm.StatTestLeaderUnavailable);
    }

    [Fact]
    public void LeaderTest_WithoutLeader_Unavailable_NothingToEnter()
    {
        var tavern = Double(4, new ExplorationOutcome { StatTestPass = true, Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" });
        tavern.StatTestField = ExplorationStatField.Leadership;
        tavern.StatTestTargetsLeader = true;
        var vm = Rolled(TwoHeroes(), tavern, 4);

        Assert.Null(vm.StatTestHero);
        Assert.True(vm.StatTestLeaderUnavailable);
        Assert.False(vm.HasStatTestTesterWarning);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    [Fact]
    public void LeaderTest_OtherHero_WarningText()
    {
        var tavern = Double(4, new ExplorationOutcome { StatTestPass = true, Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" });
        tavern.StatTestField = ExplorationStatField.Leadership;
        tavern.StatTestTargetsLeader = true;
        var leader = Row(Hero(21, "Hans", isLeader: true));
        var other = Row(Hero(22, "Otto"));
        var vm = Rolled([leader, other], tavern, 4);

        vm.SelectedStatTestHeroOption = vm.StatTestHeroOptions.Single(o => o.Hero == other);

        Assert.Equal(Loc["EndOfGameStatTestNotLeaderWarning"], vm.StatTestTesterWarning);
        vm.SelectedStatTestHeroOption = null;
        Assert.Same(other, vm.StatTestHero);
    }

    [Fact]
    public void DoubleRoll_BlankKeepsError()
    {
        var merchant = Double(5,
            new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "2D6x5" },
            new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, RequiresDoubleRoll = true, Note = "Symbole" });
        merchant.RequiresDoubleRoll = true;
        var vm = Rolled(TwoHeroes(), merchant, 5);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Required, vm.ExplorationDoubleRollError);

        vm.ExplorationDoubleDie1 = "  ";
        Assert.Equal(Required, vm.ExplorationDoubleRollError);
        vm.ExplorationDoubleDie1 = "3";
        Assert.Null(vm.ExplorationDoubleRollError);

        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        vm.ExplorationDoubleDie2 = "  ";
        Assert.Equal(Required, vm.ExplorationDoubleRollError);
        vm.ExplorationDoubleDie2 = "4";
        Assert.Null(vm.ExplorationDoubleRollError);
        Assert.Equal("35", vm.ExplorationGoldAmount);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    private ExplorationResult BrokenBuilding(EquipmentItem prize)
    {
        var building = Double(6,
            new ExplorationOutcome { Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "1" },
            new ExplorationOutcome { StatTestPass = true, Kind = ExplorationOutcomeKind.Item, EquipmentItemOfficialId = prize.OfficialId });
        building.BonusStatTestField = ExplorationStatField.Leadership;
        return building;
    }

    [Fact]
    public void BonusLeaderTest_RequiredWhenLeaderPresent()
    {
        var prize = Item("equipment.holy-relic", "Relique", EquipmentCategory.MiscellaneousEquipment);
        var vm = Rolled([Row(Hero(21, "Hans", isLeader: true)), Row(Hero(22, "Otto"))], BrokenBuilding(prize), 6);
        Assert.True(vm.ShowBonusStatTest);
        Assert.Equal("2D6", vm.BonusStatTestRollPlaceholder);
        Assert.Equal(Loc["EndOfGameStatFieldLeadership"], vm.BonusStatTestFieldLabel);
        Assert.Equal(7, vm.BonusStatTestStatValue);

        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Required, vm.BonusStatTestError);
        vm.BonusStatTestRoll = "  ";
        Assert.Equal(Required, vm.BonusStatTestError);

        vm.BonusStatTestRoll = "9";
        Assert.Null(vm.BonusStatTestError);
        Assert.False(vm.HasBonusStatTestOutcome);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));

        vm.BonusStatTestRoll = "5";
        Assert.True(vm.HasBonusStatTestOutcome);
        Assert.Same(prize, vm.BonusStatTestItem!.Item);
    }

    [Fact]
    public void BonusToughnessTest_LeaderToughness_SingleDie()
    {
        var prize = Item("equipment.holy-relic", "Relique", EquipmentCategory.MiscellaneousEquipment);
        var building = BrokenBuilding(prize);
        building.BonusStatTestField = ExplorationStatField.Toughness;
        var vm = Rolled([Row(Hero(21, "Hans", isLeader: true)), Row(Hero(22, "Otto"))], building, 6);

        Assert.Equal("D6", vm.BonusStatTestRollPlaceholder);
        Assert.Equal(Loc["EndOfGameStatFieldToughness"], vm.BonusStatTestFieldLabel);
        Assert.Equal(3, vm.BonusStatTestStatValue);
    }

    [Fact]
    public void BonusLeaderTest_WithoutLeader_NotRequired()
    {
        var prize = Item("equipment.holy-relic", "Relique", EquipmentCategory.MiscellaneousEquipment);
        var vm = Rolled(TwoHeroes(), BrokenBuilding(prize), 6);

        Assert.Null(vm.BonusStatTestLeader);
        Assert.Null(vm.BonusStatTestStatValue);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    [Fact]
    public void Artefact_RollRequired_ThenItem()
    {
        Item("equipment.att-la-s-plate-mail", "Att'la's Plate Mail", EquipmentCategory.MiscellaneousEquipment);
        var villa = Double(6, new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, TriggersArtefactRoll = true });
        var vm = Rolled(TwoHeroes(), villa, 6);
        Assert.True(vm.ShowArtefactRoll);
        Assert.False(vm.IsExplorationItem);

        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Required, vm.ArtefactRollError);
        vm.ArtefactRoll = "  ";
        Assert.Equal(Required, vm.ArtefactRollError);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));

        vm.ArtefactRoll = "3";
        Assert.Null(vm.ArtefactRollError);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal("equipment.att-la-s-plate-mail", vm.ResolvedArtefactItemId);
        Assert.Equal("equipment.att-la-s-plate-mail", vm.PendingExplorationItems().Single().Item.OfficialId);
    }

    [Fact]
    public void DistributedXp_ErrorTextAndBlankTotal()
    {
        var vm = Rolled(TwoHeroes(), Double(4, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsDistributedHeroExperienceFormula = "D3" }), 4);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Required, vm.DistributedExperienceError);

        vm.DistributedExperienceTotal = "  ";
        Assert.Equal(Required, vm.DistributedExperienceError);
        vm.DistributedExperienceTotal = "1";
        Assert.Null(vm.DistributedExperienceError);
    }

    [Fact]
    public void BaselineWyrdstone_ZeroUntilEveryDie_ThenFromTotal()
    {
        var vm = Open(TwoHeroes());
        vm.PrepareRollStep();
        Roll(vm, 6);
        Assert.Equal(0, vm.BaselineWyrdstoneShardsFound);
        Assert.Equal(string.Format(Loc["EndOfGameBaselineWyrdstoneFormat"], 0, 0), vm.BaselineWyrdstoneShardsFoundDisplay);
        var names = Notifications(vm);

        Roll(vm, 6, 5);

        Assert.Equal(2, vm.BaselineWyrdstoneShardsFound);
        Assert.Equal(string.Format(Loc["EndOfGameBaselineWyrdstoneFormat"], 11, 2), vm.BaselineWyrdstoneShardsFoundDisplay);
        Assert.Equal(2, vm.FoundWyrdstoneShards);
        Assert.Contains(nameof(vm.BaselineWyrdstoneShardsFound), names);
        Assert.Contains(nameof(vm.BaselineWyrdstoneShardsFoundDisplay), names);
        Assert.Contains(nameof(vm.FoundWyrdstoneShards), names);
        Assert.Contains(nameof(vm.SelectedWarbandBranch), names);
        Assert.Contains(nameof(vm.WarbandBranchWarning), names);
        Assert.Contains(nameof(vm.HasWarbandBranchWarning), names);

        Roll(vm, 1, 2);
        Assert.Equal(1, vm.BaselineWyrdstoneShardsFound);
        Assert.Equal(string.Format(Loc["EndOfGameBaselineWyrdstoneFormat"], 3, 1), vm.BaselineWyrdstoneShardsFoundDisplay);
    }

    [Fact]
    public void DiceCount_Change_NotifiesCountAndWarning()
    {
        var vm = Open(TwoHeroes());
        vm.PrepareRollStep();
        var names = Notifications(vm);

        vm.IncrementExplorationDiceCommand.Execute(null);

        Assert.Contains(nameof(vm.EffectiveExplorationDiceCount), names);
        Assert.Contains(nameof(vm.ExplorationDiceCountWarning), names);
        Assert.Contains(nameof(vm.HasExplorationDiceCountWarning), names);
        Assert.Equal(string.Format(Loc["EndOfGameExplorationDiceCountWarning"], 2), vm.ExplorationDiceCountWarning);
    }

    [Fact]
    public void DiceCountChange_KeepsEnteredDice_ResolvesWithNewOnes()
    {
        var vm = Open(TwoHeroes(), [Double(3, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, Note = "Rien" })]);
        vm.PrepareRollStep();
        Roll(vm, 3, 1);
        vm.IncrementExplorationDiceCommand.Execute(null);
        Assert.Equal("3", vm.ExplorationDice[0].ManualRoll);
        Assert.False(vm.HasExplorationResult);

        vm.ExplorationDice[2].ManualRoll = "3";
        Assert.True(vm.HasExplorationResult);

        vm.DecrementExplorationDiceCommand.Execute(null);
        Assert.Equal(2, vm.ExplorationDice.Count);
        Assert.False(vm.HasExplorationResult);
    }

    [Fact]
    public void HeroRowXp_NotifiesRemaining()
    {
        var heroes = TwoHeroes();
        var vm = Open(heroes);
        var names = Notifications(vm);

        heroes[0].IsOutOfAction = true;
        Assert.DoesNotContain(nameof(vm.DistributedExperienceRemaining), names);
        heroes[0].DistributedExplorationExperience = 1;
        Assert.Contains(nameof(vm.DistributedExperienceRemaining), names);
    }

    private static ExplorationResult Pit()
    {
        var pit = Double(6,
            new ExplorationOutcome { SubRollMin = 1, SubRollMax = 1, Kind = ExplorationOutcomeKind.None, CausesDeath = true },
            new ExplorationOutcome { SubRollMin = 2, SubRollMax = 6, Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "D3" });
        pit.RequiresSentHero = true;
        return pit;
    }

    [Fact]
    public void PromotedHeroes_WatchedAndRemoved()
    {
        var promoted = Row(Hero(-1, "Gunther"));
        var vm = Rolled([Row(Hero(21, "Hans"))], Pit(), 6);
        _roster.PromotedHeroRows.Add(promoted);
        _roster.PromotionCount = 1;
        var names = Notifications(vm);

        vm.PromotedHeroesChanged(null);

        foreach (var name in new[]
        {
            nameof(vm.SurvivingHeroCount), nameof(vm.ExplorationDiceCount), nameof(vm.SentHeroOptions), nameof(vm.SentHeroEligibleHeroes),
            nameof(vm.StatTestHeroOptions), nameof(vm.StatTestEligibleHeroes), nameof(vm.DistributedExperienceEligibleHeroes),
            nameof(vm.DistributedExperienceRemaining),
        })
            Assert.Contains(name, names);
        Assert.Contains(vm.SentHeroOptions, o => o.Hero == promoted);
        names.Clear();
        promoted.DistributedExplorationExperience = 1;
        Assert.Contains(nameof(vm.DistributedExperienceRemaining), names);

        vm.SelectedSentHeroOption = vm.SentHeroOptions.Single(o => o.Hero == promoted);
        vm.SelectedStatTestHeroOption = vm.StatTestHeroOptions.Single(o => o.Hero == promoted);
        _roster.PromotedHeroRows.Clear();
        vm.PromotedHeroesChanged(promoted);

        Assert.Null(vm.SentHero);
        Assert.Null(vm.StatTestHero);
        names.Clear();
        promoted.DistributedExplorationExperience = 2;
        Assert.DoesNotContain(nameof(vm.DistributedExperienceRemaining), names);
    }

    [Fact]
    public void PromotedHeroesChanged_OtherRemoved_KeepsChoices()
    {
        var heroes = TwoHeroes();
        var vm = Rolled(heroes, Pit(), 6);
        vm.SelectedSentHeroOption = vm.SentHeroOptions.Single(o => o.Hero == heroes[0]);

        vm.PromotedHeroesChanged(Row(Hero(-1, "Gunther")));

        Assert.Same(heroes[0], vm.SentHero);
    }

    [Fact]
    public void SentHero_InvalidOptionIgnored_DevouredOnlyOnDeath()
    {
        var heroes = TwoHeroes();
        var vm = Rolled(heroes, Pit(), 6);
        Assert.True(vm.ShowSentHeroPicker);
        Assert.Equal(Loc["EndOfGamePassByOption"], vm.SentHeroOptions[0].DisplayName);
        vm.SelectedSentHeroOption = vm.SentHeroOptions[1];

        vm.SelectedSentHeroOption = null;
        Assert.Same(heroes[0], vm.SentHero);
        vm.ExplorationSubRoll = "4";
        Assert.Null(vm.PitDevouredHero);
    }

    // --- Mutation : effets ---------------------------------------------------------------------------------------------

    [Fact]
    public void Effects_RowsBuiltPerKind()
    {
        var hero = HeroWithEffects(21, "Hans", Effect(EffectKind.ExtraDie, "2"), Effect(EffectKind.Reroll),
            Effect(EffectKind.AdjustDie, "1"), Effect(EffectKind.Reminder));
        var vm = Open([Row(hero), Row(Hero(22, "Otto"))]);
        Assert.False(vm.HasExplorationDiceToggles);
        Assert.False(vm.HasExplorationDieActions);
        Assert.False(vm.HasExplorationReminders);
        var names = Notifications(vm);

        vm.PrepareRollStep();

        Assert.True(vm.HasExplorationDiceToggles);
        Assert.True(vm.HasExplorationDieActions);
        Assert.True(vm.HasExplorationReminders);
        foreach (var name in new[] { nameof(vm.HasExplorationDiceToggles), nameof(vm.HasExplorationDieActions), nameof(vm.HasExplorationReminders), nameof(vm.ExplorationDiceCount) })
            Assert.Contains(name, names);
        Assert.Equal(string.Format(Loc["EffectExtraDieMany"], 2), vm.ExplorationDiceToggles.Single().ValueText);
        Assert.Equal(4, vm.ExplorationDice.Count);
        var reroll = vm.ExplorationDieActions[0];
        Assert.Equal(Loc["EffectRerollDieDescription"], reroll.Description);
        Assert.Equal(Loc["EffectRerollAction"], reroll.ActionText);
        Assert.Equal(Loc["EffectUndo"], reroll.UndoText);
        var adjust = vm.ExplorationDieActions[1];
        Assert.Equal(string.Format(Loc["EffectAdjustDieDescription"], 1), adjust.Description);
        Assert.Equal(Loc["EffectAdjustAction"], adjust.ActionText);
        Assert.Equal(Loc["EffectUndo"], adjust.UndoText);
        Assert.Single(vm.ExplorationReminders);
    }

    [Fact]
    public void Effects_ExtraDieOne_Text_AndCountNotified()
    {
        var vm = Open([Row(HeroWithEffects(21, "Hans", Effect(EffectKind.ExtraDie))), Row(Hero(22, "Otto"))]);
        vm.PrepareRollStep();
        var toggle = vm.ExplorationDiceToggles.Single();
        Assert.Equal(Loc["EffectExtraDieOne"], toggle.ValueText);
        var names = Notifications(vm);

        toggle.IsOn = false;

        Assert.Contains(nameof(vm.ExplorationDiceCount), names);
        Assert.Equal(2, vm.ExplorationDice.Count);
    }

    [Fact]
    public void Effects_DeadHero_OffersNothing()
    {
        var dead = HeroWithEffects(21, "Hans", Effect(EffectKind.ExtraDie));
        dead.Status = WarriorStatus.Dead;
        var vm = Open([Row(dead), Row(Hero(22, "Otto"))]);

        vm.PrepareRollStep();

        Assert.Empty(vm.ExplorationDiceToggles);
    }

    [Fact]
    public async Task Effects_SameState_KeepsRows_ChangedState_RebuildsKeepingChoice()
    {
        var hans = Row(HeroWithEffects(21, "Hans", Effect(EffectKind.ExtraDie), Effect(EffectKind.Reroll), Effect(EffectKind.Reminder)));
        var vm = Open([hans, Row(Hero(22, "Otto"))]);
        vm.PrepareRollStep();
        vm.ExplorationDiceToggles.Single().IsOn = false;
        Roll(vm, 2, 5);
        _dialogs.ActionSheetChoice = _ => 0;
        await vm.ExplorationDieActions.Single().ActCommand.ExecuteAsync(null);

        vm.PrepareRollStep();
        Assert.False(vm.ExplorationDiceToggles.Single().IsOn);
        Assert.True(vm.ExplorationDieActions.Single().IsDone);

        hans.IsOutOfAction = true;
        vm.PrepareRollStep();
        Assert.False(Assert.Single(vm.ExplorationDiceToggles).IsOn);
        Assert.False(Assert.Single(vm.ExplorationDieActions).IsDone);
        Assert.Single(vm.ExplorationReminders);
    }

    [Fact]
    public async Task Reroll_BeforeEveryDie_AsksToRollFirst()
    {
        var vm = Open([Row(HeroWithEffects(21, "Hans", Effect(EffectKind.Reroll))), Row(Hero(22, "Otto"))]);
        vm.PrepareRollStep();
        var reroll = vm.ExplorationDieActions.Single();

        await reroll.ActCommand.ExecuteAsync(null);
        Roll(vm, 4);
        await reroll.ActCommand.ExecuteAsync(null);

        Assert.Equal(2, _dialogs.InfoMessages.Count);
        Assert.All(_dialogs.InfoMessages, m => Assert.Equal((reroll.Title, Loc["EffectRollDiceFirst"]), m));
        Assert.Empty(_dialogs.ActionSheetTitles);
        Assert.False(reroll.IsDone);
    }

    [Fact]
    public async Task Reroll_PickedDie_Rerolled_UndoRestores()
    {
        var vm = Open([Row(HeroWithEffects(21, "Hans", Effect(EffectKind.Reroll))), Row(Hero(22, "Otto"))]);
        vm.PrepareRollStep();
        Roll(vm, 2, 5);
        var reroll = vm.ExplorationDieActions.Single();
        IReadOnlyList<string>? offered = null;
        _dialogs.ActionSheetChoice = options => { offered = options; return 1; };

        await reroll.ActCommand.ExecuteAsync(null);

        var die = vm.ExplorationDice[1];
        Assert.Equal(Loc["EffectPickDieTitle"], _dialogs.ActionSheetTitles.Single());
        Assert.Equal(new[]
        {
            string.Format(Loc["EffectDieOption"], vm.ExplorationDice[0].Index, 2),
            string.Format(Loc["EffectDieOption"], die.Index, 5),
        }, offered);
        Assert.Equal("2", vm.ExplorationDice[0].ManualRoll);
        Assert.InRange(die.Value!.Value, 1, 6);
        Assert.True(reroll.IsDone);
        Assert.Equal(string.Format(Loc["EffectDieChangeFormat"], die.Index, "5", die.ManualRoll), reroll.DoneText);

        reroll.UndoCommand.Execute(null);
        Assert.Equal("5", die.ManualRoll);
        Assert.False(reroll.IsDone);
    }

    [Theory]
    [InlineData(EffectKind.Reroll, -1)]
    [InlineData(EffectKind.Reroll, 2)]
    [InlineData(EffectKind.AdjustDie, -1)]
    [InlineData(EffectKind.AdjustDie, 4)]
    public async Task DieAction_Cancelled_NothingChanges(EffectKind kind, int choice)
    {
        var vm = Open([Row(HeroWithEffects(21, "Hans", Effect(kind))), Row(Hero(22, "Otto"))]);
        vm.PrepareRollStep();
        Roll(vm, 2, 5);
        _dialogs.ActionSheetChoice = _ => choice;

        foreach (var action in vm.ExplorationDieActions)
        {
            await action.ActCommand.ExecuteAsync(null);
            Assert.False(action.IsDone);
        }

        Assert.Equal("2", vm.ExplorationDice[0].ManualRoll);
        Assert.Equal("5", vm.ExplorationDice[1].ManualRoll);
    }

    [Fact]
    public async Task Adjust_OffersOnlyRealChanges()
    {
        var vm = Open([Row(HeroWithEffects(21, "Hans", Effect(EffectKind.AdjustDie, "1"))), Row(Hero(22, "Otto"))]);
        vm.PrepareRollStep();
        Roll(vm, 1, 6);
        var adjust = vm.ExplorationDieActions.Single();
        IReadOnlyList<string>? offered = null;
        _dialogs.ActionSheetChoice = options => { offered = options; return 1; };

        await adjust.ActCommand.ExecuteAsync(null);

        var first = vm.ExplorationDice[0];
        var second = vm.ExplorationDice[1];
        Assert.Equal(new[]
        {
            string.Format(Loc["EffectDieChangeFormat"], first.Index, 1, 2),
            string.Format(Loc["EffectDieChangeFormat"], second.Index, 6, 5),
        }, offered);
        Assert.Equal("5", second.ManualRoll);
        Assert.True(adjust.IsDone);
        Assert.Equal(string.Format(Loc["EffectDieChangeFormat"], second.Index, "6", "5"), adjust.DoneText);
    }

    // --- Mutation : résultats à seuils ---------------------------------------------------------------------------------

    [Fact]
    public void IndependentOutcomes_LabelsAndRequiredRolls()
    {
        var gem = Item("equipment.gem", "Gemme", EquipmentCategory.MiscellaneousEquipment);
        var hoard = new ExplorationResult
        {
            DiceCount = 3,
            Value = 4,
            Name = "Trésor caché",
            RollsIndependently = true,
            Outcomes =
            [
                new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, TriggersArtefactRoll = true, SubRollMin = 6 },
                new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, EquipmentItemOfficialId = gem.OfficialId, ItemQuantityFormula = "D3", SubRollMin = 4 },
                new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, EquipmentItemOfficialId = "equipment.unknown", ItemQuantityFormula = "1", SubRollMin = 4 },
                new ExplorationOutcome { Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "D3", SubRollMin = 5 },
                new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D3x10", SubRollMin = 5 },
                new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "5D6" },
                new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, SubRollMin = 3 },
            ],
        };
        _roster.IsVictory = true;
        var vm = Rolled(TwoHeroes(), hoard, 4);

        Assert.Equal(new[]
        {
            Loc["EndOfGameAutoGoldRowLabel"], Loc["EndOfGameThresholdGoldRowLabel"], Loc["EndOfGameWyrdstoneRowLabel"],
            "Gemme", "equipment.unknown", Loc["EndOfGameArtefactRowLabel"], string.Empty,
        }, vm.IndependentOutcomeEntries.Select(e => e.Label));

        var auto = vm.IndependentOutcomeEntries[0];
        var thresholdGold = vm.IndependentOutcomeEntries[1];
        var shards = vm.IndependentOutcomeEntries[2];
        var gems = vm.IndependentOutcomeEntries[3];
        var unknown = vm.IndependentOutcomeEntries[4];
        var artefact = vm.IndependentOutcomeEntries[5];
        var nothing = vm.IndependentOutcomeEntries[6];
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Required, auto.AmountRollError);
        Assert.Equal(Required, thresholdGold.CheckRollError);
        Assert.Null(thresholdGold.AmountRollError);

        foreach (var entry in new[] { thresholdGold, shards, gems, unknown, artefact, nothing }) entry.CheckRoll = "6";
        auto.AmountRoll = "18";
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Required, thresholdGold.AmountRollError);
        Assert.Equal(Required, shards.AmountRollError);
        Assert.Equal(Required, gems.ItemQuantityError);
        Assert.Equal(Required, artefact.ArtefactRollError);

        thresholdGold.AmountRoll = "20";
        shards.AmountRoll = "2";
        gems.ItemQuantity = "2";
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        artefact.ArtefactRoll = "3";
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));

        Assert.Equal(38, vm.IndependentOutcomeGold);
        Assert.Equal(2, vm.IndependentOutcomeWyrdstoneShards);
        Assert.Equal(38, vm.FoundGold);

        shards.CheckRoll = "1";
        thresholdGold.CheckRoll = "1";
        Assert.Equal(0, vm.IndependentOutcomeWyrdstoneShards);
        Assert.Equal(18, vm.IndependentOutcomeGold);
    }

    [Fact]
    public void IndependentOutcomes_ClearedByANewResult()
    {
        var hoard = new ExplorationResult
        {
            DiceCount = 2,
            Value = 4,
            Name = "Trésor",
            RollsIndependently = true,
            Outcomes = [new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "5D6" }],
        };
        var vm = Open(TwoHeroes(), [hoard, Double(5, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, Note = "Rien" })]);
        vm.PrepareRollStep();
        Roll(vm, 4, 4);
        Assert.Single(vm.IndependentOutcomeEntries);

        Roll(vm, 5, 5);

        Assert.Empty(vm.IndependentOutcomeEntries);
    }

    // --- Mutation : choix accordés -------------------------------------------------------------------------------------

    private static ExplorationResult Prisoners() =>
        Double(5, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsOptionalEquippedHenchman = true });

    [Fact]
    public void EquippedHenchman_OptionsPricedPerModel_JoinsItsArchetype()
    {
        var guards = Henchmen();
        guards.WarriorArchetypeId = 40;
        guards.Equipment.Add(new WarriorEquipment { Id = 1, Item = new EquipmentItem { Name = "Hallebarde", Cost = 10 } });
        guards.Equipment.Add(new WarriorEquipment { Id = 2, Item = new EquipmentItem { Name = "Casque", Cost = 5 } });
        var deadGroup = Henchmen(31);
        deadGroup.Status = WarriorStatus.Dead;
        var vm = Rolled([Row(Hero(21, "Hans")), Row(Hero(22, "Otto")), Row(guards), Row(deadGroup)], Prisoners(), 5);
        Assert.Null(vm.ExplorationEquippedHenchmanGroup);

        Assert.Equal(new[] { Loc["EndOfGameDoNotRecruitOption"], "Gardes (x3) — 15 CO" }, vm.EquippedHenchmanGroupOptions.Select(o => o.DisplayName));
        Assert.False(vm.ShowEquippedHenchmanTreasury);
        var names = Notifications(vm);
        vm.SelectedEquippedHenchmanGroupOption = vm.EquippedHenchmanGroupOptions[1];

        Assert.True(vm.ShowEquippedHenchmanTreasury);
        Assert.Contains(nameof(vm.ShowEquippedHenchmanTreasury), names);
        Assert.Equal(1, vm.ExplorationJoinedCountForArchetype(40));
        Assert.Equal(0, vm.ExplorationJoinedCountForArchetype(41));
        Assert.Equal(100 - 15, vm.EquippedHenchmanTreasuryAfter);
        Assert.True(vm.CanAffordEquippedHenchman);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));

        vm.SelectedEquippedHenchmanGroupOption = null;
        Assert.NotNull(vm.ExplorationEquippedHenchmanGroup);
        vm.SelectedEquippedHenchmanGroupOption = new ExplorationStepsViewModel.EquippedHenchmanGroupOption("Autre", null, 0);
        Assert.NotNull(vm.ExplorationEquippedHenchmanGroup);
        vm.SelectedEquippedHenchmanGroupOption = vm.EquippedHenchmanGroupOptions[0];
        Assert.Equal(0, vm.ExplorationJoinedHeadCount);
        Assert.Equal(0, vm.ExplorationJoinedCountForArchetype(40));
    }

    /// <summary>Deux pistolets par figurine : le prisonnier paie les deux ; la monnaie suit la langue.</summary>
    [Fact]
    public void EquippedHenchman_PaysEveryCopy_InTheAppLanguage()
    {
        var guards = Henchmen();
        guards.Equipment.Add(new WarriorEquipment { Id = 1, Item = new EquipmentItem { Name = "Pistolet", Cost = 15 }, Quantity = 2 });
        var vm = Rolled([Row(Hero(21, "Hans")), Row(Hero(22, "Otto")), Row(guards)], Prisoners(), 5);

        Assert.Equal("Gardes (x3) — 30 CO", vm.EquippedHenchmanGroupOptions[1].DisplayName);
        vm.SelectedEquippedHenchmanGroupOption = vm.EquippedHenchmanGroupOptions[1];
        Assert.Equal(100 - 30, vm.EquippedHenchmanTreasuryAfter);

        var previous = AppText.Instance.Language;
        try
        {
            AppText.Instance.Language = "en";
            Assert.EndsWith("— 30 GC", vm.EquippedHenchmanGroupOptions[1].DisplayName);
        }
        finally { AppText.Instance.Language = previous; }
    }

    [Fact]
    public void EquippedHenchman_ErrorTextThenClearedByAnotherGroup()
    {
        var rich = Henchmen();
        rich.Equipment.Add(new WarriorEquipment { Id = 1, Item = new EquipmentItem { Name = "Hallebarde", Cost = 150 } });
        var poor = Henchmen(31);
        var vm = Rolled([Row(Hero(21, "Hans")), Row(Hero(22, "Otto")), Row(rich), Row(poor)], Prisoners(), 5);
        vm.SelectedEquippedHenchmanGroupOption = vm.EquippedHenchmanGroupOptions[1];
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Loc["EndOfGameEquippedHenchmanUnaffordable"], vm.EquippedHenchmanError);
        var names = Notifications(vm);

        vm.RefreshTreasury();
        Assert.Contains(nameof(vm.EquippedHenchmanTreasuryAfter), names);
        Assert.Contains(nameof(vm.CanAffordEquippedHenchman), names);

        vm.SelectedEquippedHenchmanGroupOption = vm.EquippedHenchmanGroupOptions[2];
        Assert.Null(vm.EquippedHenchmanError);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    [Fact]
    public void WeaponBlessing_OptionTexts_InvalidIgnored_PreviewNotified()
    {
        _rules[OfficialIds.BlessedWeaponRule] = new SpecialRule { Id = 9, Name = "Arme bénie" };
        var hero = Hero(21, "Hans");
        hero.Equipment.Add(new WarriorEquipment { Id = 1, Item = new EquipmentItem { Name = "Arc", Category = EquipmentCategory.MissileWeapon } });
        hero.Equipment.Add(new WarriorEquipment { Id = 2, Item = new EquipmentItem { Name = "Pistolet", Category = EquipmentCategory.BlackPowderWeapon } });
        var dead = Hero(22, "Otto");
        dead.Status = WarriorStatus.Dead;
        dead.Equipment.Add(new WarriorEquipment { Id = 3, Item = new EquipmentItem { Name = "Épée", Category = EquipmentCategory.MeleeWeapon } });
        var shrine = Double(6, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsWeaponBlessing = true });
        var vm = Rolled([Row(hero), Row(dead)], shrine, 6);
        Assert.True(vm.HasWeaponBlessingGrant);

        Assert.Equal(new[] { Loc["EndOfGameDoNotBlessOption"], "Hans — Arc", "Hans — Pistolet" }, vm.WeaponBlessingOptions.Select(o => o.DisplayName));
        var names = Notifications(vm);
        vm.SelectedWeaponBlessingOption = vm.WeaponBlessingOptions[2];
        Assert.Contains(nameof(vm.BlessedWeaponPreview), names);

        vm.SelectedWeaponBlessingOption = null;
        vm.SelectedWeaponBlessingOption = new ExplorationStepsViewModel.WeaponBlessingOption("Autre", null, null);
        Assert.Equal("Pistolet", vm.SelectedWeaponBlessingOption!.Equipment!.Item.Name);
    }

    private static ExplorationResult Favour() =>
        Double(3, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsFreeHiredSword = true });

    [Fact]
    public void FreeHiredSword_NoneEligible_NothingRequired()
    {
        var vm = Rolled(TwoHeroes(), Favour(), 3);

        Assert.False(vm.HasEligibleFreeHiredSwords);
        Assert.True(vm.CanGoNext(StepKind.ExplorationResult));
    }

    [Fact]
    public async Task FreeHiredSword_ErrorText_WarningOnlyOutsideWarband_ChipAndLoadout()
    {
        _roster.EligibleHiredSwords.Add(new HiredSword { Id = 8, Name = "Tueur" });
        var vm = Rolled(TwoHeroes(), Favour(), 3);
        Assert.False(vm.CanGoNext(StepKind.ExplorationResult));
        Assert.Equal(Loc["EndOfGameChoiceRequired"], vm.FreeHiredSwordError);
        Assert.Empty(vm.FreeHiredSwordChipItems);

        var ogre = new HiredSword { Id = 9, Name = "Ogre", RestrictedToWarbandArchetypeIds = [3], StartingEquipmentChoices = [[], []] };
        _dialogs.PickedHiredSword = ogre;
        _dialogs.LoadoutChoice = _ => 1;
        await vm.AddFreeHiredSwordCommand.ExecuteAsync(null);

        Assert.Null(vm.FreeHiredSwordError);
        Assert.False(vm.HasFreeHiredSwordWarning);
        Assert.Same(ogre, Assert.Single(vm.FreeHiredSwordChipItems));
        Assert.Equal(1, vm.FreeHiredSwordLoadout!.ChoiceIndex);

        _dialogs.LoadoutChoice = _ => 0;
        await vm.ChangeFreeHiredSwordLoadoutCommand.ExecuteAsync(null);
        Assert.Equal(0, vm.FreeHiredSwordLoadout!.ChoiceIndex);
        Assert.Equal(("Ogre", (int?)1), _dialogs.LoadoutRequests[^1]);

        _dialogs.LoadoutChoice = _ => null;
        await vm.ChangeFreeHiredSwordLoadoutCommand.ExecuteAsync(null);
        Assert.Equal(0, vm.FreeHiredSwordLoadout!.ChoiceIndex);

        vm.RemoveFreeHiredSwordCommand.Execute(ogre);
        Assert.Null(vm.FreeHiredSwordLoadout);
        Assert.Empty(vm.FreeHiredSwordChipItems);
    }

    [Fact]
    public async Task FreeHiredSword_LoadoutCancelled_NotChosen()
    {
        _roster.EligibleHiredSwords.Add(new HiredSword { Id = 8, Name = "Tueur" });
        var vm = Rolled(TwoHeroes(), Favour(), 3);
        _dialogs.PickedHiredSword = new HiredSword { Id = 9, Name = "Ogre", StartingEquipmentChoices = [[], []] };

        await vm.AddFreeHiredSwordCommand.ExecuteAsync(null);

        Assert.Null(vm.SelectedFreeHiredSword);
        Assert.Null(vm.FreeHiredSwordLoadout);
        Assert.Null(_roster.FreeHiredSwordId);
    }

    [Fact]
    public async Task FreeHiredSword_OnlyWhileGranted()
    {
        _roster.EligibleHiredSwords.Add(new HiredSword { Id = 8, Name = "Tueur" });
        var vm = Open(TwoHeroes(), [Favour(), Double(4, new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, Note = "Rien" })]);
        vm.PrepareRollStep();
        Roll(vm, 3, 3);
        _dialogs.PickedHiredSword = new HiredSword { Id = 9, Name = "Ogre" };
        await vm.AddFreeHiredSwordCommand.ExecuteAsync(null);
        Assert.NotNull(vm.FreeHiredSword);

        Roll(vm, 4, 4);

        Assert.Null(vm.FreeHiredSword);
    }

    [Fact]
    public void Branch_ReservedToWarbands_WarningNamesThem_InvalidIgnored()
    {
        var mine = new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, Note = "Rien", BranchText = "Autres bandes" };
        var undead = new ExplorationOutcome
        {
            Kind = ExplorationOutcomeKind.None,
            Note = "Un Zombie",
            RestrictedToWarbandArchetypeOfficialIds = ["warband.undead"],
        };
        var straggler = Double(5, undead, mine);
        straggler.RollsIndependently = true;
        var vm = Rolled(TwoHeroes(), straggler, 5);
        Assert.Equal(new[] { "Un Zombie", "Autres bandes" }, vm.WarbandBranchOptions.Select(b => b.Text));
        Assert.Same(mine, vm.SelectedWarbandBranch!.Outcome);
        Assert.False(vm.HasWarbandBranchWarning);
        var names = Notifications(vm);

        vm.SelectedWarbandBranch = vm.WarbandBranchOptions[0];

        Assert.Equal(string.Format(Loc["EndOfGameBranchReservedWarning"], "Morts-Vivants"), vm.WarbandBranchWarning);
        Assert.Contains(nameof(vm.WarbandBranchWarning), names);
        Assert.Contains(nameof(vm.HasWarbandBranchWarning), names);
        vm.SelectedWarbandBranch = null;
        vm.SelectedWarbandBranch = new ExplorationStepsViewModel.ExplorationBranchOption(mine, "Autre");
        Assert.Same(undead, vm.SelectedWarbandBranch!.Outcome);
    }

    [Fact]
    public void Branch_ForOtherWarbands_GenericWarning()
    {
        var undead = new ExplorationOutcome
        {
            Kind = ExplorationOutcomeKind.None,
            Note = "Un Zombie",
            RestrictedToWarbandArchetypeOfficialIds = ["warband.undead"],
        };
        var others = new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, Note = "Rien" };
        var straggler = Double(5, undead, others);
        straggler.RollsIndependently = true;
        var vm = Open(TwoHeroes(), [straggler], warbandOfficialId: "warband.undead");
        vm.PrepareRollStep();
        Roll(vm, 5, 5);
        Assert.Same(undead, vm.SelectedWarbandBranch!.Outcome);

        vm.SelectedWarbandBranch = vm.WarbandBranchOptions[1];

        Assert.Equal(Loc["EndOfGameBranchOtherWarbandsWarning"], vm.WarbandBranchWarning);
    }

    [Fact]
    public void IndependentOutcomes_NewRollWithoutDouble_NoLongerCounted()
    {
        var hoard = new ExplorationResult
        {
            DiceCount = 2,
            Value = 4,
            Name = "Trésor caché",
            RollsIndependently = true,
            Outcomes =
            [
                new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "5D6" },
                new ExplorationOutcome { Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "D3", SubRollMin = 5 },
            ],
        };
        var vm = Rolled(TwoHeroes(), hoard, 4);
        vm.IndependentOutcomeEntries[0].AmountRoll = "18";
        vm.IndependentOutcomeEntries[1].CheckRoll = "6";
        vm.IndependentOutcomeEntries[1].AmountRoll = "2";
        Assert.Equal(118, _session.Draft(DraftStage.AfterExploration).TreasuryInput.TreasuryWithGains);

        Roll(vm, 4, 5);

        Assert.Empty(vm.IndependentOutcomeEntries);
        Assert.Equal(0, vm.FoundGold);
        Assert.Equal(2, vm.FoundWyrdstoneShards);
        var draft = _session.Draft(DraftStage.AfterExploration);
        Assert.Equal(100, draft.TreasuryInput.TreasuryWithGains);
        Assert.Equal(1 + 2, draft.Wyrdstone);
    }

    // --- Vente de pierre magique (StepKind.WyrdstoneSale) -------------------------------------------------------------

    private static void Sell(ExplorationStepsViewModel vm, int shards)
    {
        for (var i = 0; i < shards; i++) vm.IncrementShardsToSellCommand.Execute(null);
    }

    /// <summary>Barème du livre (p. 134) : or d'une vente selon les pierres vendues et l'effectif, par tranche.</summary>
    [Theory]
    [InlineData(3, 1, 45, 1)]
    [InlineData(4, 1, 40, 2)]
    [InlineData(6, 2, 55, 2)]
    [InlineData(7, 2, 50, 3)]
    [InlineData(9, 3, 65, 3)]
    [InlineData(10, 3, 60, 4)]
    [InlineData(12, 5, 80, 4)]
    [InlineData(13, 5, 70, 5)]
    [InlineData(15, 7, 100, 5)]
    [InlineData(16, 7, 90, 6)]
    [InlineData(20, 9, 100, 6)]
    public void WyrdstoneSale_TableByWarbandSize(int warbandSize, int shards, int gold, int highlightedColumn)
    {
        _warband.WyrdstoneShards = 9;
        var group = Henchmen();
        group.HeadCount = warbandSize - 1;
        // Un Franc-Tireur ne compte pas dans l'effectif de la vente.
        var hiredSword = new Warrior { Id = 50, Name = "Grom", HiredSwordId = 4 };
        var vm = Open([Row(Hero(21, "Hans")), Row(group), Row(hiredSword)]);

        Sell(vm, shards);

        Assert.Equal((shards, gold), (vm.ShardsToSell, vm.WyrdstoneSaleValue));
        Assert.Equal(string.Format(Loc["EndOfGameWyrdstoneSaleValueFormat"], shards, gold), vm.WyrdstoneSaleValueDisplay);
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7", "8+"], vm.WyrdstoneSaleTableRows.Select(r => r.ShardsLabel));
        var highlighted = vm.WyrdstoneSaleTableRows.Single(r => r.HighlightedBucketNumber != 0);
        Assert.Equal((shards >= 8 ? "8+" : shards.ToString(), highlightedColumn), (highlighted.ShardsLabel, highlighted.HighlightedBucketNumber));
    }

    /// <summary>Deux pierres choisies (le stock), puis l'Exploration refaite n'en trouve plus assez : la vente se limite au stock, sans
    /// oublier le choix, qui revient avec le stock.</summary>
    [Fact]
    public void WyrdstoneSale_StockDrops_BoundedWithoutForgettingTheChoice()
    {
        _warband.WyrdstoneShards = 0;
        var vm = Open(TwoHeroes());
        vm.PrepareRollStep();
        Roll(vm, 6, 6);
        Roll(vm, 6, 5);
        Assert.Equal(2, vm.MaxShardsToSell);
        Sell(vm, 3);
        Assert.Equal((2, 60), (vm.ShardsToSell, vm.WyrdstoneSaleValue));

        Roll(vm, 1, 2);
        Assert.Equal((1, 1, 45), (vm.MaxShardsToSell, vm.ShardsToSell, vm.WyrdstoneSaleValue));
        Assert.Equal(1, vm.WyrdstoneSaleTableRows.Single(r => r.ShardsLabel == "1").HighlightedBucketNumber);

        vm.ExplorationDice[0].ManualRoll = "";
        Assert.Equal((0, 0, 0), (vm.MaxShardsToSell, vm.ShardsToSell, vm.WyrdstoneSaleValue));
        Assert.All(vm.WyrdstoneSaleTableRows, r => Assert.Equal(0, r.HighlightedBucketNumber));

        Roll(vm, 6, 5);
        Assert.Equal((2, 60), (vm.ShardsToSell, vm.WyrdstoneSaleValue));
    }

    [Fact]
    public void WyrdstoneSale_GoldAndShards_ReachDraftAfterExploration()
    {
        _warband.WyrdstoneShards = 3;
        var vm = Open(TwoHeroes());
        Sell(vm, 2);

        Assert.Equal(3, _session.Draft(DraftStage.AfterExperience).Wyrdstone);
        var draft = _session.Draft(DraftStage.AfterExploration);
        Assert.Equal((160, 1), (draft.Treasury, draft.Wyrdstone));
    }

    /// <summary>Quatre guerriers et un Franc-Tireur, une pierre vendue 40 CO. Le duel d'« Une Poignée d'Or » a lieu après la
    /// vente : le meneur qui y meurt compte encore.</summary>
    [Fact]
    public void WyrdstoneSale_DuelDeath_KeepsTheSaleValue()
    {
        var leader = Row(Hero(21, "Hans", isLeader: true));
        var vm = OpenSaleOfFour(leader, Row(Hero(22, "Otto")));
        Assert.Equal((40, 140), (vm.WyrdstoneSaleValue, _session.Draft(DraftStage.AfterExploration).Treasury));

        leader.IsKilledInDuel = true;

        Assert.Equal((40, 140), (vm.WyrdstoneSaleValue, _session.Draft(DraftStage.AfterExploration).Treasury));
        Assert.Equal(140, _session.Draft(DraftStage.Final).Treasury);
        Assert.Equal(2, vm.WyrdstoneSaleTableRows.Single(r => r.ShardsLabel == "1").HighlightedBucketNumber);
    }

    /// <summary>Un Héros dévoré dans la Fosse, avant la vente : trois guerriers, 45 CO.</summary>
    [Fact]
    public void WyrdstoneSale_PitDeath_LeavesTheWarriorCount()
    {
        var devoured = Row(Hero(22, "Otto"));
        var vm = OpenSaleOfFour(Row(Hero(21, "Hans", isLeader: true)), devoured);

        devoured.IsKilledByExploration = true;

        Assert.Equal((45, 145), (vm.WyrdstoneSaleValue, _session.Draft(DraftStage.Final).Treasury));
    }

    /// <summary>Une figurine morte sur son jet de Blessure : trois guerriers, 45 CO.</summary>
    [Fact]
    public void WyrdstoneSale_InjuryDeath_LeavesTheWarriorCount()
    {
        var group = Henchmen();
        group.HeadCount = 2;
        var row = Row(group);
        var vm = OpenSaleOfFour(Row(Hero(21, "Hans", isLeader: true)), Row(Hero(22, "Otto")), row);

        row.OutOfActionCount = 1;
        row.FigureInjuryRolls.Single().ManualRoll = "1";

        Assert.Equal((45, 145), (vm.WyrdstoneSaleValue, _session.Draft(DraftStage.Final).Treasury));
    }

    /// <summary>Deux Héros, un groupe de deux figurines et un Franc-Tireur, qui vendent leur seule pierre.</summary>
    private ExplorationStepsViewModel OpenSaleOfFour(WarriorOutcomeRow first, WarriorOutcomeRow second, WarriorOutcomeRow? group = null)
    {
        _warband.WyrdstoneShards = 1;
        var henchmen = Henchmen();
        henchmen.HeadCount = 2;
        var vm = Open([first, second, group ?? Row(henchmen), Row(new Warrior { Id = 50, Name = "Grom", HiredSwordId = 4 })]);
        Sell(vm, 1);
        return vm;
    }

    private static readonly string[] SaleProperties =
    [
        nameof(ExplorationStepsViewModel.ShardsToSell), nameof(ExplorationStepsViewModel.MaxShardsToSell),
        nameof(ExplorationStepsViewModel.FoundThisGameWyrdstoneShards), nameof(ExplorationStepsViewModel.HasFoundThisGameWyrdstone),
        nameof(ExplorationStepsViewModel.FoundThisGameWyrdstoneDisplay), nameof(ExplorationStepsViewModel.HasWyrdstoneSale),
        nameof(ExplorationStepsViewModel.WyrdstoneSaleValue), nameof(ExplorationStepsViewModel.WyrdstoneSaleValueDisplay),
        nameof(ExplorationStepsViewModel.WyrdstoneSaleTableRows),
    ];

    /// <summary>La vue de la vente est mise en cache : elle se relit quand l'Exploration change, quand l'assistant signale un
    /// changement d'effectif ou de scénario, et quand le joueur change son choix, que le solde de la page suit.</summary>
    [Fact]
    public void WyrdstoneSale_ViewRefreshed_WhenStockOrChoiceChanges()
    {
        _warband.WyrdstoneShards = 2;
        var vm = Open(TwoHeroes());
        vm.PrepareRollStep();
        var session = new PropertyChangedLog(_session);

        var notified = Notifications(vm);
        Roll(vm, 6, 5);
        Assert.Empty(SaleProperties.Except(notified));

        notified.Clear();
        vm.RefreshWyrdstoneSale();
        Assert.Empty(SaleProperties.Except(notified));

        notified.Clear();
        session.Clear();
        vm.IncrementShardsToSellCommand.Execute(null);
        Assert.Empty(SaleProperties.Except(notified));
        Assert.True(vm.HasWyrdstoneSale);
        Assert.True(session.Raised(nameof(EndOfGameSession.Draft)));

        session.Clear();
        vm.DecrementShardsToSellCommand.Execute(null);
        Assert.Equal(0, vm.ShardsToSell);
        Assert.False(vm.HasWyrdstoneSale);
        Assert.True(session.Raised(nameof(EndOfGameSession.Draft)));

        // Sous zéro et au-delà du stock (2 + 2 pierres) : rien ne change.
        session.Clear();
        vm.DecrementShardsToSellCommand.Execute(null);
        Assert.Equal(0, vm.ShardsToSell);
        Assert.False(session.Raised(nameof(EndOfGameSession.Draft)));
        Sell(vm, 4);
        session.Clear();
        vm.IncrementShardsToSellCommand.Execute(null);
        Assert.Equal(4, vm.ShardsToSell);
        Assert.False(session.Raised(nameof(EndOfGameSession.Draft)));
    }

    [Fact]
    public void WyrdstoneSale_StockOrigins_Displayed()
    {
        _warband.WyrdstoneShards = 0;
        var empty = Open(TwoHeroes());
        Assert.False(empty.HasExistingWyrdstoneStock);
        Assert.False(empty.HasFoundThisGameWyrdstone);

        _warband.WyrdstoneShards = 4;
        var vm = Open(TwoHeroes());
        // Pierres du scénario, contribuées par le groupe Résultat.
        _session.Register(new DelegateDraftContributor(DraftStage.AfterInjuries, draft => draft.Wyrdstone += 3));
        vm.PrepareRollStep();
        Roll(vm, 6, 5);

        Assert.True(vm.HasExistingWyrdstoneStock);
        Assert.Equal(string.Format(Loc["EndOfGameWyrdstoneExistingStockFormat"], 4), vm.ExistingWyrdstoneStockDisplay);
        Assert.True(vm.HasFoundThisGameWyrdstone);
        Assert.Equal(string.Format(Loc["EndOfGameWyrdstoneFoundThisGameFormat"], 5), vm.FoundThisGameWyrdstoneDisplay);
        Assert.Equal(9, vm.MaxShardsToSell);
    }

    /// <summary>Jet refait après un Trésor caché : la dernière valeur annoncée à la vue ne compte plus les pierres de l'ancien
    /// résultat.</summary>
    [Fact]
    public void WyrdstoneSale_RerolledTreasure_LastNotifiedStockIsRight()
    {
        _roster.IsVictory = true;
        _warband.WyrdstoneShards = 0;
        var vm = Rolled(TwoHeroes(), new ExplorationResult
        {
            DiceCount = 3,
            Value = 4,
            Name = "Trésor caché",
            RollsIndependently = true,
            Outcomes = [new ExplorationOutcome { Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "D3" }],
        }, 4);
        vm.IndependentOutcomeEntries.Single().AmountRoll = "3";
        Assert.Equal(3 + 3, vm.MaxShardsToSell);
        var shown = -1;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.MaxShardsToSell)) shown = vm.MaxShardsToSell; };

        vm.ExplorationDice[0].ManualRoll = "1";

        Assert.Equal(2, shown);
    }
}

using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Groupe Récapitulatif : chaque section relit les décisions de son groupe, et la valeur projetée se lit sur le brouillon
/// final. La bande a Karl (chef, 8 XP), Otto (Héros) et trois Gardes (2 XP).</summary>
[Collection(AppTextCollection.Name)]
public class RecapStepsViewModelTests
{
    private const int FistfulRuleId = 900;

    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée", Cost = 10, Category = EquipmentCategory.MeleeWeapon };
    private static readonly EquipmentItem Charm = new() { Id = 2, Name = "Porte-bonheur", Cost = 35, Rarity = 6 };
    private static readonly EquipmentItem Tome = new() { Id = 5, Name = "Grimoire", OfficialId = OfficialIds.TomeOfMagicItem, Cost = 200, Rarity = 12 };
    private static readonly SpecialRule Gromril = new() { Id = 50, Name = "Gromril", CostMultiplier = 4, Abbreviation = "G" };
    private static readonly MagicSchool LesserMagic = new() { Id = 81, Name = "Magie Mineure", OfficialId = OfficialIds.LesserMagicSchool };
    private static readonly Spell Fire = new() { Id = 91, Name = "Feux d'U'Zhul", MagicSchoolId = 81, RollValue = 1, Difficulty = 7 };
    private static readonly WarriorArchetype Vampire = new() { Id = 11, Name = "Vampire", Cost = 110, IsHero = true, IsLeader = true, CanBeRehiredAfterDeath = true };
    private static readonly WarriorArchetype Champion = new() { Id = 10, Name = "Champion", Cost = 35, IsHero = true, MaxCount = 3 };
    private static readonly WarriorArchetype Guard = new() { Id = 20, Name = "Garde", Cost = 25 };
    private static readonly WarriorArchetype Zombie = new() { Id = 21, Name = "Zombie", OfficialId = "warrior.undead.zombie" };
    private static readonly HiredSword Ogre = new() { Id = 3, Name = "Ogre", HireCost = 80, Upkeep = 15 };
    private static readonly HiredSword Elf = new() { Id = 4, Name = "Rôdeur elfe", HireCost = 40, Upkeep = 20 };
    private static readonly DramatisPersona Johann = new() { Id = 30, Name = "Johann", HireCost = 70, Upkeep = 30 };
    private static readonly DramatisPersona Aenur = new()
    {
        Id = 31,
        Name = "Aenur",
        OfficialId = "dp.aenur",
        IsWanderer = true,
        SpecialRules = [new SpecialRule { Id = FistfulRuleId, Name = "Une Poignée d'Or" }],
    };

    private readonly Warband _warband = new() { Id = 7, WarbandArchetypeId = 3, Treasury = 500 };
    private readonly Warrior _karl = new() { Id = 1, Name = "Karl", IsHero = true, IsLeader = true, Experience = 8, Toughness = 3, WarriorArchetypeId = Champion.Id };
    private readonly Warrior _otto = new() { Id = 2, Name = "Otto", IsHero = true, Toughness = 3, Initiative = 3, WarriorArchetypeId = Champion.Id };
    private readonly Warrior _guards = new() { Id = 3, Name = "Gardes", HeadCount = 3, Experience = 2, WarriorArchetypeId = Guard.Id };
    private readonly List<Warrior> _warriors;
    private readonly List<ExplorationResult> _explorationResults = new();
    private readonly List<GameItemUse> _uses = new();
    private readonly FakeEndOfGameDialogs _dialogs = new();
    private readonly FakeRecruitmentRoster _recruitmentRoster = new();
    private readonly FakeTradingRoster _tradingRoster = new();
    private readonly IWarbandService _warbands;
    private readonly CallRecorder<IWarbandService> _warbandCalls;

    public RecapStepsViewModelTests()
    {
        _warriors = [_karl, _otto, _guards];
        (_warbands, _warbandCalls) = CallRecorder<IWarbandService>.Create();
    }

    /// <summary>Tous les groupes sur la même session, branchés comme dans l'assistant.</summary>
    private RecapStepsViewModel Open(params ReserveLine[] reserve)
    {
        var session = new EndOfGameSession(new WarbandSnapshot(_warband.Id, _warband.Treasury, 0, reserve)
        {
            Warriors = _warriors.Select(WarriorDraft.From).ToList(),
        });
        var engaged = _warriors.Where(w => w.Status == WarriorStatus.Active).ToList();
        var promotion = new PromotionContext(() => 2, [SkillCategory.Combat, SkillCategory.Shooting]);
        var rows = engaged.Select(w => new WarriorOutcomeRow(AppText.Instance, w, "Type", w.GainsExperience, promotion: promotion)).ToList();
        var connected = new FakeConnectedGame();
        var sequence = CallRecorder<IPostBattleSequenceService>.Create().Service;
        var rosterChanges = CallRecorder<IRosterChangeService>.Create().Service;

        var result = new ResultStepsViewModel(session, AppText.Instance, _dialogs, _warbands, sequence,
            CallRecorder<ISingleUseService>.Create().Service, connected);
        var advances = new AdvanceStepsViewModel(session, AppText.Instance, _dialogs, CallRecorder<IAdvancementService>.Create().Service, _warbands);
        var injuries = new InjuryStepsViewModel(session, AppText.Instance, _dialogs, CallRecorder<IInjuryService>.Create().Service, sequence, connected);
        var mercenaries = new MercenaryStepsViewModel(session, AppText.Instance, _dialogs, _warbands, sequence, connected);
        var exploration = new ExplorationStepsViewModel(session, AppText.Instance, _dialogs,
            CallRecorder<IExplorationRewardService>.Create().Service, sequence);
        var trading = new TradingStepsViewModel(session, AppText.Instance, _dialogs, CallRecorder<IPostBattleTradingService>.Create().Service,
            CallRecorder<ISpellLearningService>.Create().Service, rosterChanges);
        var recruitment = new RecruitmentStepsViewModel(session, AppText.Instance, _dialogs, rosterChanges,
            CallRecorder<ILeaderSuccessionService>.Create().Service, _warbands);

        IDraftContributor[] wizardOrder =
        [
            .. exploration.Contributors, .. mercenaries.Contributors, .. trading.Contributors, exploration.ReserveItemsContributor,
            .. result.Contributors, .. trading.ReserveContributors, recruitment.DismissalContributor, .. trading.EquipmentContributors,
            .. recruitment.Contributors,
        ];
        foreach (var contributor in wizardOrder) session.Register(contributor);

        injuries.Load(_warband, rows, new InjuryCatalog([], _ => Task.FromResult<IReadOnlyList<WarbandArchetype>>([]), null,
            IsUndeadWarband: false, IsPossessedWarband: false), new FakeInjuryRoster { SurvivingLeader = _karl, Henchmen = [_guards] });
        foreach (var contributor in injuries.Contributors) session.Register(contributor);
        advances.Load(_warband, rows, new AdvanceCatalog(promotion, new Dictionary<string, int>(), 0), new FakeAdvanceRoster());
        foreach (var contributor in advances.Contributors) session.Register(contributor);
        mercenaries.Load(_warband, new MercenaryCatalog([Ogre, Elf], [Johann, Aenur], FistfulRuleId, new Dictionary<int, List<EquipmentQuantityChip>>(), [Sword]),
            new FakeMercenaryRoster(engaged));
        _recruitmentRoster.ActiveWarriors.AddRange(engaged);
        if (_recruitmentRoster.LeaderDeadThisGame is null) _recruitmentRoster.SurvivingLeader ??= _karl;
        recruitment.Load(_warband, rows, new RecruitmentCatalog(new WarbandArchetype { Id = 3, Name = "Mercenaires", MaxWarriors = 15 }, [Vampire, Champion, Guard]),
            _recruitmentRoster, trading.RecruitedWith);
        var resultRoster = new FakeResultRoster();
        resultRoster.Warriors.AddRange(engaged);
        result.Load(_warband, new ResultCatalog([Sword, Charm], [], _uses), resultRoster);
        exploration.Load(_warband, rows, new ExplorationCatalog(_explorationResults, new Dictionary<string, EquipmentItem> { ["equipment.sword"] = Sword },
            new Dictionary<string, SpecialRule> { ["rule.gromril-weapon"] = Gromril }, new Dictionary<string, WarriorArchetype> { [Zombie.OfficialId!] = Zombie },
            new Dictionary<string, string>(), "warband.reiklanders", [Sword], (_, _) => Task.FromResult<WarriorArchetype?>(null)),
            new FakeExplorationRoster { SurvivingLeader = _karl, EligibleHiredSwords = { Elf } });
        trading.Load(_warband, rows, new TradingCatalog(3, [Sword, Charm, Tome], [])
        {
            GetSpellsAsync = () => Task.FromResult<IReadOnlyList<Spell>>([Fire]),
            GetMagicSchoolsAsync = () => Task.FromResult<IReadOnlyList<MagicSchool>>([LesserMagic]),
        }, _tradingRoster, recruitment);
        return new RecapStepsViewModel(session, AppText.Instance, _dialogs, _warbands,
            new EndOfGameGroups(result, injuries, advances, exploration, trading, mercenaries, recruitment));
    }

    private static WarriorOutcomeRow RowOf(RecapStepsViewModel vm, Warrior warrior) => vm.WarriorRows.Single(r => r.Warrior == warrior);

    private static List<string> Summaries(RecapStepsViewModel vm) => vm.WarriorRows.Select(r => r.SummaryText).ToList();

    /// <summary>Double 3 aux dés d'Exploration, qui déclenche ce résultat.</summary>
    private static void RollDoubleThree(RecapStepsViewModel vm)
    {
        vm.Exploration.PrepareRollStep();
        foreach (var die in vm.Exploration.ExplorationDice) die.ManualRoll = "3";
    }

    private void DoubleThreeGives(params ExplorationOutcome[] outcomes) =>
        _explorationResults.Add(new ExplorationResult { DiceCount = 2, Value = 3, Name = "Masures", Outcomes = outcomes.ToList() });

    // --- Valeur de la bande --------------------------------------------------------------------------------------------

    /// <summary>Karl 5 + 8, Otto 5, trois Gardes à 5 + 2 ; un Ogre du groupe des Grandes créatures 20 par figurine, un Franc-Tireur sa
    /// valeur et son XP, un personnage spécial son bonus seul, un Indisponible comme les autres ; ni le mort, ni le parti, ni celui passé
    /// à l'adversaire.</summary>
    [Fact]
    public void ProjectedRating_EqualsRatingOfFinalDraft()
    {
        _warriors.AddRange(
        [
            new Warrior { Id = 11, Name = "Minotaures", IsLargeCreature = true, HeadCount = 2, Experience = 3 },
            new Warrior { Id = 12, Name = "Grom", HiredSwordId = Ogre.Id, HiredSwordBaseRating = 25, Experience = 4, HiredSwordUpkeepPrepaid = true },
            new Warrior { Id = 13, Name = "Nicodemus", IsHero = true, DramatisPersonaRatingBonus = 85, Experience = 6 },
            new Warrior { Id = 14, Name = "Klaus", IsHero = true, Status = WarriorStatus.Sick, Experience = 1 },
            new Warrior { Id = 15, Name = "Mort", IsHero = true, Status = WarriorStatus.Dead, Experience = 50 },
            new Warrior { Id = 16, Name = "Parti", IsHero = true, Status = WarriorStatus.Retired, Experience = 50 },
            new Warrior { Id = 17, Name = "Passé à l'ennemi", IsHero = true, IsHostileThisBattle = true, Experience = 50 },
        ]);
        var vm = Open();

        // 13 + 5 + 21 + 46 + 29 + 85 + 6
        Assert.Equal(205, vm.ProjectedWarbandRating);
        Assert.Equal("Valeur de bande projetée : 205", vm.ProjectedWarbandRatingDisplay);
    }

    /// <summary>L'XP de la partie et un renvoi changent la valeur : +2 pour Otto, puis un Garde de moins.</summary>
    [Fact]
    public void ProjectedRating_FollowsTheDecisions()
    {
        var vm = Open();
        Assert.Equal(39, vm.ProjectedWarbandRating);

        RowOf(vm, _otto).ExperienceGainedText = "2";
        Assert.Equal(41, vm.ProjectedWarbandRating);

        RowOf(vm, _guards).DismissCount = 1;
        Assert.Equal(34, vm.ProjectedWarbandRating);
    }

    // --- Guerriers -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Recap_PromotedHasOwnLine()
    {
        var vm = Open();
        var guards = RowOf(vm, _guards);
        guards.ExperienceGainedText = "3";
        var promotion = guards.AdvanceRolls.First();
        promotion.ManualRoll = "10";
        promotion.PromotedWarriorName = "Hans";
        promotion.SelectedPromotionCategoryLabel1 = promotion.SkillCategoryOptions[0];
        promotion.SelectedPromotionCategoryLabel2 = promotion.SkillCategoryOptions[1];
        vm.Advances.SyncPromotedHeroRows();

        Assert.Equal(["Karl : aucun changement", "Otto : aucun changement", "Gardes : +3 PX, Hans promu Héros", "Hans : nouveau Héros"], Summaries(vm));
    }

    /// <summary>Otto rate le test du Puits ; l'assistant reporte l'issue sur sa ligne.</summary>
    [Fact]
    public void Recap_FailedWell_ShowsUnavailable()
    {
        _explorationResults.Add(new ExplorationResult
        {
            DiceCount = 2,
            Value = 3,
            Name = "Puits",
            StatTestField = ExplorationStatField.Toughness,
            Outcomes =
            [
                new ExplorationOutcome { StatTestPass = true, Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "1" },
                new ExplorationOutcome { StatTestPass = false, Kind = ExplorationOutcomeKind.None, CausesSickness = true },
            ],
        });
        var vm = Open();
        RollDoubleThree(vm);
        var otto = RowOf(vm, _otto);
        vm.Exploration.SelectedStatTestHeroOption = vm.Exploration.StatTestHeroOptions.Single(o => o.Hero == otto);
        vm.Exploration.StatTestRoll = "6";
        foreach (var row in vm.WarriorRows) row.IsSickenedByExploration = ReferenceEquals(row, vm.Exploration.StatTestSickHero);

        Assert.Equal(["Karl : aucun changement", "Otto : Indisponible", "Gardes : aucun changement"], Summaries(vm));
    }

    // --- Sections ------------------------------------------------------------------------------------------------------

    [Fact]
    public void NothingDecided_OnlyTheVeteransLine()
    {
        var vm = Open();
        vm.Recruitment.VeteranExperienceRoll = "7";

        Assert.Equal("Jet : 7 PX", vm.AvailableVeteransRecapDisplay);
        Assert.Equal(Enumerable.Repeat(false, 9),
        [
            vm.HasExplorationLootRecap, vm.HasRareItemsRecap, vm.HasDramatisPersonaeRecap, vm.HasPairEngagementRecap, vm.HasHiredSwordsRecap,
            vm.HasRosterChangesRecap, vm.HasDismissedWarriorsRecap, vm.HasEquipmentTradingRecap, vm.HasRecruitmentRecap,
        ]);
    }

    /// <summary>Deux dés à 3 : deux éclats au barème.</summary>
    [Fact]
    public void ExplorationLoot_WyrdstoneGoldAndItems()
    {
        DoubleThreeGives(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "D6" });
        var vm = Open();
        RollDoubleThree(vm);
        vm.Exploration.ExplorationGoldAmount = "5";

        Assert.True(vm.HasExplorationLootRecap);
        Assert.Equal(["Pierre magique : 2 éclat(s)", "Or : 5 CO"], vm.ExplorationLootRecapLines);
    }

    /// <summary>Nom, matériau et quantité jetée.</summary>
    [Fact]
    public void ExplorationLoot_FoundItem()
    {
        DoubleThreeGives(new ExplorationOutcome
        {
            Kind = ExplorationOutcomeKind.Item,
            EquipmentItemOfficialId = "equipment.sword",
            MaterialRuleOfficialId = "rule.gromril-weapon",
            ItemQuantityFormula = "D3",
        });
        var vm = Open();
        RollDoubleThree(vm);
        vm.Exploration.ExplorationItemQuantity = "2";

        Assert.Equal(["Pierre magique : 2 éclat(s)", "Épée (G) ×2"], vm.ExplorationLootRecapLines);
    }

    [Fact]
    public void RareItems_BoughtItemAndFoundCharacter()
    {
        var vm = Open();
        var (karl, otto) = (vm.Trading.RareItemSearchEntries[0], vm.Trading.RareItemSearchEntries[1]);
        karl.SelectedItem = Charm;
        karl.Roll = "12";
        otto.SetSearchModeCommand.Execute(true);
        otto.SelectedCharacter = Johann;
        otto.CharacterRoll = "1";

        Assert.True(vm.HasRareItemsRecap);
        Assert.Equal(["Karl a acheté : Porte-bonheur (35 CO)", "Otto a trouvé : Johann"], vm.RareItemsRecapLines);
    }

    [Theory]
    [InlineData(1, "Johann : payé (30)")]
    [InlineData(2, "Johann : renvoyé")]
    public void DramatisPersonae_UpkeepDecision(int choice, string line)
    {
        _warriors.Add(new Warrior { Id = 11, Name = "Johann", IsHero = true, DramatisPersonaId = Johann.Id });
        var vm = Open();
        var entry = vm.Mercenaries.LivingDramatisPersonaUpkeepEntries.Single();
        Assert.False(vm.HasDramatisPersonaeRecap);

        entry.SelectedChoiceLabel = entry.ChoiceLabels[choice];

        Assert.True(vm.HasDramatisPersonaeRecap);
        Assert.Equal([line], vm.DramatisPersonaeRecapLines);
    }

    /// <summary>40 CO se paient ; 900 CO, sans réserve à céder, se règlent en duel, perdu par défaut.</summary>
    [Theory]
    [InlineData("40", "Aenur : corruption de 40 CO")]
    [InlineData("900", "Aenur : duel - Mort")]
    public void PairEngagement_OneLinePerSettledCard(string amount, string line)
    {
        var vm = Open();
        var aenur = vm.Mercenaries.ActiveFistfulOfCrownsEntries.Single();
        aenur.WantsToRecordCorruption = true;
        aenur.CorruptionAmount = amount;

        Assert.True(vm.HasPairEngagementRecap);
        Assert.Equal([line], vm.PairEngagementRecapLines);
    }

    [Fact]
    public void PairEngagement_DuelWon()
    {
        var vm = Open();
        var aenur = vm.Mercenaries.ActiveFistfulOfCrownsEntries.Single();
        aenur.WantsToRecordCorruption = true;
        aenur.CorruptionAmount = "900";
        aenur.WonDuel = true;

        Assert.Equal(["Aenur : duel - Le meneur a gagné le duel"], vm.PairEngagementRecapLines);
    }

    /// <summary>Le personnage est dans la bande : elle paie pour le garder.</summary>
    [Fact]
    public void PairEngagement_Retention()
    {
        _warriors.Add(new Warrior { Id = 11, Name = "Aenur", IsHero = true, DramatisPersonaId = Aenur.Id });
        var vm = Open();

        vm.Mercenaries.ActiveFistfulOfCrownsEntries.Single().RetentionAmount = "40";

        Assert.Equal(["Aenur : rétention de 40 CO"], vm.PairEngagementRecapLines);
    }

    [Fact]
    public void HiredSwords_UpkeepsThenHiredThenFree()
    {
        _warriors.AddRange(
        [
            new Warrior { Id = 11, Name = "Grom", HiredSwordId = Ogre.Id },
            new Warrior { Id = 12, Name = "Brok", HiredSwordId = Ogre.Id },
            new Warrior { Id = 13, Name = "Durgan", HiredSwordId = Ogre.Id, HiredSwordUpkeepPrepaid = true },
        ]);
        DoubleThreeGives(new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsFreeHiredSword = true });
        var vm = Open();
        var upkeeps = vm.Mercenaries.LivingHiredSwordUpkeepEntries.ToList();
        upkeeps[0].SelectedChoiceLabel = upkeeps[0].ChoiceLabels[1];
        upkeeps[1].SelectedChoiceLabel = upkeeps[1].ChoiceLabels[2];
        vm.Mercenaries.SelectedNewHiredSword = Ogre;
        RollDoubleThree(vm);
        vm.Exploration.SelectedFreeHiredSword = Elf;

        Assert.True(vm.HasHiredSwordsRecap);
        Assert.Equal(["Grom : payé (15)", "Brok : renvoyé", "Durgan : solde déjà réglée", "Engagé : Ogre (80 CO)", "Rôdeur elfe : offert pour la prochaine bataille"],
            vm.HiredSwordsRecapLines);
    }

    [Fact]
    public void RosterChanges_DepartingWandererAndConsumedItem()
    {
        _warriors.Add(new Warrior { Id = 11, Name = "Aenur", IsHero = true, DramatisPersonaId = Aenur.Id });
        _uses.Add(new GameItemUse { WarriorId = _karl.Id, EquipmentItemId = Charm.Id });
        var vm = Open();

        Assert.True(vm.HasRosterChangesRecap);
        Assert.Equal(["Aenur quitte la bande (Vagabond) - une nouvelle recherche sera nécessaire pour la prochaine bataille.", "Porte-bonheur · Karl : consommé."],
            vm.RosterChangesRecapLines);
    }

    /// <summary>Corrompu par l'adversaire : il repart, mais l'Historique dit qu'il a combattu contre la bande.</summary>
    [Fact]
    public void RosterChanges_CorruptedWanderer()
    {
        _warriors.Add(new Warrior { Id = 11, Name = "Aenur", IsHero = true, DramatisPersonaId = Aenur.Id, IsHostileThisBattle = true });
        var vm = Open();

        Assert.Equal(["Aenur a combattu pour l'adversaire cette bataille (corrompu·e via Une Poignée d'Or) - une nouvelle recherche sera nécessaire pour la prochaine bataille."],
            vm.RosterChangesRecapLines);
    }

    /// <summary>Otto lit le Grimoire acheté : un sort de sa liste, la Magie Mineure ici, ou celui que Savoir Arcanique lui ouvre.</summary>
    [Theory]
    [InlineData(false, "Otto apprend Feux d'U'Zhul grâce au Grimoire.")]
    [InlineData(true, "Otto apprend la Magie Mineure grâce au Grimoire, et le sort Feux d'U'Zhul.")]
    public async Task RosterChanges_TomeSpell(bool arcaneLore, string line)
    {
        if (arcaneLore) _otto.Skills.Add(new WarriorSkill { Item = new Skill { Id = 73, Name = "Savoir Arcanique", OfficialId = OfficialIds.ArcaneLoreSkill } });
        _tradingRoster.LivingWarriors.Add(new TradingWarrior(_otto, "Type", arcaneLore ? [] : [LesserMagic]));
        var vm = Open();
        await BuyTomeAsync(vm);
        Assert.False(vm.HasRosterChangesRecap);

        vm.Trading.TomeEntries.Single().Roll = "1";

        Assert.Equal([line], vm.RosterChangesRecapLines);
    }

    /// <summary>Sort déjà connu : sa difficulté baisse, il n'est pas « appris » (même phrase que l'Historique).</summary>
    [Fact]
    public async Task RosterChanges_TomeKnownSpell_LowersItsDifficulty()
    {
        _otto.Spells.Add(new WarriorSpell { Item = Fire });
        _tradingRoster.LivingWarriors.Add(new TradingWarrior(_otto, "Type", [LesserMagic]));
        var vm = Open();
        await BuyTomeAsync(vm);

        vm.Trading.TomeEntries.Single().Roll = "1";

        Assert.Equal(["Le Grimoire fait baisser de 1 la difficulté de Feux d'U'Zhul pour Otto."], vm.RosterChangesRecapLines);
    }

    /// <summary>Deux Grimoires donnent le même sort au même guerrier : le premier l'apprend, le second en baisse la difficulté.</summary>
    [Fact]
    public async Task RosterChanges_TwoTomesSameSpell_SecondLowersItsDifficulty()
    {
        _tradingRoster.LivingWarriors.Add(new TradingWarrior(_otto, "Type", [LesserMagic]));
        var vm = Open();
        await BuyTomeAsync(vm);
        await BuyTomeAsync(vm, search: 1);

        foreach (var entry in vm.Trading.TomeEntries) entry.Roll = "1";

        Assert.Equal(["Otto apprend Feux d'U'Zhul grâce au Grimoire.", "Le Grimoire fait baisser de 1 la difficulté de Feux d'U'Zhul pour Otto."],
            vm.RosterChangesRecapLines);
    }

    [Fact]
    public async Task RosterChanges_TomeNobodyCanRead()
    {
        _tradingRoster.LivingWarriors.Add(new TradingWarrior(_otto, "Type", []));
        var vm = Open();
        await BuyTomeAsync(vm);

        Assert.Equal(["Personne ne peut utiliser le Grimoire : il rejoint la réserve sans effet."], vm.RosterChangesRecapLines);
    }

    private static async Task BuyTomeAsync(RecapStepsViewModel vm, int search = 0)
    {
        var entry = vm.Trading.RareItemSearchEntries[search];
        entry.SelectedItem = Tome;
        entry.Roll = "12";
        await vm.Trading.BuildTomeEntriesAsync();
    }

    [Fact]
    public void RosterChanges_NewLeader()
    {
        var vm = OpenWithDeadLeader();

        Assert.Equal(["Otto prend la tête de la bande."], vm.RosterChangesRecapLines);
    }

    /// <summary>Plus aucun Héros vivant : le joueur archive la bande.</summary>
    [Fact]
    public void RosterChanges_ArchivedWarband()
    {
        _warriors.Remove(_otto);
        var vm = OpenWithDeadLeader();
        Assert.False(vm.HasRosterChangesRecap);

        vm.Recruitment.ToggleArchiveWarbandCommand.Execute(null);

        Assert.Equal(["La bande est archivée."], vm.RosterChangesRecapLines);
    }

    private RecapStepsViewModel OpenWithDeadLeader()
    {
        _recruitmentRoster.LeaderDeadThisGame = _karl;
        var vm = Open();
        RowOf(vm, _karl).IsKilledInDuel = true;
        vm.Recruitment.BuildLeaderCandidates();
        return vm;
    }

    /// <summary>Un Vampire racheté reprend la tête à Karl.</summary>
    [Fact]
    public void RosterChanges_RehiredLeader()
    {
        var vm = Open();

        vm.Recruitment.IncrementRecruitCommand.Execute(vm.Recruitment.HeroRecruitRows.Single(r => r.Archetype == Vampire));

        Assert.Equal(["Le Vampire reprend la tête de la bande : Karl perd la règle Chef."], vm.RosterChangesRecapLines);
    }

    [Theory]
    [InlineData(1, "Gardes : 1 sur 3")]
    [InlineData(3, "Gardes : tout le groupe (3)")]
    public void Dismissed_HeroThenGroup(int guards, string line)
    {
        var vm = Open();
        RowOf(vm, _otto).IsDismissed = true;
        RowOf(vm, _guards).DismissCount = guards;

        Assert.True(vm.HasDismissedWarriorsRecap);
        Assert.Equal(["Otto", line], vm.DismissedWarriorsRecapLines);
    }

    [Fact]
    public async Task EquipmentTrading_PurchasesThenSales()
    {
        var vm = Open(new ReserveLine(Charm, null, 2, ReserveLineOrigin.PreExisting, sourceId: 11));
        _dialogs.PickedEquipment = () => [Sword];
        await vm.Trading.AddReserveEquipmentCommand.ExecuteAsync(null);
        _dialogs.Sell = lines => lines.Single(l => l.Name == "Porte-bonheur").SelectedQuantity = 2;
        await vm.Trading.AddSaleEquipmentCommand.ExecuteAsync(null);

        Assert.True(vm.HasEquipmentTradingRecap);
        Assert.Equal(["Épée"], vm.EquipmentTradingPurchasedRecapLines);
        Assert.Equal(["Porte-bonheur × 2"], vm.EquipmentTradingSoldRecapLines);
    }

    [Fact]
    public async Task EquipmentTrading_SaleAlone_ShowsTheSection()
    {
        var vm = Open(new ReserveLine(Charm, null, 2, ReserveLineOrigin.PreExisting, sourceId: 11));
        _dialogs.Sell = lines => lines.Single().SelectedQuantity = 1;
        await vm.Trading.AddSaleEquipmentCommand.ExecuteAsync(null);

        Assert.True(vm.HasEquipmentTradingRecap);
        Assert.Empty(vm.EquipmentTradingPurchasedRecapLines);
    }

    /// <summary>Une seule sorte de recrue suffit à montrer la section.</summary>
    [Theory]
    [InlineData("hero")]
    [InlineData("group")]
    [InlineData("top-up")]
    public void Recruitment_OneKindAlone_ShowsTheSection(string kind)
    {
        var vm = Open();
        vm.Recruitment.VeteranExperienceRoll = "9";
        Assert.False(vm.HasRecruitmentRecap);

        if (kind == "hero") vm.Recruitment.IncrementRecruitCommand.Execute(vm.Recruitment.HeroRecruitRows.Single(r => r.Archetype == Champion));
        else if (kind == "group") vm.Recruitment.IncrementHenchmanGroupCommand.Execute(vm.Recruitment.HenchmanRecruitRows.Single());
        else vm.Recruitment.IncrementHenchmanTopUpCommand.Execute(vm.Recruitment.ExistingHenchmanTopUps.Single());

        Assert.True(vm.HasRecruitmentRecap);
    }

    [Fact]
    public void Recruitment_HeroesGroupsTopUpsAndExplorationRecruits()
    {
        DoubleThreeGives(new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsFreeHenchmanArchetypeOfficialId = Zombie.OfficialId });
        var vm = Open();
        vm.Recruitment.VeteranExperienceRoll = "9";
        vm.Recruitment.IncrementHenchmanTopUpCommand.Execute(vm.Recruitment.ExistingHenchmanTopUps.Single());
        vm.Recruitment.IncrementRecruitCommand.Execute(vm.Recruitment.HeroRecruitRows.Single(r => r.Archetype == Champion));
        var guard = vm.Recruitment.HenchmanRecruitRows.Single();
        for (var i = 0; i < 2; i++) vm.Recruitment.IncrementHenchmanGroupCommand.Execute(guard);
        guard.HenchmanGroupDrafts.Single().Name = "Recrues";
        RollDoubleThree(vm);
        vm.Exploration.ExplorationItemQuantity = "2";

        Assert.True(vm.HasRecruitmentRecap);
        Assert.Equal(["Champion"], vm.RecruitedHeroesRecapLines);
        Assert.Equal(["Recrues ×2"], vm.RecruitedHenchmenRecapLines);
        Assert.Equal(["Gardes : +1"], vm.VeteranTopUpsRecapLines);
        Assert.Equal(["Zombie ×2 (Exploration)"], vm.ExplorationJoinRecapLines);
    }

    // --- Rafraîchissement et Historique -----------------------------------------------------------------------------------

    /// <summary>La vue est gardée en mémoire : à l'arrivée sur l'étape, toutes ses liaisons et chaque ligne de guerrier sont relues.</summary>
    [Fact]
    public void Refresh_RereadsEverySectionAndWarriorLine()
    {
        var vm = Open();
        var recap = new PropertyChangedLog(vm);
        var lines = vm.WarriorRows.Select(r => new PropertyChangedLog(r)).ToList();

        vm.Refresh();

        string[] shown =
        [
            nameof(vm.WarriorRows), nameof(vm.ProjectedWarbandRatingDisplay), nameof(vm.AvailableVeteransRecapDisplay),
            nameof(vm.HasExplorationLootRecap), nameof(vm.ExplorationLootRecapLines), nameof(vm.ExplorationJoinRecapLines),
            nameof(vm.HasRareItemsRecap), nameof(vm.RareItemsRecapLines),
            nameof(vm.HasDramatisPersonaeRecap), nameof(vm.DramatisPersonaeRecapLines),
            nameof(vm.HasPairEngagementRecap), nameof(vm.PairEngagementRecapLines),
            nameof(vm.HasHiredSwordsRecap), nameof(vm.HiredSwordsRecapLines),
            nameof(vm.HasRosterChangesRecap), nameof(vm.RosterChangesRecapLines),
            nameof(vm.HasDismissedWarriorsRecap), nameof(vm.DismissedWarriorsRecapLines),
            nameof(vm.HasEquipmentTradingRecap), nameof(vm.EquipmentTradingPurchasedRecapLines), nameof(vm.EquipmentTradingSoldRecapLines),
            nameof(vm.HasRecruitmentRecap), nameof(vm.RecruitedHeroesRecapLines), nameof(vm.RecruitedHenchmenRecapLines), nameof(vm.VeteranTopUpsRecapLines),
            // Groupes dont la vue lit une propriété à travers le récapitulatif.
            nameof(vm.Result), nameof(vm.Injuries), nameof(vm.Exploration), nameof(vm.Trading), nameof(vm.Recruitment),
        ];
        Assert.All(shown, name => Assert.True(recap.Raised(name), name));
        Assert.Equal(3, lines.Count);
        Assert.All(lines, line => Assert.True(line.Raised(nameof(WarriorOutcomeRow.SummaryText))));
    }

    [Fact]
    public async Task History_LastStep_JoinsEverySentence()
    {
        var vm = Open();
        var context = new SaveContext { Language = "fr", FinalDraft = vm.Session.Draft(DraftStage.Final) };
        context.Sentences.AddRange(["Karl gagne 1 PX", "Otto est renvoyé."]);

        var step = Assert.Single(vm.SaveSteps);
        await step.RunAsync(context);

        Assert.Equal(SaveStepName.History, step.Name);
        var call = Assert.Single(_warbandCalls.Calls);
        Assert.Equal((nameof(IWarbandService.AddHistoryEntryAsync), 7, "Karl gagne 1 PX. Otto est renvoyé."), (call.Method, call.Args[0], call.Args[1]));
    }
}

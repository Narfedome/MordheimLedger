using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

[Collection(AppTextCollection.Name)]
public class ResultStepsViewModelTests
{
    private static readonly SpecialRule Gromril = new() { Id = 50, Name = "Arme en Gromril", CostMultiplier = 3, Abbreviation = "G" };
    private static readonly SpecialRule Stupidity = new() { Id = 60, Name = "Stupidité", OfficialId = "rule.stupidity" };
    private static readonly SpecialRule HomeMadeRule = new() { Id = 61, Name = "Règle maison" };
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée", Cost = 10, Category = EquipmentCategory.MeleeWeapon };
    private static readonly EquipmentItem Rope = new() { Id = 2, Name = "Corde", Cost = 5, Category = EquipmentCategory.MiscellaneousEquipment };
    private static readonly EquipmentItem Herbs = new()
    {
        Id = 3,
        Name = "Herbes curatives",
        SingleUse = new SingleUseProfile { Timing = SingleUseTiming.DuringBattle },
    };
    private static readonly EquipmentItem Mandrake = new()
    {
        Id = 4,
        Name = "Racine de Mandragore",
        SingleUse = new SingleUseProfile
        {
            Timing = SingleUseTiming.BeforeBattle,
            AfterBattleDiceCount = 1,
            AfterBattleDiceSides = 6,
            AfterBattle =
            [
                new AfterBattleOutcome { Min = 1, Max = 2, Kind = AfterBattleOutcomeKind.GainSpecialRule, SpecialRuleId = "rule.stupidity" },
                new AfterBattleOutcome { Min = 3, Max = 4, Kind = AfterBattleOutcomeKind.GainSpecialRule, SpecialRuleLocalId = HomeMadeRule.Id },
            ],
        },
    };
    private static readonly EquipmentItem SilkClothes = new() { Id = 5, Name = "Habits de soie", LostAfterOutOfActionOn = 3, LostAfterOutOfActionLeaderOnly = true };
    private static readonly EquipmentItem Dagger = new() { Id = 6, Name = "Dague", Cost = 2, Category = EquipmentCategory.MeleeWeapon, IsFreeDagger = true };
    private static readonly SpecialRule Blessing = new() { Id = 51, Name = "Arme bénie", OfficialId = OfficialIds.BlessedWeaponRule, CostMultiplier = 1 };

    /// <summary>Table 2D6 : 2-3 dépendance, 4-5 Force +1, 6 caractéristique sans champ, 8 Force hors bornes, 11 règle locale absente du
    /// catalogue, 12 règle officielle absente du catalogue ; 7, 9 et 10 sans conséquence.</summary>
    private static readonly EquipmentItem Shadow = new()
    {
        Id = 8,
        Name = "Ombre Cramoisie",
        SingleUse = new SingleUseProfile
        {
            Timing = SingleUseTiming.BeforeBattle,
            AfterBattleDiceCount = 2,
            AfterBattleDiceSides = 6,
            AfterBattle =
            [
                new AfterBattleOutcome { Min = 2, Max = 3, Kind = AfterBattleOutcomeKind.Addiction },
                new AfterBattleOutcome { Min = 4, Max = 5, Kind = AfterBattleOutcomeKind.CharacteristicChange, Field = CharacteristicField.Strength, Delta = 1 },
                new AfterBattleOutcome { Min = 6, Max = 6, Kind = AfterBattleOutcomeKind.CharacteristicChange },
                new AfterBattleOutcome
                {
                    Min = 8, Max = 8, Kind = AfterBattleOutcomeKind.CharacteristicChange, Field = CharacteristicField.Strength, Delta = 2_000_000_000,
                },
                new AfterBattleOutcome { Min = 11, Max = 11, Kind = AfterBattleOutcomeKind.GainSpecialRule, SpecialRuleLocalId = 999 },
                new AfterBattleOutcome { Min = 12, Max = 12, Kind = AfterBattleOutcomeKind.GainSpecialRule, SpecialRuleId = "rule.unknown" },
            ],
        },
    };

    private readonly Warband _warband = new() { Id = 7, WarbandArchetypeId = 12, Treasury = 100, GameInProgress = true };
    private readonly FakeEndOfGameDialogs _dialogs = new();
    private readonly FakeConnectedGame _connected = new();
    private readonly FakeResultRoster _roster = new();
    private readonly IPostBattleSequenceService _sequence;
    private readonly CallRecorder<IPostBattleSequenceService> _sequenceCalls;
    private readonly ISingleUseService _singleUse;
    private readonly CallRecorder<ISingleUseService> _singleUseCalls;
    private readonly IWarbandService _warbands;
    private readonly CallRecorder<IWarbandService> _warbandCalls;
    private readonly List<GameItemUse> _uses = new();
    private EndOfGameSession _session = null!;

    public ResultStepsViewModelTests()
    {
        (_sequence, _sequenceCalls) = CallRecorder<IPostBattleSequenceService>.Create();
        (_singleUse, _singleUseCalls) = CallRecorder<ISingleUseService>.Create();
        (_warbands, _warbandCalls) = CallRecorder<IWarbandService>.Create();
    }

    private ResultStepsViewModel Create(int treasury = 100, int wyrdstone = 0, params ReserveLine[] reserve)
    {
        _session = new EndOfGameSession(new WarbandSnapshot(_warband.Id, treasury, wyrdstone, reserve)
        { Warriors = _roster.Warriors.Select(WarriorDraft.From).ToList() });
        var vm = new ResultStepsViewModel(_session, AppText.Instance, _dialogs, _warbands, _sequence, _singleUse, _connected);
        foreach (var contributor in vm.Contributors) _session.Register(contributor);
        return vm;
    }

    private ResultStepsViewModel Open(int treasury = 100, int wyrdstone = 0, params ReserveLine[] reserve)
    {
        var vm = Create(treasury, wyrdstone, reserve);
        vm.Load(_warband, new ResultCatalog([Sword, Rope, Herbs, Mandrake, SilkClothes, Dagger, Shadow], [Gromril, Stupidity, HomeMadeRule, Blessing], _uses),
            _roster);
        return vm;
    }

    private static string Text(string key, params object[] args) => string.Format(AppText.Instance[key], args);

    private async Task<SaveContext> SaveAsync(ResultStepsViewModel vm, SaveStepName name, string language = "fr")
    {
        var context = new SaveContext { Language = language, FinalDraft = _session.Draft(DraftStage.Final) };
        await vm.SaveSteps.Single(s => s.Name == name).RunAsync(context);
        return context;
    }

    // --- Résultat ---------------------------------------------------------------------------------------------------

    [Fact]
    public void DefaultResult_IsSetBeforeFirstBinding()
    {
        var vm = Create();

        Assert.Equal([Text("EndOfGameResultVictory"), Text("EndOfGameResultDefeat"), Text("EndOfGameResultDraw")], vm.ResultOptions);
        Assert.Equal(vm.ResultOptions[0], vm.SelectedResult);
        Assert.True(vm.IsVictory);
    }

    [Fact]
    public void SelectedResult_IgnoresValuesOutsideOptions()
    {
        var vm = Create();
        vm.SelectedResult = vm.ResultOptions[1];

        vm.SelectedResult = null!;
        vm.SelectedResult = string.Empty;

        Assert.Equal(vm.ResultOptions[1], vm.SelectedResult);
        Assert.False(vm.IsVictory);
    }

    [Fact]
    public void SelectedResult_NotifiesVictory()
    {
        var vm = Create();
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.SelectedResult = vm.ResultOptions[2];

        Assert.Contains(nameof(ResultStepsViewModel.SelectedResult), raised);
        Assert.Contains(nameof(ResultStepsViewModel.IsVictory), raised);
    }

    [Fact]
    public void ResultHistorySentence_FrenchAndEnglish()
    {
        var text = AppText.Instance;
        var previous = text.Language;
        try
        {
            text.Language = "fr";
            var vm = Create();
            Assert.Equal("Bataille : Victoire.", vm.ResultHistorySentence());

            vm.SelectedResult = vm.ResultOptions[1];
            Assert.Equal("Bataille : Défaite.", vm.ResultHistorySentence());

            vm.ScenarioName = "  Chasse au trésor ";
            Assert.Equal("Bataille (Chasse au trésor) : Défaite.", vm.ResultHistorySentence());

            // Langue changée pendant la Fin de partie : l'Historique est écrit dans la langue courante, résultat compris.
            text.Language = "en";
            Assert.Equal("Battle (Chasse au trésor): Defeat.", vm.ResultHistorySentence());

            vm.ScenarioName = " ";
            Assert.Equal("Battle: Defeat.", vm.ResultHistorySentence());
        }
        finally
        {
            text.Language = previous;
        }
    }

    // --- Vainqueur de la partie connectée --------------------------------------------------------------------------

    private void StartConnectedGame()
    {
        _connected.IsActive = true;
        _connected.LocalPlayerId = "me";
        _connected.Players = [new ConnectedPlayer("me", "Cyril", "Reiklandais"), new ConnectedPlayer("marc", "Marc", "Skavens")];
    }

    [Fact]
    public void NotConnected_NoWinnerOptions()
    {
        var vm = Open();

        Assert.False(vm.IsConnectedGame);
        Assert.Empty(vm.WinnerOptions);
    }

    [Fact]
    public void Connected_WinnerOptions_PlayersThenDraw()
    {
        StartConnectedGame();

        var vm = Open();

        Assert.True(vm.IsConnectedGame);
        Assert.Equal(
            [(Text("ConnectedWinnerYou", "Reiklandais"), "me"), (Text("ConnectedWinnerPlayer", "Marc", "Skavens"), "marc"), (Text("EndOfGameResultDraw"), null)],
            vm.WinnerOptions.Select(o => (o.Label, o.PlayerId)));
    }

    [Fact]
    public void Connected_WinnerContradicted_AmberMessage_UntilResultsAgree()
    {
        StartConnectedGame();
        var vm = Open();
        vm.SelectedWinner = vm.WinnerOptions[0];

        _connected.ResultChoices["me"] = "me";
        _connected.ResultChoices["marc"] = "marc";
        _connected.RaiseChanged();

        Assert.Equal(Text("ConnectedResultDisagreeSelf", "Marc"), vm.ResultDisagreementText);

        vm.SelectedResult = vm.ResultOptions[1];

        Assert.Equal(string.Empty, vm.ResultDisagreementText);
    }

    [Fact]
    public void NotConnected_NoDisagreement()
    {
        _connected.ResultChoices["marc"] = "marc";
        var vm = Open();

        vm.SelectedResult = vm.ResultOptions[0];

        Assert.Equal(string.Empty, vm.ResultDisagreementText);
    }

    [Fact]
    public void Connected_SharedResult_PrefillsUntilTouched()
    {
        StartConnectedGame();
        var vm = Open();
        Assert.Null(vm.SelectedWinner);

        // Reçu pendant que l'étape Résultat n'est pas affichée : appliqué tout de suite.
        _connected.SharedResult = new GameResult("marc", "marc");
        _connected.RaiseChanged();

        Assert.Equal("marc", vm.SelectedWinner?.PlayerId);
        Assert.True(vm.WinnerOptions[1].IsSelected);
        Assert.Equal(vm.ResultOptions[1], vm.SelectedResult);
        Assert.Equal(Text("ConnectedResultChosenBy", "Marc", vm.ResultOptions[1]), vm.ResultChosenByText);

        vm.SelectedWinner = vm.WinnerOptions[0];
        _connected.SharedResult = new GameResult(null, "marc");
        _connected.RaiseChanged();

        Assert.Equal("me", vm.SelectedWinner?.PlayerId);
        Assert.Equal([true, false, false], vm.WinnerOptions.Select(o => o.IsSelected));
        Assert.Equal(vm.ResultOptions[0], vm.SelectedResult);
        Assert.Equal(string.Empty, vm.ResultChosenByText);
        Assert.Equal(["me"], _connected.Proposed);
    }

    [Fact]
    public void Connected_SharedResultKnownAtOpening_Prefills()
    {
        StartConnectedGame();
        _connected.SharedResult = new GameResult(null, "me");

        var vm = Open();

        Assert.Null(vm.SelectedWinner?.PlayerId);
        Assert.Same(vm.WinnerOptions[2], vm.SelectedWinner);
        Assert.Equal(vm.ResultOptions[2], vm.SelectedResult);
        Assert.Equal(string.Empty, vm.ResultChosenByText);
    }

    /// <summary>Appli relancée après avoir déclaré Marc vainqueur : le résultat ne revient pas à « Victoire », et un choix
    /// d'un autre joueur ne l'écrase pas (recette du 2026-12-28).</summary>
    [Theory]
    [InlineData("marc", 1)]
    [InlineData(null, 2)]
    [InlineData("me", 0)]
    public void Connected_MyResultKnownAtOpening_IsRestored(string? myWinner, int expected)
    {
        StartConnectedGame();
        _connected.SharedResult = new GameResult("me", "marc");
        _connected.ResultChoices["me"] = myWinner;
        _connected.ResultChoices["marc"] = "me";

        var vm = Open();

        Assert.Equal(vm.ResultOptions[expected], vm.SelectedResult);
        Assert.Equal(myWinner, vm.SelectedWinner!.PlayerId);
        Assert.Equal(string.Empty, vm.ResultChosenByText);
        Assert.Equal(expected == 0, vm.ResultDisagreementText.Length == 0);
    }

    [Fact]
    public void Connected_SharedResultForUnknownPlayer_Ignored()
    {
        StartConnectedGame();
        var vm = Open();

        _connected.SharedResult = new GameResult("ghost", "marc");
        _connected.RaiseChanged();

        Assert.Null(vm.SelectedWinner);
        Assert.Equal(vm.ResultOptions[0], vm.SelectedResult);
    }

    [Fact]
    public void Connected_SelectingSameWinnerTwice_ProposesOnce()
    {
        StartConnectedGame();
        var vm = Open();

        vm.SelectWinnerCommand.Execute(vm.WinnerOptions[1]);
        vm.SelectWinnerCommand.Execute(vm.WinnerOptions[1]);
        vm.SelectedWinner = null;

        Assert.Equal(["marc"], _connected.Proposed);
        Assert.Same(vm.WinnerOptions[1], vm.SelectedWinner);
        Assert.Equal(vm.ResultOptions[1], vm.SelectedResult);
    }

    [Fact]
    public void Dispose_StopsFollowingConnectedGame()
    {
        StartConnectedGame();
        var vm = Open();
        Assert.Equal(1, _connected.ChangedSubscribers);

        vm.Dispose();

        Assert.Equal(0, _connected.ChangedSubscribers);
    }

    // --- Récompenses du scénario -------------------------------------------------------------------------------------

    [Fact]
    public async Task ScenarioReward_Item_InDraftReserveBeforeSales()
    {
        var vm = Open();
        _dialogs.PickedEquipment = () => [Sword, Rope];
        _dialogs.PickedMaterials = choices =>
        {
            var sword = Assert.Single(choices);
            sword.Select(sword.Options.Single(o => o.Rule == Gromril));
            return choices;
        };

        await vm.AddScenarioItemCommand.ExecuteAsync(null);

        Assert.Equal([(12, false, true)], _dialogs.EquipmentRequests);
        Assert.Empty(_session.Draft(DraftStage.AfterExploration).Reserve.Lines);
        Assert.Equal(
            [(Sword.Id, (int?)Gromril.Id, 1, ReserveLineOrigin.Scenario), (Rope.Id, null, 1, ReserveLineOrigin.Scenario)],
            _session.Draft(DraftStage.BeforeSales).Reserve.Lines.Select(l => (l.Item.Id, l.MaterialRule?.Id, l.Quantity, l.Origin)));
        Assert.Equal(["Épée (G)", "Corde"], vm.ScenarioRewardsRecapLines);
        Assert.True(vm.HasScenarioRewardsRecap);
    }

    [Fact]
    public async Task ScenarioReward_MaterialsDeclined_ItemsNormal()
    {
        var vm = Open();
        _dialogs.PickedEquipment = () => [Sword];

        await vm.AddScenarioItemCommand.ExecuteAsync(null);

        Assert.Equal(1, _dialogs.MaterialRequests);
        Assert.Null(Assert.Single(vm.ScenarioRewardItems).MaterialRule);
    }

    [Fact]
    public async Task ScenarioReward_NoWeapon_NoMaterialDialog()
    {
        var vm = Open();
        _dialogs.PickedEquipment = () => [Rope];

        await vm.AddScenarioItemCommand.ExecuteAsync(null);

        Assert.Equal(0, _dialogs.MaterialRequests);
        Assert.Equal([Rope], vm.ScenarioRewardItems.Select(p => p.Item));
    }

    [Fact]
    public async Task ScenarioReward_NothingPicked_NothingAdded()
    {
        var vm = Open();

        await vm.AddScenarioItemCommand.ExecuteAsync(null);

        Assert.Empty(vm.ScenarioRewardItems);
        Assert.False(vm.HasScenarioRewardsRecap);
    }

    [Fact]
    public async Task ScenarioReward_Removed_LeavesDraftReserve()
    {
        var vm = Open();
        _dialogs.PickedEquipment = () => [Rope];
        await vm.AddScenarioItemCommand.ExecuteAsync(null);
        int? linesSeen = null;
        _session.PropertyChanged += (_, _) => linesSeen = _session.Draft(DraftStage.Final).Reserve.Lines.Count;

        vm.RemoveScenarioItemCommand.Execute(vm.ScenarioRewardItems[0]);

        Assert.Empty(_session.Draft(DraftStage.Final).Reserve.Lines);
        Assert.Equal(0, linesSeen);
    }

    [Fact]
    public void ScenarioGoldAndWyrdstone_InDraftFromAfterInjuries()
    {
        var vm = Open(treasury: 100, wyrdstone: 1);
        (int Treasury, int Wyrdstone)? seen = null;
        _session.PropertyChanged += (_, _) => seen = (_session.Draft(DraftStage.Final).Treasury, _session.Draft(DraftStage.Final).Wyrdstone);

        vm.ScenarioGoldText = "20";
        var seenAfterGold = seen;
        vm.ScenarioWyrdstoneText = "2";

        Assert.Equal((100, 1), (_session.Draft(DraftStage.Opening).Treasury, _session.Draft(DraftStage.Opening).Wyrdstone));
        Assert.Equal((120, 3), (_session.Draft(DraftStage.AfterInjuries).Treasury, _session.Draft(DraftStage.AfterInjuries).Wyrdstone));
        Assert.Equal(120, _session.Draft(DraftStage.Final).Treasury);
        Assert.Equal((120, 1), seenAfterGold);
        Assert.Equal((120, 3), seen);
        Assert.Equal([Text("EndOfGameScenarioGoldRecapFormat", 20), Text("EndOfGameScenarioWyrdstoneRecapFormat", 2)], vm.ScenarioRewardsRecapLines);
    }

    [Fact]
    public void ScenarioGold_Negative_CountsAndShows()
    {
        var vm = Open(treasury: 100);

        vm.ScenarioGoldText = "-10";
        vm.ScenarioWyrdstoneText = "abc";

        Assert.Equal(90, _session.Draft(DraftStage.Final).Treasury);
        Assert.Equal(0, vm.ScenarioWyrdstoneShards);
        Assert.True(vm.HasScenarioRewardsRecap);
        Assert.Equal([Text("EndOfGameScenarioGoldRecapFormat", -10)], vm.ScenarioRewardsRecapLines);
    }

    [Fact]
    public async Task ScenarioRewards_Saved_GoldShardsThenItems()
    {
        var vm = Open();
        _dialogs.PickedEquipment = () => [Rope];
        await vm.AddScenarioItemCommand.ExecuteAsync(null);
        vm.ScenarioGoldText = "20";
        vm.ScenarioWyrdstoneText = "2";

        var context = await SaveAsync(vm, SaveStepName.ScenarioRewards);

        Assert.Equal(
            [Text("HistoryScenarioGoldSentence", 20), Text("HistoryScenarioWyrdstoneSentence", 2), Text("HistoryScenarioItemSentence", "Corde")],
            context.Sentences);
        var call = Assert.Single(_sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.ApplyScenarioRewardsAsync)));
        Assert.Equal([_warband, 20, 2], call);
    }

    [Fact]
    public async Task ScenarioRewards_Nothing_NoSentence()
    {
        var vm = Open();

        var context = await SaveAsync(vm, SaveStepName.ScenarioRewards);

        Assert.Empty(context.Sentences);
        Assert.Equal([_warband, 0, 0], Assert.Single(_sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.ApplyScenarioRewardsAsync))));
    }

    // --- Fin de la partie et ordre des écritures --------------------------------------------------------------------

    [Fact]
    public void SaveSteps_ScenarioRewardsSingleUseEndGame()
    {
        Assert.Equal([SaveStepName.ScenarioRewards, SaveStepName.SingleUse, SaveStepName.EndGame], Open().SaveSteps.Select(s => s.Name));
    }

    [Fact]
    public async Task EndGame_ClearsGameInProgress()
    {
        var vm = Open();

        await SaveAsync(vm, SaveStepName.EndGame);

        Assert.False(_warband.GameInProgress);
        Assert.Same(_warband, Assert.Single(_warbandCalls.CallsTo(nameof(IWarbandService.SaveWarbandAsync)))[0]);
    }

    [Fact]
    public async Task SaveSteps_BeforeLoad_Throw()
    {
        var vm = Create();

        await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(vm, SaveStepName.EndGame));
    }

    // --- Objets à usage unique --------------------------------------------------------------------------------------

    private Warrior AddWarrior(int id, string name, bool isLeader = false, WarriorStatus status = WarriorStatus.Active, params (int Id, EquipmentItem Item)[] carried)
    {
        var warrior = new Warrior
        {
            Id = id,
            Name = name,
            IsLeader = isLeader,
            Status = status,
            Equipment = carried.Select(c => new WarriorEquipment { Id = c.Id, WarriorId = id, Item = c.Item }).ToList(),
        };
        _roster.Warriors.Add(warrior);
        return warrior;
    }

    [Fact]
    public void NoSingleUse_NoStep()
    {
        AddWarrior(1, "Klaus", carried: (10, Rope));

        var vm = Open();

        Assert.False(vm.HasSingleUseStep);
        Assert.False(vm.HasTakenItems);
        Assert.False(vm.HasUsedInBattleEntries);
    }

    [Fact]
    public void SingleUse_TakenLines_NameTheCarrierOrTheWarband()
    {
        AddWarrior(1, "Klaus");
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Mandrake.Id });
        _uses.Add(new GameItemUse { EquipmentItemId = Herbs.Id });
        _uses.Add(new GameItemUse { WarriorId = 8, EquipmentItemId = 77 });

        var vm = Open();

        Assert.True(vm.HasSingleUseStep);
        Assert.True(vm.HasTakenItems);
        Assert.Equal(["Racine de Mandragore · Klaus", $"Herbes curatives · {Text("SingleUseTheWarband")}", $"? · {Text("SingleUseTheWarband")}"],
            vm.TakenItemLines);
    }

    [Fact]
    public void SingleUse_UsedInBattle_OnlyActiveCarriers()
    {
        AddWarrior(1, "Klaus", carried: [(10, Herbs), (11, Rope)]);
        AddWarrior(2, "Otto", status: WarriorStatus.Sick, carried: (12, Herbs));

        var vm = Open();

        Assert.True(vm.HasSingleUseStep);
        var entry = Assert.Single(vm.UsedInBattleEntries);
        Assert.Equal((10, "Herbes curatives", "Klaus"), (entry.WarriorEquipmentId, entry.Title, entry.Who));
    }

    [Fact]
    public async Task SingleUse_AfterBattleRolls_ResolvedAndSaved()
    {
        var klaus = AddWarrior(1, "Klaus", carried: (10, Herbs));
        var otto = AddWarrior(2, "Otto");
        var dead = AddWarrior(3, "Hans");
        _roster.Dead.Add(dead);
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Mandrake.Id });
        _uses.Add(new GameItemUse { WarriorId = 2, EquipmentItemId = Mandrake.Id });
        _uses.Add(new GameItemUse { WarriorId = 3, EquipmentItemId = Mandrake.Id });
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Mandrake.Id, WithoutEffect = true });
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Herbs.Id });
        _uses.Add(new GameItemUse { EquipmentItemId = Mandrake.Id });
        var vm = Open();

        vm.BuildAfterBattleRolls();

        Assert.True(vm.HasAfterBattleRolls);
        Assert.Equal([klaus, otto], vm.AfterBattleRolls.Select(e => e.Warrior));
        var (klausRoll, ottoRoll) = (vm.AfterBattleRolls[0], vm.AfterBattleRolls[1]);
        Assert.Equal("Racine de Mandragore · Klaus : 1D6", klausRoll.Label);
        klausRoll.Roll = "1";
        ottoRoll.Roll = "4";
        Assert.Equal(Text("SingleUseOutcomeRule", "Stupidité"), klausRoll.ResultText);
        Assert.Equal(Text("SingleUseOutcomeRule", "Règle maison"), ottoRoll.ResultText);
        vm.UsedInBattleEntries.Single().IsUsed = true;

        var context = await SaveAsync(vm, SaveStepName.SingleUse, "en");

        Assert.Equal([$"Klaus (Racine de Mandragore) : {klausRoll.ResultText}", $"Otto (Racine de Mandragore) : {ottoRoll.ResultText}"], context.Sentences);
        var call = Assert.Single(_singleUseCalls.CallsTo(nameof(ISingleUseService.FinishGameAsync)));
        Assert.Equal(_warband.Id, call[0]);
        Assert.Equal([klaus, otto, dead], (IReadOnlyCollection<Warrior>)call[1]!);
        Assert.Equal([new ConsumedItem(10, null)], (IReadOnlyList<ConsumedItem>)call[2]!);
        Assert.Equal([(1, Mandrake.Id), (2, Mandrake.Id)], ((IReadOnlyList<AfterBattleResult>)call[3]!).Select(r => (r.WarriorId, r.EquipmentItemId)));
        Assert.Equal("en", call[4]);
    }

    /// <summary>Lignes lues par le Récap : conséquences tirées puis objets perdus, sans les jets sans conséquence ni les
    /// objets gardés.</summary>
    [Fact]
    public void SingleUse_AfterBattleConsequenceLines_RollsThenLosses()
    {
        var text = AppText.Instance;
        var previous = text.Language;
        try
        {
            text.Language = "fr";
            var klaus = AddWarrior(1, "Klaus", isLeader: true, carried: (10, SilkClothes));
            AddWarrior(2, "Otto");
            _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Mandrake.Id });
            _uses.Add(new GameItemUse { WarriorId = 2, EquipmentItemId = Mandrake.Id });
            _roster.OutOfAction.Add(klaus);
            var vm = Open();
            vm.BuildAfterBattleRolls();
            vm.AfterBattleRolls[0].Roll = "1";
            vm.AfterBattleRolls[1].Roll = "6";
            vm.OutOfActionLosses[0].Roll = "2";

            Assert.Equal(["Klaus (Racine de Mandragore) : Gagne Stupidité définitivement.", "Habits de soie de Klaus sont perdus"],
                vm.AfterBattleConsequenceLines());
        }
        finally
        {
            text.Language = previous;
        }
    }

    [Fact]
    public void SingleUse_AfterBattleRolls_KeptWhenRebuilt()
    {
        AddWarrior(1, "Klaus");
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Mandrake.Id });
        var vm = Open();
        vm.BuildAfterBattleRolls();
        vm.AfterBattleRolls[0].Roll = "5";

        vm.BuildAfterBattleRolls();

        Assert.Equal("5", Assert.Single(vm.AfterBattleRolls).Roll);
        Assert.Null(vm.AfterBattleRolls[0].Outcome);
        Assert.Equal(Text("SingleUseOutcomeNone"), vm.AfterBattleRolls[0].ResultText);
    }

    /// <summary>Deux fois le même objet pris par un guerrier : chaque prise a son jet, gardé à la reconstruction.</summary>
    [Fact]
    public void SingleUse_SameItemTakenTwice_KeepsBothRolls()
    {
        AddWarrior(1, "Klaus");
        _uses.Add(new GameItemUse { Id = 1, WarriorId = 1, EquipmentItemId = Mandrake.Id });
        _uses.Add(new GameItemUse { Id = 2, WarriorId = 1, EquipmentItemId = Mandrake.Id });
        var vm = Open();
        vm.BuildAfterBattleRolls();
        vm.AfterBattleRolls[0].Roll = "1";
        vm.AfterBattleRolls[1].Roll = "5";

        vm.BuildAfterBattleRolls();

        Assert.Equal(["1", "5"], vm.AfterBattleRolls.Select(e => e.Roll));
    }

    /// <summary>Le chef n'est plus hors de combat, ou il est mort depuis : sa perte est ignorée partout, jamais effacée.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SingleUse_LossWithoutItsCarrier_IgnoredThenBack(bool dies)
    {
        var klaus = AddWarrior(1, "Klaus", isLeader: true, carried: (10, SilkClothes));
        AddWarrior(2, "Otto", carried: (11, Herbs));
        _roster.OutOfAction.Add(klaus);
        var vm = Open();
        vm.BuildAfterBattleRolls();
        vm.OutOfActionLosses.Single().Roll = "1";

        if (dies) _roster.Dead.Add(klaus);
        else _roster.OutOfAction.Remove(klaus);

        Assert.Empty(_session.Draft(DraftStage.Final).ConsumedCopies);
        Assert.Equal([(SilkClothes.Id, (int?)null, 1)], _session.Draft(DraftStage.Final).Warriors[0].Equipment);
        Assert.Empty(vm.AfterBattleConsequenceLines());
        await SaveAsync(vm, SaveStepName.SingleUse);
        Assert.Empty((IReadOnlyList<ConsumedItem>)_singleUseCalls.CallsTo(nameof(ISingleUseService.FinishGameAsync)).Single()[2]!);

        // L'étape, encore là pour les Herbes, est revue sans lui.
        vm.BuildAfterBattleRolls();
        Assert.Empty(vm.OutOfActionLosses);
        _roster.Dead.Clear();
        _roster.OutOfAction.Add(klaus);
        vm.BuildAfterBattleRolls();

        Assert.Equal("1", vm.OutOfActionLosses.Single().Roll);
        Assert.Equal([10], _session.Draft(DraftStage.Final).ConsumedCopies.Keys);
    }

    /// <summary>Même règle pour le jet d'un objet pris avant la bataille : le guerrier mort puis de retour le retrouve.</summary>
    [Fact]
    public void SingleUse_AfterBattleRollOfADeadWarrior_BackWithHim()
    {
        var klaus = AddWarrior(1, "Klaus");
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Mandrake.Id });
        var vm = Open();
        vm.BuildAfterBattleRolls();
        vm.AfterBattleRolls.Single().Roll = "1";

        _roster.Dead.Add(klaus);
        vm.BuildAfterBattleRolls();
        Assert.Empty(vm.AfterBattleConsequenceLines());
        _roster.Dead.Clear();
        vm.BuildAfterBattleRolls();

        Assert.Equal("1", vm.AfterBattleRolls.Single().Roll);
    }

    [Fact]
    public void SingleUse_AutoRolls_WithinDice()
    {
        var leader = AddWarrior(1, "Klaus", isLeader: true, carried: (10, SilkClothes));
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Mandrake.Id });
        _roster.OutOfAction.Add(leader);
        var vm = Open();
        vm.BuildAfterBattleRolls();

        vm.AutoRollAfterBattleCommand.Execute(vm.AfterBattleRolls[0]);
        vm.AutoRollOutOfActionLossCommand.Execute(vm.OutOfActionLosses[0]);

        Assert.InRange(int.Parse(vm.AfterBattleRolls[0].Roll), 1, 6);
        Assert.InRange(int.Parse(vm.OutOfActionLosses[0].Roll), 1, 6);
    }

    [Fact]
    public async Task SingleUse_OutOfActionLoss_OnlyLeaderCarrierStillAlive()
    {
        var leader = AddWarrior(1, "Klaus", isLeader: true, carried: (10, SilkClothes));
        var hero = AddWarrior(2, "Otto", carried: (11, SilkClothes));
        var deadLeader = AddWarrior(3, "Hans", isLeader: true, carried: (12, SilkClothes));
        AddWarrior(4, "Fritz", isLeader: true, carried: (13, SilkClothes));
        _roster.OutOfAction.UnionWith([leader, hero, deadLeader]);
        _roster.Dead.Add(deadLeader);
        var vm = Open();
        Assert.True(vm.HasSingleUseStep);

        vm.BuildAfterBattleRolls();
        var loss = Assert.Single(vm.OutOfActionLosses);
        Assert.True(vm.HasOutOfActionLosses);
        Assert.Equal((leader, 10, Text("SingleUseOutOfActionLossFormat", "Habits de soie", "Klaus", 3)), (loss.Warrior, loss.WarriorEquipmentId, loss.Label));
        loss.Roll = "4";
        Assert.Equal(Text("SingleUseOutOfActionKept"), loss.ResultText);
        loss.Roll = "3";
        Assert.Equal(Text("SingleUseOutOfActionLost"), loss.ResultText);

        var context = await SaveAsync(vm, SaveStepName.SingleUse);

        Assert.Equal([Text("HistoryOutOfActionLossSentence", "Habits de soie", "Klaus")], context.Sentences);
        var call = Assert.Single(_singleUseCalls.CallsTo(nameof(ISingleUseService.FinishGameAsync)));
        Assert.Equal([new ConsumedItem(10, null)], (IReadOnlyList<ConsumedItem>)call[2]!);
    }

    /// <summary>Comme SingleUseService : un exemplaire retiré par objet pris avant la bataille, utilisé pendant ou perdu hors
    /// de combat ; les conséquences tirées changent le profil.</summary>
    [Fact]
    public void Final_SingleUse_ConsumesCarriedItems_AndChangesTheProfile()
    {
        var klaus = AddWarrior(1, "Klaus", isLeader: true, carried: [(10, Herbs), (11, SilkClothes), (12, Shadow), (13, Sword)]);
        klaus.Equipment[0].Quantity = 2;
        klaus.Strength = 3;
        var otto = AddWarrior(2, "Otto", carried: (14, Shadow));
        _roster.OutOfAction.Add(klaus);
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Shadow.Id, WarriorEquipmentId = 12 });
        _uses.Add(new GameItemUse { WarriorId = 2, EquipmentItemId = Shadow.Id, WarriorEquipmentId = 14 });
        var vm = Open();
        vm.BuildAfterBattleRolls();
        vm.UsedInBattleEntries.Single().IsUsed = true;
        vm.OutOfActionLosses.Single().Roll = "1";
        vm.AfterBattleRolls[0].Roll = "4";
        vm.AfterBattleRolls[1].Roll = "7";

        var final = _session.Draft(DraftStage.Final).Warriors.ToDictionary(w => w.WarriorId);

        Assert.Equal([(Herbs.Id, (int?)null, 1), (Sword.Id, null, 1)], final[klaus.Id].Equipment);
        Assert.Equal(4, final[klaus.Id].Profile.Strength);
        Assert.Empty(final[otto.Id].Equipment);
        Assert.Equal(CharacteristicProfile.Of(otto), final[otto.Id].Profile);
        Assert.Equal(4, _session.Draft(DraftStage.Opening).Warriors[0].Equipment.Count);
        // Consommés avant tout renvoi, vente ou renfort ; les conséquences viennent en dernier.
        var afterInjuries = _session.Draft(DraftStage.AfterInjuries);
        Assert.Equal([(Herbs.Id, (int?)null, 1), (Sword.Id, null, 1)], afterInjuries.Warriors[0].Equipment);
        Assert.Equal(3, afterInjuries.Warriors[0].Profile.Strength);
        Assert.Equal([(10, 1), (11, 1), (12, 1), (14, 1)], afterInjuries.ConsumedCopies.Select(c => (c.Key, c.Value)).Order());
    }

    /// <summary>Écart aberrant d'un objet reçu d'un autre joueur : Terminer ne change rien en base, le brouillon non plus.</summary>
    [Fact]
    public void Final_SingleUse_ChangeOutOfBounds_LeavesTheProfile()
    {
        var klaus = AddWarrior(1, "Klaus", carried: (12, Shadow));
        klaus.Strength = 3;
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Shadow.Id, WarriorEquipmentId = 12 });
        var vm = Open();
        vm.BuildAfterBattleRolls();

        vm.AfterBattleRolls.Single().Roll = "8";

        Assert.Equal(Text("SingleUseOutcomeNone"), vm.AfterBattleRolls.Single().ResultText);
        Assert.Equal(3, _session.Draft(DraftStage.Final).Warriors.Single().Profile.Strength);
    }

    [Fact]
    public void SingleUse_Decisions_NotifyTheSessionDraft()
    {
        var klaus = AddWarrior(1, "Klaus", isLeader: true, carried: [(10, Herbs), (11, SilkClothes), (12, Shadow)]);
        _roster.OutOfAction.Add(klaus);
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Shadow.Id, WarriorEquipmentId = 12 });
        var vm = Open();
        vm.BuildAfterBattleRolls();
        var changes = new List<string?>();
        _session.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        vm.UsedInBattleEntries.Single().IsUsed = true;
        Assert.Contains(nameof(EndOfGameSession.Draft), changes);
        changes.Clear();
        vm.OutOfActionLosses.Single().Roll = "1";
        Assert.Contains(nameof(EndOfGameSession.Draft), changes);
        changes.Clear();
        vm.AfterBattleRolls.Single().Roll = "4";

        Assert.Contains(nameof(EndOfGameSession.Draft), changes);
    }

    [Fact]
    public async Task SingleUse_NoStep_NothingSaved()
    {
        var vm = Open();

        var context = await SaveAsync(vm, SaveStepName.SingleUse);

        Assert.Empty(context.Sentences);
        Assert.Empty(_singleUseCalls.Calls);
    }

    [Fact]
    public void Opening_EmptyTextsAndNoRolls()
    {
        var vm = Open();
        var changes = new List<string?>();
        vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        vm.BuildAfterBattleRolls();

        Assert.Equal((string.Empty, string.Empty, string.Empty), (vm.ScenarioGoldText, vm.ScenarioWyrdstoneText, vm.ResultChosenByText));
        Assert.False(vm.HasAfterBattleRolls);
        Assert.False(vm.HasOutOfActionLosses);
        Assert.Contains(nameof(ResultStepsViewModel.HasAfterBattleRolls), changes);
        Assert.Contains(nameof(ResultStepsViewModel.HasOutOfActionLosses), changes);
    }

    [Fact]
    public void Connected_SharedResultThenSameWinnerChosen_Proposed()
    {
        StartConnectedGame();
        var vm = Open();
        var changes = new List<string?>();
        vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        _connected.SharedResult = new GameResult("marc", "marc");
        _connected.RaiseChanged();
        Assert.Contains(nameof(ResultStepsViewModel.SelectedWinner), changes);

        vm.SelectWinnerCommand.Execute(vm.WinnerOptions[1]);

        Assert.Equal(["marc"], _connected.Proposed);
        Assert.Equal(string.Empty, vm.ResultChosenByText);
    }

    [Fact]
    public void ScenarioWyrdstoneOnly_ShownInRecap()
    {
        var vm = Open();

        vm.ScenarioWyrdstoneText = "1";

        Assert.True(vm.HasScenarioRewardsRecap);
    }

    [Fact]
    public async Task ScenarioReward_Dagger_NotFreeAndNeverBlessed()
    {
        var vm = Open();
        IReadOnlyList<MordheimLedgerApp.Presentation.Components.MaterialChoice> offered = [];
        _dialogs.PickedEquipment = () => [Dagger];
        _dialogs.PickedMaterials = choices =>
        {
            offered = choices;
            return choices;
        };

        await vm.AddScenarioItemCommand.ExecuteAsync(null);

        var dagger = Assert.Single(offered);
        Assert.Equal(Dagger.Cost, dagger.SelectedCost);
        Assert.False(dagger.CanBeBlessed);
        Assert.Equal(Text("WarriorsMaterialNormal"), dagger.Options[0].Name);
    }

    [Fact]
    public void SingleUse_UnknownOrPlainItems_NoRoll()
    {
        AddWarrior(1, "Klaus");
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = 404 });
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Sword.Id });
        var vm = Open();

        vm.BuildAfterBattleRolls();

        Assert.Empty(vm.AfterBattleRolls);
    }

    [Fact]
    public void SingleUse_TwoDiceRoll_BoundsAndOutcomes()
    {
        AddWarrior(1, "Klaus");
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Shadow.Id });
        var vm = Open();
        vm.BuildAfterBattleRolls();
        var entry = Assert.Single(vm.AfterBattleRolls);

        Assert.Equal("2D6", entry.DicePlaceholder);
        Assert.Equal((string.Empty, false, string.Empty), (entry.Roll, entry.HasResult, entry.ResultText));
        entry.Roll = "1";
        Assert.Equal((null, false, string.Empty), (entry.Total, entry.HasResult, entry.ResultText));
        entry.Roll = "13";
        Assert.Null(entry.Total);
        entry.Roll = "2";
        Assert.Equal((2, true, Text("SingleUseOutcomeAddiction")), (entry.Total, entry.HasResult, entry.ResultText));
        entry.Roll = "5";
        Assert.Equal(Text("SingleUseOutcomeCharacteristic", AppText.Instance["StatStrengthAbbr"], "+1"), entry.ResultText);
        entry.Roll = "6";
        Assert.Equal(Text("SingleUseOutcomeNone"), entry.ResultText);
        entry.Roll = "11";
        Assert.Equal(Text("SingleUseOutcomeRule", "?"), entry.ResultText);
        entry.Roll = "12";
        Assert.Equal((12, Text("SingleUseOutcomeRule", "?")), (entry.Total, entry.ResultText));
    }

    [Fact]
    public void SingleUse_OneDie_Placeholder()
    {
        AddWarrior(1, "Klaus");
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Mandrake.Id });
        var vm = Open();

        vm.BuildAfterBattleRolls();

        Assert.Equal("D6", vm.AfterBattleRolls[0].DicePlaceholder);
    }

    /// <summary>Le dé tiré est aléatoire : 300 tirages rendent la probabilité de manquer un 6 sur 1D6 (ou un total au-delà de
    /// 6 sur 2D6) négligeable (moins de 1e-20).</summary>
    [Fact]
    public void SingleUse_AutoRoll_ReachesEveryFace()
    {
        AddWarrior(1, "Klaus");
        AddWarrior(2, "Otto");
        _uses.Add(new GameItemUse { WarriorId = 1, EquipmentItemId = Mandrake.Id });
        _uses.Add(new GameItemUse { WarriorId = 2, EquipmentItemId = Shadow.Id });
        var vm = Open();
        vm.BuildAfterBattleRolls();
        var (oneDie, twoDice) = (vm.AfterBattleRolls[0], vm.AfterBattleRolls[1]);

        var oneDieRolls = new HashSet<int>();
        var twoDiceRolls = new HashSet<int>();
        for (var i = 0; i < 300; i++)
        {
            vm.AutoRollAfterBattleCommand.Execute(oneDie);
            vm.AutoRollAfterBattleCommand.Execute(twoDice);
            oneDieRolls.Add(int.Parse(oneDie.Roll));
            twoDiceRolls.Add(int.Parse(twoDice.Roll));
        }

        Assert.Equal([1, 2, 3, 4, 5, 6], oneDieRolls.Order());
        Assert.InRange(twoDiceRolls.Min(), 2, 12);
        Assert.InRange(twoDiceRolls.Max(), 7, 12);
    }

    [Fact]
    public void SingleUse_OutOfActionLoss_BoundsAndKeptWhenRebuilt()
    {
        var leader = AddWarrior(1, "Klaus", isLeader: true, carried: (10, SilkClothes));
        _roster.OutOfAction.Add(leader);
        var vm = Open();
        vm.BuildAfterBattleRolls();
        var loss = vm.OutOfActionLosses[0];
        Assert.Equal((string.Empty, false, false, string.Empty), (loss.Roll, loss.HasResult, loss.IsLost, loss.ResultText));

        loss.Roll = "0";
        Assert.Equal((false, string.Empty), (loss.HasResult, loss.ResultText));
        loss.Roll = "7";
        Assert.False(loss.HasResult);
        loss.Roll = "1";
        Assert.Equal((true, true), (loss.HasResult, loss.IsLost));
        loss.Roll = "6";
        Assert.Equal((true, false, Text("SingleUseOutOfActionKept")), (loss.HasResult, loss.IsLost, loss.ResultText));

        vm.BuildAfterBattleRolls();

        Assert.Equal("6", Assert.Single(vm.OutOfActionLosses).Roll);
    }
}

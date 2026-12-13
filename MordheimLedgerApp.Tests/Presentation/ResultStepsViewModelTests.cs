using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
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
        _session = new EndOfGameSession(new WarbandSnapshot(_warband.Id, treasury, wyrdstone, reserve));
        var vm = new ResultStepsViewModel(_session, AppText.Instance, _dialogs, _warbands, _sequence, _singleUse, _connected);
        foreach (var contributor in vm.Contributors) _session.Register(contributor);
        return vm;
    }

    private ResultStepsViewModel Open(int treasury = 100, int wyrdstone = 0, params ReserveLine[] reserve)
    {
        var vm = Create(treasury, wyrdstone, reserve);
        vm.Load(_warband, new ResultCatalog([Sword, Rope, Herbs, Mandrake, SilkClothes], [Gromril, Stupidity, HomeMadeRule], _uses), _roster);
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
        Assert.Equal([new GameResult("me", "me")], _connected.Proposed);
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

        Assert.Equal([new GameResult("marc", "me")], _connected.Proposed);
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
        var draftChanges = 0;
        _session.PropertyChanged += (_, _) => draftChanges++;

        vm.RemoveScenarioItemCommand.Execute(vm.ScenarioRewardItems[0]);

        Assert.Empty(_session.Draft(DraftStage.Final).Reserve.Lines);
        Assert.Equal(1, draftChanges);
    }

    [Fact]
    public void ScenarioGoldAndWyrdstone_InDraftFromAfterInjuries()
    {
        var vm = Open(treasury: 100, wyrdstone: 1);
        var draftChanges = 0;
        _session.PropertyChanged += (_, _) => draftChanges++;

        vm.ScenarioGoldText = "20";
        vm.ScenarioWyrdstoneText = "2";

        Assert.Equal((100, 1), (_session.Draft(DraftStage.Opening).Treasury, _session.Draft(DraftStage.Opening).Wyrdstone));
        Assert.Equal((120, 3), (_session.Draft(DraftStage.AfterInjuries).Treasury, _session.Draft(DraftStage.AfterInjuries).Wyrdstone));
        Assert.Equal(120, _session.Draft(DraftStage.Final).Treasury);
        Assert.Equal(2, draftChanges);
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

    [Fact]
    public async Task SingleUse_TakenFromReserve_RemovedFromOpeningView()
    {
        var (warbands, calls) = CallRecorder<IWarbandService>.Create();
        calls.Returns(nameof(IWarbandService.GetWarbandAsync), _warband);
        calls.Returns(nameof(IWarbandService.GetWarbandEquipmentAsync), new List<WarbandEquipment>
        {
            new() { Id = 31, Item = Herbs, Quantity = 2 },
            new() { Id = 32, Item = Mandrake, Quantity = 1 },
            new() { Id = 33, Item = Rope, Quantity = 1 },
        });
        calls.Returns(nameof(IWarbandService.GetGameItemUsesAsync), new List<GameItemUse>
        {
            new() { EquipmentItemId = Herbs.Id, WarbandEquipmentId = 31 },
            new() { EquipmentItemId = Mandrake.Id, WarbandEquipmentId = 32 },
            new() { EquipmentItemId = Rope.Id, WarriorEquipmentId = 99 },
        });

        var opening = await WarbandSnapshot.LoadAsync(warbands, _warband.Id, "fr");

        Assert.Equal([(31, Herbs.Id, 1), (33, Rope.Id, 1)],
            new EndOfGameSession(opening).Draft(DraftStage.Opening).Reserve.Lines.Select(l => (l.SourceId!.Value, l.Item.Id, l.Quantity)));
    }

    [Fact]
    public async Task SingleUse_GameNotStarted_ReserveWhole()
    {
        var (warbands, calls) = CallRecorder<IWarbandService>.Create();
        _warband.GameInProgress = false;
        calls.Returns(nameof(IWarbandService.GetWarbandAsync), _warband);
        calls.Returns(nameof(IWarbandService.GetWarbandEquipmentAsync), new List<WarbandEquipment> { new() { Id = 31, Item = Herbs, Quantity = 2 } });

        var opening = await WarbandSnapshot.LoadAsync(warbands, _warband.Id, "fr");

        Assert.Equal(2, Assert.Single(opening.Reserve).Quantity);
        Assert.Empty(calls.CallsTo(nameof(IWarbandService.GetGameItemUsesAsync)));
    }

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

    [Fact]
    public async Task SingleUse_NoStep_NothingSaved()
    {
        var vm = Open();

        var context = await SaveAsync(vm, SaveStepName.SingleUse);

        Assert.Empty(context.Sentences);
        Assert.Empty(_singleUseCalls.Calls);
    }

    /// <summary>Guerriers donnés par le test ; hors de combat et morts posés à la main.</summary>
    private sealed class FakeResultRoster : IResultRoster
    {
        public List<Warrior> Warriors { get; } = new();

        public HashSet<Warrior> OutOfAction { get; } = new();

        public HashSet<Warrior> Dead { get; } = new();

        public IReadOnlyList<Warrior> ActiveWarriors => Warriors;

        public bool IsOutOfAction(Warrior warrior) => OutOfAction.Contains(warrior);

        public bool IsDead(Warrior warrior) => Dead.Contains(warrior);
    }
}

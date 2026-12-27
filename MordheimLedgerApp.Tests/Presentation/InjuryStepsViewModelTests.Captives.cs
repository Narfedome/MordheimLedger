using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Prisonniers ennemis saisis à la main, et captifs de la partie connectée des deux côtés.</summary>
public partial class InjuryStepsViewModelTests
{
    private static string FateLabel(CapturedEnemyFate fate) => Loc[$"CapturedEnemyFate{fate}"];

    private async Task<(IReadOnlyList<CaptiveOutcome> Outcomes, SaveContext Context)> SaveCaptivesAsync(InjuryStepsViewModel vm)
    {
        var context = new SaveContext { Language = "fr", FinalDraft = _session.Draft(DraftStage.Final) };
        await vm.SaveSteps.Single(s => s.Name == SaveStepName.CapturedEnemies).RunAsync(context);
        var calls = _sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.ApplyCaptivesAsync));
        return (calls.Count == 0 ? [] : (IReadOnlyList<CaptiveOutcome>)calls.Single()[1]!, context);
    }

    // --- Prisonniers saisis à la main ---------------------------------------------------------------------------------

    [Fact]
    public void Captives_SummaryOnlyWhenTicked()
    {
        var vm = Open([Row(Hero())]);
        var before = vm.SummaryCapturedEnemiesText;

        vm.HasCapturedEnemies = true;
        vm.CapturedEnemyCount = 3;

        Assert.Equal(string.Empty, before);
        Assert.Equal(string.Format(Loc["EndOfGameCapturedEnemiesSummary"], 3), vm.SummaryCapturedEnemiesText);
    }

    [Fact]
    public void Captives_OneEntryPerPrisoner_EarlierEntriesKept()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;
        var first = vm.CapturedEnemies.Single();
        first.SelectedFateLabel = FateLabel(CapturedEnemyFate.KilledForZombie);

        vm.CapturedEnemyCount = 3;
        var grown = vm.CapturedEnemies.Select(e => e.Index).ToList();
        vm.CapturedEnemyCount = 2;

        Assert.Equal([1, 2, 3], grown);
        Assert.Equal(2, vm.CapturedEnemies.Count);
        Assert.Same(first, vm.CapturedEnemies[0]);
        Assert.Equal(CapturedEnemyFate.KilledForZombie, first.SelectedFate);
    }

    [Fact]
    public void Captives_Unticked_AllCleared()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;
        vm.CapturedEnemyCount = 2;

        vm.HasCapturedEnemies = false;

        Assert.Empty(vm.CapturedEnemies);
        Assert.True(vm.CanGoNext(StepKind.Captives));
    }

    [Fact]
    public void Captives_CountChange_NotifiesTheSession()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;
        var log = new PropertyChangedLog(_session);

        vm.CapturedEnemyCount = 2;

        Assert.True(log.Raised(nameof(EndOfGameSession.Draft)));
    }

    [Fact]
    public void Captives_FateChoice_NotifiesTheSession()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;
        var log = new PropertyChangedLog(_session);

        vm.CapturedEnemies[0].SelectedFateLabel = FateLabel(CapturedEnemyFate.KilledForZombie);

        Assert.True(log.Raised(nameof(EndOfGameSession.Draft)));
    }

    [Fact]
    public void Captives_CountBetweenOneAndSix()
    {
        var vm = Open([Row(Hero())]);

        vm.DecrementCapturedEnemyCountCommand.Execute(null);
        var floor = vm.CapturedEnemyCount;
        for (var i = 0; i < 8; i++) vm.IncrementCapturedEnemyCountCommand.Execute(null);

        Assert.Equal(1, floor);
        Assert.Equal(6, vm.CapturedEnemyCount);
    }

    [Fact]
    public void Captives_SoldToSlavers_D6TimesFive()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;
        var entry = vm.CapturedEnemies[0];

        for (var i = 0; i < 30; i++)
        {
            vm.AutoRollSoldToSlaversCommand.Execute(entry);
            Assert.Contains(int.Parse(entry.GoldAmount), new[] { 5, 10, 15, 20, 25, 30 });
        }
    }

    [Fact]
    public void Captives_GoldFateWithoutAmount_Blocks()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;
        var entry = vm.CapturedEnemies[0];
        entry.SelectedFateLabel = FateLabel(CapturedEnemyFate.Ransomed);

        var blocked = vm.CanGoNext(StepKind.Captives);

        Assert.False(blocked);
        Assert.Equal(Loc["EndOfGameRollRequired"], entry.FateError);
    }

    [Fact]
    public void Captives_EveryEntryValidated()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;
        vm.CapturedEnemyCount = 2;
        vm.CapturedEnemies[1].SelectedFateLabel = FateLabel(CapturedEnemyFate.KilledForZombie);

        Assert.False(vm.CanGoNext(StepKind.Captives));
        Assert.Equal(Loc["EndOfGameChoiceRequired"], vm.CapturedEnemies[0].FateError);
    }

    [Fact]
    public async Task Captives_Save_SentencesPerFate()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;
        vm.CapturedEnemyCount = 4;
        vm.CapturedEnemies[0].SelectedFateLabel = FateLabel(CapturedEnemyFate.Ransomed);
        vm.CapturedEnemies[0].GoldAmount = "20";
        vm.CapturedEnemies[1].SelectedFateLabel = FateLabel(CapturedEnemyFate.SoldToSlavers);
        vm.CapturedEnemies[1].GoldAmount = "15";
        vm.CapturedEnemies[2].SelectedFateLabel = FateLabel(CapturedEnemyFate.KilledForZombie);
        vm.CapturedEnemies[3].SelectedFateLabel = FateLabel(CapturedEnemyFate.SacrificedForXp);

        var (outcomes, context) = await SaveCaptivesAsync(vm);

        Assert.Equal(
        [
            new CaptiveOutcome(CaptiveFate.Ransomed, 20), new CaptiveOutcome(CaptiveFate.SoldToSlavers, 15),
            new CaptiveOutcome(CaptiveFate.KilledForZombie), new CaptiveOutcome(CaptiveFate.SacrificedForXp),
        ], outcomes);
        Assert.Equal(
        [
            string.Format(Loc["HistoryCapturedEnemyRansomedSentence"], 20), string.Format(Loc["HistoryCapturedEnemySoldSentence"], 15),
            Loc["HistoryCapturedEnemyKilledSentence"],
        ], context.Sentences);
    }

    [Fact]
    public async Task Captives_Save_GoldFateWithoutAmountIgnored()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;
        vm.CapturedEnemyCount = 2;
        vm.CapturedEnemies[0].SelectedFateLabel = FateLabel(CapturedEnemyFate.Ransomed);
        vm.CapturedEnemies[1].SelectedFateLabel = FateLabel(CapturedEnemyFate.SoldToSlavers);

        var (outcomes, context) = await SaveCaptivesAsync(vm);

        Assert.Empty(outcomes);
        Assert.Empty(context.Sentences);
    }

    [Fact]
    public async Task Captives_Save_NothingCaptured_ServiceNotCalled()
    {
        var vm = Open([Row(Hero())]);

        await SaveCaptivesAsync(vm);

        Assert.Empty(_sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.ApplyCaptivesAsync)));
    }

    [Fact]
    public async Task Captives_Save_TickedWithoutChoice_ServiceStillCalled()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;

        var (outcomes, _) = await SaveCaptivesAsync(vm);

        Assert.Empty(outcomes);
        Assert.Single(_sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.ApplyCaptivesAsync)));
    }

    [Fact]
    public void Draft_SoldCaptive_OnlyGold()
    {
        var leader = Hero();
        var zombies = Henchmen(30, headCount: 2, archetypeId: Zombie.Id);
        _roster.SurvivingLeader = leader;
        _roster.Henchmen = [zombies];
        var vm = Open([Row(leader)], others: [zombies]);
        vm.HasCapturedEnemies = true;

        vm.CapturedEnemies[0].SelectedFateLabel = FateLabel(CapturedEnemyFate.SoldToSlavers);
        vm.CapturedEnemies[0].GoldAmount = "10";

        Assert.Equal(_warband.Treasury + 10, _session.Draft(DraftStage.AfterInjuries).Treasury);
        Assert.Equal(2, DraftOf(zombies, DraftStage.AfterExploration).HeadCount);
        Assert.Equal(leader.Experience, DraftOf(leader).Experience);
    }

    // --- Captif connecté, côté propriétaire ---------------------------------------------------------------------------

    private (WarriorOutcomeRow Row, InjuryStepsViewModel Vm, Warrior Hero) ConnectedCaptured(params ConnectedPlayer[] extraPlayers)
    {
        Connect();
        _connected.Players = [.. _connected.Players, .. extraPlayers];
        var hero = Hero();
        var (row, vm) = Injured(hero, "61");
        return (row, vm, hero);
    }

    [Fact]
    public void Connected_NotActive_NoCaptureState()
    {
        var (row, vm) = Injured(Hero(), "61");

        Assert.False(vm.IsConnectedGame);
        Assert.Null(row.ConnectedCapture);
        Assert.Empty(_connected.Sent);
    }

    [Fact]
    public void Connected_OnlyHeroesHaveACaptureState()
    {
        Connect();
        var hero = Row(Hero());
        var group = Row(Henchmen());
        var vm = Open([hero, group]);

        Assert.True(vm.IsConnectedGame);
        Assert.Equal([new CaptorOption("p2", "Marc")], hero.ConnectedCapture!.Captors);
        Assert.Null(group.ConnectedCapture);
    }

    [Fact]
    public void Connected_CaptorChosenLater_Declared()
    {
        var (row, _, _) = ConnectedCaptured(new ConnectedPlayer("p3", "Léa", "Les Nains"));
        var none = _connected.Sent.ToList();

        row.ConnectedCapture!.SelectedCaptor = row.ConnectedCapture.Captors[1];

        Assert.Empty(none);
        Assert.Equal(["Declare 21 p3"], _connected.Sent);
    }

    [Fact]
    public void Connected_RollLeaves61_DeclarationCancelled()
    {
        var (row, _, hero) = ConnectedCaptured();
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.AwaitingOffer));

        row.ManualRoll = "41";

        Assert.Equal(["Declare 21 p2", "Cancel 21"], _connected.Sent);
    }

    [Fact]
    public void Connected_RollLeaves61_NothingDeclared_NothingCancelled()
    {
        var (row, _, _) = ConnectedCaptured(new ConnectedPlayer("p3", "Léa", "Les Nains"));

        row.ManualRoll = "41";

        Assert.Empty(_connected.Sent);
    }

    [Fact]
    public void Connected_AtTheTable_CaptorChangeNotDeclared()
    {
        var (row, _, hero) = ConnectedCaptured(new ConnectedPlayer("p3", "Léa", "Les Nains"));
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.Manual));

        row.ConnectedCapture!.SelectedCaptor = row.ConnectedCapture.Captors[0];

        Assert.Empty(_connected.Sent);
    }

    [Fact]
    public void Connected_PaidWithoutAmount_ZeroRansom()
    {
        var (row, _, hero) = ConnectedCaptured();
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.Accepted));

        _connected.RaiseChanged();

        Assert.True(row.IsRansomed);
        Assert.Equal("0", row.RansomAmount);
    }

    [Fact]
    public void Connected_Refused_NotRansomed()
    {
        var (row, _, hero) = ConnectedCaptured();
        row.IsRansomed = true;
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.Refused));

        _connected.RaiseChanged();

        Assert.False(row.IsRansomed);
        Assert.Equal(Loc["ConnectedCaptureRefused"], row.ConnectedCapture!.StatusText);
    }

    [Fact]
    public void Connected_Offered_TreasuryShownFromTheWarband()
    {
        var (row, _, hero) = ConnectedCaptured();
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.Offered, 30));

        _connected.RaiseChanged();

        Assert.Equal(string.Format(Loc["ConnectedCaptureTreasury"], 100, 70), row.ConnectedCapture!.TreasuryText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Connected_AnswerOnlyToAnOffer(bool pay)
    {
        var (row, vm, hero) = ConnectedCaptured();
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.AwaitingOffer));
        row.CapturedChoiceError = "x";

        await (pay ? vm.PayRansomCommand : vm.RefuseRansomCommand).ExecuteAsync(row);
        var early = (_connected.Sent.Count, row.CapturedChoiceError);
        _connected.Captures[0] = CaptureOf(hero, CaptureStatus.Offered, 30);
        await (pay ? vm.PayRansomCommand : vm.RefuseRansomCommand).ExecuteAsync(row);

        Assert.Equal((1, "x"), early);
        Assert.Equal($"Answer c1 {pay}", _connected.Sent[^1]);
        Assert.Null(row.CapturedChoiceError);
    }

    /// <summary>Tranché ailleurs que sur la ligne (fenêtre d'échange) : le message « rançon à trancher » disparaît comme
    /// après les commandes de la ligne.</summary>
    [Theory]
    [InlineData(CaptureStatus.Accepted)]
    [InlineData(CaptureStatus.Refused)]
    [InlineData(CaptureStatus.Manual)]
    public void Connected_SettledElsewhere_PendingErrorCleared(CaptureStatus settled)
    {
        var (row, vm, hero) = ConnectedCaptured();
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.Offered, 30));
        _connected.RaiseChanged();
        Assert.False(vm.CanGoNextOnInjury(row));
        var pending = row.CapturedChoiceError;

        _connected.RaiseChanged();
        var stillPending = row.CapturedChoiceError;
        _connected.Captures[0] = CaptureOf(hero, settled, 30);
        _connected.RaiseChanged();

        Assert.Equal("Répondez à la proposition, ou décidez à la table.", pending);
        Assert.Equal(pending, stillPending);
        Assert.Null(row.CapturedChoiceError);
    }

    /// <summary>Un message de saisie posé après le règlement reste quand la partie connectée change encore.</summary>
    [Fact]
    public void Connected_AlreadySettled_LaterErrorKept()
    {
        var (row, _, hero) = ConnectedCaptured();
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.Manual));
        _connected.RaiseChanged();
        row.CapturedChoiceError = "x";

        _connected.RaiseChanged();

        Assert.Equal("x", row.CapturedChoiceError);
    }

    [Fact]
    public async Task Connected_ToTableBeforeDeclaring_NothingSentButUnblocked()
    {
        var (row, vm, _) = ConnectedCaptured(new ConnectedPlayer("p3", "Léa", "Les Nains"));
        row.CapturedChoiceError = "x";

        await vm.CaptureToTableCommand.ExecuteAsync(row);

        Assert.Empty(_connected.Sent);
        Assert.Null(row.CapturedChoiceError);
        Assert.True(row.ConnectedCapture!.IsManual);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Connected_Settled_Passes()
    {
        var (row, vm, hero) = ConnectedCaptured();
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.Refused));
        _connected.RaiseChanged();

        Assert.True(vm.CanGoNextOnInjury(row));
    }

    // --- Captifs connectés, côté capteur ------------------------------------------------------------------------------

    [Fact]
    public void Held_NoneDeclared_NoSection()
    {
        Connect();
        var vm = Open([Row(Hero())]);

        Assert.False(vm.HasConnectedCaptives);
        Assert.Empty(vm.ConnectedCaptives);
    }

    [Fact]
    public void Held_UpdatedInPlace_RemovedWhenCancelled()
    {
        Connect();
        _connected.Captures.Add(Held("c2", CaptureStatus.AwaitingOffer));
        _connected.Captures.Add(Held("c3", CaptureStatus.AwaitingOffer));
        var vm = Open([Row(Hero())]);
        var kept = vm.ConnectedCaptives[0];
        kept.RansomInput = "15";

        _connected.Captures[0] = Held("c2", CaptureStatus.Offered, 15);
        _connected.Captures.RemoveAt(1);
        _connected.RaiseChanged();

        Assert.Same(kept, vm.ConnectedCaptives.Single());
        Assert.True(kept.IsOffered);
        Assert.Equal("15", kept.RansomInput);
        Assert.Equal("Marc", kept.OwnerName);
        Assert.True(vm.HasConnectedCaptives);

        _connected.Captures.Clear();
        _connected.RaiseChanged();

        Assert.False(vm.HasConnectedCaptives);
    }

    [Fact]
    public void Held_RansomPaid_NotifiesTheSession()
    {
        Connect();
        _connected.Captures.Add(Held("c2", CaptureStatus.Offered, 40));
        var vm = Open([Row(Hero())]);
        var log = new PropertyChangedLog(_session);

        _connected.Captures[0] = Held("c2", CaptureStatus.Accepted, 40);
        _connected.RaiseChanged();

        Assert.True(log.Raised(nameof(EndOfGameSession.Draft)));
        Assert.Equal(_warband.Treasury + 40, _session.Draft(DraftStage.AfterInjuries).Treasury);
    }

    [Fact]
    public async Task Held_OfferZeroAllowed_NegativeRefused()
    {
        Connect();
        _connected.Captures.Add(Held("c2", CaptureStatus.AwaitingOffer));
        var vm = Open([Row(Hero())]);
        var captive = vm.ConnectedCaptives.Single();

        captive.RansomInput = "-1";
        await vm.OfferRansomCommand.ExecuteAsync(captive);
        var negative = (captive.Error, _connected.Sent.Count);
        captive.RansomInput = "0";
        await vm.OfferRansomCommand.ExecuteAsync(captive);

        Assert.Equal((Loc["EndOfGameRollRequired"], 0), negative);
        Assert.Null(captive.Error);
        Assert.Equal(["Offer c2 0"], _connected.Sent);
    }

    [Fact]
    public async Task Held_ToTable()
    {
        Connect();
        _connected.Captures.Add(Held("c2", CaptureStatus.AwaitingOffer));
        var vm = Open([Row(Hero())]);

        await vm.CaptiveToTableCommand.ExecuteAsync(vm.ConnectedCaptives.Single());

        Assert.Equal(["Table c2"], _connected.Sent);
    }

    [Theory]
    [InlineData(CaptureStatus.AwaitingOffer, "ConnectedCaptiveOfferRequired")]
    [InlineData(CaptureStatus.Offered, "ConnectedCaptiveAwaitingAnswer")]
    public void Held_Undecided_Blocks(CaptureStatus status, string key)
    {
        Connect();
        _connected.Captures.Add(Held("c2", status, 10));
        var vm = Open([Row(Hero())]);

        Assert.False(vm.CanGoNext(StepKind.Captives));
        Assert.Equal(Loc[key], vm.ConnectedCaptives.Single().Error);
    }

    [Fact]
    public void Held_Refused_FateRequired_ThenPasses()
    {
        Connect();
        _connected.Captures.Add(Held("c2", CaptureStatus.Refused));
        _connected.Captures.Add(Held("c3", CaptureStatus.Accepted, 5));
        var vm = Open([Row(Hero())]);
        var refused = vm.ConnectedCaptives[0];

        var blocked = vm.CanGoNext(StepKind.Captives);
        refused.RefusedFate.SelectedFateLabel = FateLabel(CapturedEnemyFate.SoldToSlavers);
        vm.AutoRollConnectedSoldToSlaversCommand.Execute(refused);

        Assert.False(blocked);
        Assert.Matches("^(5|10|15|20|25|30)$", refused.RefusedFate.GoldAmount);
        Assert.True(vm.CanGoNext(StepKind.Captives));
    }

    [Fact]
    public void Held_RefusedFateChoice_NotifiesTheSession()
    {
        Connect();
        _connected.Captures.Add(Held("c2", CaptureStatus.Refused));
        var vm = Open([Row(Hero())]);
        var log = new PropertyChangedLog(_session);

        vm.ConnectedCaptives[0].RefusedFate.SelectedFateLabel = FateLabel(CapturedEnemyFate.KilledForZombie);

        Assert.True(log.Raised(nameof(EndOfGameSession.Draft)));
    }

    [Fact]
    public async Task Held_Save_PaidAndRefusedFates()
    {
        Connect();
        _connected.Captures.Add(Held("c2", CaptureStatus.Accepted, 40));
        _connected.Captures.Add(Held("c3", CaptureStatus.Refused));
        _connected.Captures.Add(Held("c4", CaptureStatus.Refused));
        _connected.Captures.Add(Held("c5", CaptureStatus.Manual));
        var vm = Open([Row(Hero())]);
        vm.ConnectedCaptives[1].RefusedFate.SelectedFateLabel = FateLabel(CapturedEnemyFate.SoldToSlavers);
        vm.ConnectedCaptives[1].RefusedFate.GoldAmount = "25";

        var (outcomes, context) = await SaveCaptivesAsync(vm);

        Assert.Equal([new CaptiveOutcome(CaptiveFate.Ransomed, 40), new CaptiveOutcome(CaptiveFate.SoldToSlavers, 25)], outcomes);
        Assert.Equal(
        [
            string.Format(Loc["HistoryConnectedCaptiveRansomedSentence"], "Grik", "Marc", 40),
            string.Format(Loc["HistoryCapturedEnemySoldSentence"], 25),
        ], context.Sentences);
    }
}

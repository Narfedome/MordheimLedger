using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

[Collection(AppTextCollection.Name)]
public partial class InjuryStepsViewModelTests
{
    private static readonly Injury LegWound = new() { Id = 101, Name = "Blessure à la jambe", Category = InjuryCategory.Hero, RollRange = "22" };
    private static readonly Injury Robbed = new() { Id = 102, Name = "Dépouillé", Category = InjuryCategory.Hero, RollRange = "36" };
    private static readonly Injury FullRecovery = new() { Id = 103, Name = "Rétablissement complet", Category = InjuryCategory.Hero, RollRange = "41-55" };
    private static readonly Injury Multiple = new() { Id = 104, Name = "Blessures multiples", Category = InjuryCategory.Hero, RollRange = "16, 21" };
    private static readonly Injury HenchmanDead = new() { Id = 110, Name = "Mort", Category = InjuryCategory.Henchman, RollRange = "1-2" };
    private static readonly Injury HenchmanRecovered = new() { Id = 111, Name = "Rétabli", Category = InjuryCategory.Henchman, RollRange = "3-6" };
    private static readonly Injury[] Injuries = [LegWound, Robbed, FullRecovery, Multiple, HenchmanDead, HenchmanRecovered];

    private static readonly WarriorArchetype Zombie = new() { Id = 40, Name = "Zombie" };
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée" };

    private readonly Warband _warband = new() { Id = 7, Name = "Les Loups", Treasury = 100 };
    private readonly FakeConnectedGame _connected = new();
    private readonly FakeEndOfGameDialogs _dialogs = new();
    private readonly FakeInjuryRoster _roster = new();
    private readonly IInjuryService _injuries;
    private readonly CallRecorder<IInjuryService> _injuryCalls;
    private readonly IPostBattleSequenceService _sequence;
    private readonly CallRecorder<IPostBattleSequenceService> _sequenceCalls;
    private EndOfGameSession _session = null!;

    public InjuryStepsViewModelTests()
    {
        (_injuries, _injuryCalls) = CallRecorder<IInjuryService>.Create();
        (_sequence, _sequenceCalls) = CallRecorder<IPostBattleSequenceService>.Create();
    }

    private static ILocalizer Loc => AppText.Instance;

    private static Warrior Hero(int id = 21, string name = "Hans") => new()
    {
        Id = id,
        Name = name,
        IsHero = true,
        Experience = 5,
        Movement = 4,
        WeaponSkill = 4,
        BallisticSkill = 3,
        Equipment = [new WarriorEquipment { Id = 501, Item = Sword }],
    };

    private static Warrior Henchmen(int id = 22, int headCount = 3, int archetypeId = 30) =>
        new() { Id = id, Name = "Gardes", HeadCount = headCount, WarriorArchetypeId = archetypeId };

    private static WarriorOutcomeRow Row(Warrior warrior) =>
        new(Loc, warrior, warrior.IsHero ? "Capitaine" : "Gardes", gainsExperience: true, injuryCatalog: Injuries);

    private InjuryStepsViewModel Open(IReadOnlyList<WarriorOutcomeRow> rows, InjuryCatalog? catalog = null, IEnumerable<Warrior>? others = null)
    {
        var warriors = rows.Select(r => r.Warrior).Concat(others ?? []).Select(WarriorDraft.From).ToList();
        _session = new EndOfGameSession(new WarbandSnapshot(_warband.Id, _warband.Treasury, 0, new List<ReserveLine>()) { Warriors = warriors });
        var vm = new InjuryStepsViewModel(_session, Loc, _dialogs, _injuries, _sequence, _connected);
        vm.Load(_warband, rows, catalog ?? new InjuryCatalog(Injuries, Archetypes(), Zombie, IsUndeadWarband: true, IsPossessedWarband: true), _roster);
        foreach (var contributor in vm.Contributors) _session.Register(contributor);
        return vm;
    }

    /// <summary>Types de bande proposés pour une Rancune, quelle que soit la langue.</summary>
    private static Func<string, Task<IReadOnlyList<WarbandArchetype>>> Archetypes(params WarbandArchetype[] archetypes) =>
        _ => Task.FromResult<IReadOnlyList<WarbandArchetype>>(archetypes);

    private WarriorDraft DraftOf(Warrior warrior, DraftStage stage = DraftStage.AfterInjuries) =>
        _session.Draft(stage).Warriors.Single(w => w.WarriorId == warrior.Id);

    private void Connect()
    {
        _connected.IsActive = true;
        _connected.LocalPlayerId = "me";
        _connected.Players = [new ConnectedPlayer("me", "Moi", "Les Loups"), new ConnectedPlayer("p2", "Marc", "Les Rats")];
    }

    private static Capture CaptureOf(Warrior warrior, CaptureStatus status, int? amount = null) =>
        new("c1", "me", "p2", warrior.Name, "Capitaine", "Les Loups", status, amount, warrior.Id);

    private static Capture Held(string id, CaptureStatus status, int? amount = null) =>
        new(id, "p2", "me", "Grik", "Coureur", "Les Rats", status, amount, 99);

    // --- Blessures ------------------------------------------------------------------------------------------------

    [Fact]
    public void Injury_MissingRoll_BlocksNext_WithMessage()
    {
        var row = Row(Hero());
        var vm = Open([row]);
        row.IsOutOfAction = true;

        var blocked = vm.CanGoNextOnInjury(row);
        var error = row.RollError;
        row.ManualRoll = "41";

        Assert.False(blocked);
        Assert.Equal(Loc["EndOfGameRollRequired"], error);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Injury_HenchmanFigure_MissingRoll_BlocksNext()
    {
        var row = Row(Henchmen());
        var vm = Open([row]);
        row.OutOfActionCount = 2;
        row.FigureInjuryRolls[0].ManualRoll = "4";

        Assert.False(vm.CanGoNextOnInjury(row));
        Assert.Equal(Loc["EndOfGameRollRequired"], row.FigureInjuryRolls[1].RollError);
    }

    [Fact]
    public void MultipleInjuries_EachSubRollResolved()
    {
        var hero = Hero();
        var row = Row(hero);
        var vm = Open([row]);
        row.IsOutOfAction = true;
        row.ManualRoll = "16";

        var countMissing = vm.CanGoNextOnInjury(row);
        var countError = row.MultipleInjuryCountError;
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[0].ManualRoll = "22";
        var subMissing = vm.CanGoNextOnInjury(row);
        var subError = row.MultipleInjuryRolls[1].RollError;
        row.MultipleInjuryRolls[1].ManualRoll = "36";

        Assert.False(countMissing);
        Assert.Equal(Loc["EndOfGameRollRequired"], countError);
        Assert.False(subMissing);
        Assert.Equal(Loc["EndOfGameRollRequired"], subError);
        Assert.True(vm.CanGoNextOnInjury(row));
        var draft = DraftOf(hero);
        Assert.Equal([Multiple.Id, LegWound.Id, Robbed.Id], draft.InjuryIds);
        Assert.Equal(hero.Movement - 1, draft.Profile.Movement);
        Assert.Empty(draft.Equipment);
    }

    [Fact]
    public void PitFight_OnlyForSoldToPits()
    {
        var hero = Hero();
        var other = Hero(23, "Otto");
        var row = Row(hero);
        var otherRow = Row(other);
        var vm = Open([row, otherRow]);
        row.IsOutOfAction = true;
        otherRow.IsOutOfAction = true;
        row.ManualRoll = "65";
        otherRow.ManualRoll = "16";
        otherRow.MultipleInjuryCountRoll = "2";
        otherRow.MultipleInjuryRolls[0].ManualRoll = "22";
        otherRow.MultipleInjuryRolls[1].ManualRoll = "65";

        var fights = vm.PitFights.ToList();
        var rerollMissing = vm.CanGoNextOnPitFight(row);
        var rerollError = row.SoldToPitsRerollRoll.Single().RollError;
        row.WonPitFight = true;

        Assert.Equal([(row, (InjurySubRollEntry?)null), (otherRow, otherRow.MultipleInjuryRolls[1])], fights);
        Assert.False(rerollMissing);
        Assert.Equal(Loc["EndOfGameRollRequired"], rerollError);
        Assert.True(vm.CanGoNextOnPitFight(row));
        Assert.Equal(7, DraftOf(hero).Experience);
        Assert.Equal(150, _session.Draft(DraftStage.AfterInjuries).Treasury);
    }

    [Fact]
    public void PitFight_LostThenSurvived_LosesEquipmentInDraft()
    {
        var hero = Hero();
        var row = Row(hero);
        Open([row]);
        row.IsOutOfAction = true;
        row.ManualRoll = "65";

        row.SoldToPitsRerollRoll.Single().ManualRoll = "41";

        Assert.Equal([FullRecovery.Id], DraftOf(hero).InjuryIds);
        Assert.Empty(DraftOf(hero).Equipment);
    }

    [Fact]
    public void HenchmanGroup_NoInjuryChip()
    {
        var group = Henchmen();
        var row = Row(group);
        var vm = Open([row]);
        row.OutOfActionCount = 2;

        row.FigureInjuryRolls[0].ManualRoll = "1";
        row.FigureInjuryRolls[1].ManualRoll = "5";

        var draft = DraftOf(group);
        Assert.Empty(draft.InjuryIds);
        Assert.Equal(2, draft.HeadCount);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public async Task PickHatredWarbandArchetype_SetsTheChosenArchetype()
    {
        var rats = new WarbandArchetype { Id = 3, Name = "Skavens" };
        var hero = Hero();
        var row = Row(hero);
        var vm = Open([row], new InjuryCatalog(Injuries, Archetypes(new WarbandArchetype { Id = 2, Name = "Nains" }, rats), null, false, false));
        _dialogs.ActionSheetChoice = _ => 1;

        await vm.PickHatredWarbandArchetypeCommand.ExecuteAsync(row);

        Assert.Equal(Loc["EndOfGameHatredPickWarbandArchetype"], _dialogs.ActionSheetTitles.Single());
        Assert.Same(rats, row.HatredTargetWarbandArchetype);
    }

    [Fact]
    public void OutOfAction_StepperBoundedByHeadCount()
    {
        var row = Row(Henchmen(headCount: 2));
        var vm = Open([row]);

        vm.DecrementOutOfActionCommand.Execute(row);
        var floor = row.OutOfActionCount;
        for (var i = 0; i < 3; i++) vm.IncrementOutOfActionCommand.Execute(row);

        Assert.Equal((0, 2), (floor, row.OutOfActionCount));
    }

    // --- Captifs -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Captive_Connected_PendingBlocksNext_TableUnblocks()
    {
        Connect();
        var hero = Hero();
        var row = Row(hero);
        var vm = Open([row]);
        row.IsOutOfAction = true;
        row.ManualRoll = "61";
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.AwaitingOffer));
        _connected.RaiseChanged();

        var pending = vm.CanGoNextOnInjury(row);
        var pendingError = row.CapturedChoiceError;
        vm.CaptureToTableCommand.Execute(row);
        row.IsRansomed = false;

        Assert.False(pending);
        Assert.Equal(Loc["ConnectedCapturePendingError"], pendingError);
        Assert.Contains("Table c1", _connected.Sent);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Captive_Connected_DeclaredToTheChosenCaptor()
    {
        Connect();
        var hero = Hero();
        var row = Row(hero);
        Open([row]);
        row.IsOutOfAction = true;

        row.ManualRoll = "61";

        Assert.Equal(["Declare 21 p2"], _connected.Sent);
    }

    [Fact]
    public void Captive_Connected_MessageWhileStepHidden_AppliedOnReturn()
    {
        Connect();
        var hero = Hero();
        var row = Row(hero);
        var vm = Open([row]);
        row.IsOutOfAction = true;
        row.ManualRoll = "61";

        // Le joueur est plus loin dans l'assistant : la réponse arrive, l'étape Blessures n'est pas affichée.
        _connected.Captures.Add(CaptureOf(hero, CaptureStatus.Accepted, 30));
        _connected.Captures.Add(Held("c2", CaptureStatus.Accepted, 40));
        _connected.RaiseChanged();

        Assert.Equal(1, _connected.ChangedSubscribers);
        Assert.True(row.IsRansomed);
        Assert.Equal("30", row.RansomAmount);
        Assert.True(vm.HasConnectedCaptives);
        Assert.Equal(WarriorStatus.Active, DraftOf(hero).Status);
        Assert.Equal(_warband.Treasury - 30 + 40, _session.Draft(DraftStage.AfterInjuries).Treasury);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Captive_Connected_Dispose_StopsListening()
    {
        Connect();
        var vm = Open([Row(Hero())]);

        vm.Dispose();

        Assert.Equal(0, _connected.ChangedSubscribers);
    }

    [Fact]
    public async Task Captive_Connected_OfferRansom_RequiresAnAmount()
    {
        Connect();
        _connected.Captures.Add(Held("c2", CaptureStatus.AwaitingOffer));
        var vm = Open([Row(Hero())]);
        var captive = vm.ConnectedCaptives.Single();

        var blocked = vm.CanGoNext(StepKind.Captives);
        captive.RansomInput = "abc";
        await vm.OfferRansomCommand.ExecuteAsync(captive);
        var invalid = captive.Error;
        captive.RansomInput = "25";
        await vm.OfferRansomCommand.ExecuteAsync(captive);

        Assert.False(blocked);
        Assert.Equal(Loc["EndOfGameRollRequired"], invalid);
        Assert.Equal(["Offer c2 25"], _connected.Sent);
    }

    [Fact]
    public void Captives_FateRequired_ThenGoldCounted()
    {
        var vm = Open([Row(Hero())]);
        vm.HasCapturedEnemies = true;
        vm.IncrementCapturedEnemyCountCommand.Execute(null);

        var blocked = vm.CanGoNext(StepKind.Captives);
        var fateError = vm.CapturedEnemies[0].FateError;
        vm.CapturedEnemies[0].SelectedFateLabel = Loc["CapturedEnemyFateSoldToSlavers"];
        vm.CapturedEnemies[0].GoldAmount = "15";
        vm.CapturedEnemies[1].SelectedFateLabel = Loc["CapturedEnemyFateRansomed"];
        vm.CapturedEnemies[1].GoldAmount = "20";

        Assert.False(blocked);
        Assert.Equal(Loc["EndOfGameChoiceRequired"], fateError);
        Assert.True(vm.CanGoNext(StepKind.Captives));
        Assert.Equal(_warband.Treasury + 35, _session.Draft(DraftStage.AfterInjuries).Treasury);
    }

    [Fact]
    public void Captives_ZombieJoinsTheGroup_SacrificeGivesTheLeaderExperience()
    {
        var leader = Hero();
        var zombies = Henchmen(30, headCount: 2, archetypeId: Zombie.Id);
        _roster.SurvivingLeader = leader;
        _roster.Henchmen = [zombies];
        var vm = Open([Row(leader)], others: [zombies]);
        vm.HasCapturedEnemies = true;
        vm.CapturedEnemyCount = 2;

        vm.CapturedEnemies[0].SelectedFateLabel = Loc["CapturedEnemyFateKilledForZombie"];
        vm.CapturedEnemies[1].SelectedFateLabel = Loc["CapturedEnemyFateSacrificedForXp"];

        Assert.Equal(3, DraftOf(zombies, DraftStage.AfterExploration).HeadCount);
        Assert.Equal(6, DraftOf(leader).Experience);
    }

    [Fact]
    public void Captives_ZombieNeverJoinsAGroupWipedOutThisGame()
    {
        var zombies = Henchmen(30, headCount: 1, archetypeId: Zombie.Id);
        var row = Row(zombies);
        _roster.Henchmen = [zombies];
        var vm = Open([row]);
        row.OutOfActionCount = 1;
        row.FigureInjuryRolls[0].ManualRoll = "1";
        vm.HasCapturedEnemies = true;
        vm.CapturedEnemyCount = 1;

        vm.CapturedEnemies[0].SelectedFateLabel = Loc["CapturedEnemyFateKilledForZombie"];

        var projected = DraftOf(zombies, DraftStage.AfterExploration);
        Assert.Equal((WarriorStatus.Dead, 1), (projected.Status, projected.HeadCount));
    }

    [Fact]
    public void Sickness_CountdownAndWell_InFinalDraft()
    {
        var temporary = new Injury { Id = 120, Name = "Blessure profonde", Category = InjuryCategory.Hero };
        var recovering = new Warrior
        {
            Id = 31,
            Name = "Kurt",
            IsHero = true,
            Status = WarriorStatus.Sick,
            SickGamesRemaining = 1,
            Injuries = [new WarriorInjury { Item = temporary, IsTemporary = true }, new WarriorInjury { Item = LegWound }],
        };
        var stillSick = new Warrior { Id = 32, Name = "Max", IsHero = true, Status = WarriorStatus.Sick, SickGamesRemaining = 2 };
        var well = Hero();
        _roster.PreviouslySick = [recovering, stillSick];
        _roster.WellSickHero = well;
        Open([Row(well)], others: [recovering, stillSick]);

        Assert.Equal(WarriorStatus.Active, DraftOf(recovering, DraftStage.Final).Status);
        Assert.Equal([LegWound.Id], DraftOf(recovering, DraftStage.Final).InjuryIds);
        Assert.Equal(WarriorStatus.Sick, DraftOf(stillSick, DraftStage.Final).Status);
        Assert.Equal(WarriorStatus.Sick, DraftOf(well, DraftStage.Final).Status);
    }

    [Fact]
    public void InjuryRecap_ListsDeathsLossesAndEquipment()
    {
        var hero = Hero();
        var group = Henchmen(headCount: 2);
        var heroRow = Row(hero);
        var groupRow = Row(group);
        var vm = Open([heroRow, groupRow]);
        heroRow.IsOutOfAction = true;
        heroRow.ManualRoll = "36";
        groupRow.OutOfActionCount = 1;
        groupRow.FigureInjuryRolls[0].ManualRoll = "1";

        var lines = vm.InjuryRecapLines.ToList();

        Assert.Equal(3, lines.Count);
        Assert.Equal(new InjuryRecapLine(hero.Name, Loc["EndOfGameInjuryRecapEquipmentLost"], true), lines[1]);
        Assert.Equal(new InjuryRecapLine(group.Name, string.Format(Loc["EndOfGameInjuryRecapFiguresLost"], 1, 1), true), lines[2]);
    }

    // --- Enregistrement -------------------------------------------------------------------------------------------

    [Fact]
    public void SaveSteps_InTheBookOrder()
    {
        var vm = Open([Row(Hero())]);

        Assert.Equal([SaveStepName.WarriorOutcomes, SaveStepName.CapturedEnemies, SaveStepName.SicknessLifecycle],
            vm.SaveSteps.Select(s => s.Name));
    }

    [Fact]
    public async Task WarriorOutcomes_ProgressionFirst_ThenInjuries_ThenFinish()
    {
        var hero = Hero();
        var row = Row(hero);
        var vm = Open([row]);
        row.IsOutOfAction = true;
        row.ManualRoll = "22";
        _injuryCalls.Returns(nameof(IInjuryService.ResolveInjuryAsync), LegWound);
        var order = new List<string>();
        vm.ApplyProgressionAsync = (r, c) =>
        {
            order.Add($"progression {r.Name} {_injuryCalls.Calls.Count}");
            c.Sentences.Add("XP");
            return Task.FromResult(true);
        };
        var context = new SaveContext { Language = "fr", FinalDraft = _session.Draft(DraftStage.Final) };

        await vm.SaveSteps.Single(s => s.Name == SaveStepName.WarriorOutcomes).RunAsync(context);

        Assert.Equal(["progression Hans 0"], order);
        Assert.Equal([nameof(IInjuryService.ResolveInjuryAsync), nameof(IInjuryService.RecordInjuryAsync), nameof(IInjuryService.FinishWarriorAsync)],
            _injuryCalls.Calls.Select(c => c.Method));
        Assert.Equal(true, _injuryCalls.CallsTo(nameof(IInjuryService.FinishWarriorAsync)).Single()[1]);
        Assert.Equal(["XP", string.Format(Loc["HistoryInjurySentence"], hero.Name, row.ResolvedInjuryText)], context.Sentences);
    }

    [Fact]
    public async Task CapturedEnemies_ConnectedFirst_ThenManual()
    {
        Connect();
        _connected.Captures.Add(Held("c2", CaptureStatus.Accepted, 40));
        var leader = Hero();
        _roster.SurvivingLeader = leader;
        var vm = Open([Row(leader)]);
        vm.HasCapturedEnemies = true;
        vm.CapturedEnemies[0].SelectedFateLabel = Loc["CapturedEnemyFateSacrificedForXp"];
        _sequenceCalls.Returns(nameof(IPostBattleSequenceService.ApplyCaptivesAsync), 1);
        var context = new SaveContext { Language = "fr", FinalDraft = _session.Draft(DraftStage.Final) };

        await vm.SaveSteps.Single(s => s.Name == SaveStepName.CapturedEnemies).RunAsync(context);

        var args = _sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.ApplyCaptivesAsync)).Single();
        Assert.Equal([new CaptiveOutcome(CaptiveFate.Ransomed, 40), new CaptiveOutcome(CaptiveFate.SacrificedForXp)], (IReadOnlyList<CaptiveOutcome>)args[1]!);
        Assert.Same(Zombie, args[3]);
        Assert.Same(leader, args[4]);
        Assert.Equal(2, context.Sentences.Count);
        Assert.Equal(string.Format(Loc["HistoryCapturedEnemySacrificedSentence"], leader.Name), context.Sentences[1]);
    }

    /// <summary>Le chef malade du Puits, puis tué en duel, reste mort.</summary>
    [Fact]
    public async Task Sickness_LeaderKilledInDuel_StaysDead()
    {
        var well = Hero();
        var row = Row(well);
        _roster.WellSickHero = well;
        var vm = Open([row]);
        _session.Register(new DelegateDraftContributor(DraftStage.AfterExploration, draft => draft.UpdateWarrior(well.Id, w => w with { Status = WarriorStatus.Dead })));
        row.IsKilledInDuel = true;
        var context = new SaveContext { Language = "fr", FinalDraft = _session.Draft(DraftStage.Final) };

        await vm.SaveSteps.Single(s => s.Name == SaveStepName.SicknessLifecycle).RunAsync(context);

        Assert.Equal(WarriorStatus.Dead, context.FinalDraft.Warriors.Single(w => w.WarriorId == well.Id).Status);
        Assert.Null(_sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.ApplySicknessAsync)).Single()[1]);
    }

    [Fact]
    public async Task SicknessLifecycle_PassesTheRosterWarriors()
    {
        var sick = new Warrior { Id = 31, Name = "Kurt", IsHero = true, Status = WarriorStatus.Sick };
        var well = Hero();
        var devoured = Hero(33, "Otto");
        _roster.PreviouslySick = [sick];
        _roster.WellSickHero = well;
        _roster.DevouredHero = devoured;
        var vm = Open([Row(well)]);
        var context = new SaveContext { Language = "fr", FinalDraft = _session.Draft(DraftStage.Final) };

        await vm.SaveSteps.Single(s => s.Name == SaveStepName.SicknessLifecycle).RunAsync(context);

        var args = _sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.ApplySicknessAsync)).Single();
        Assert.Equal([sick], (IEnumerable<Warrior>)args[0]!);
        Assert.Same(well, args[1]);
        Assert.Same(devoured, args[2]);
    }
}

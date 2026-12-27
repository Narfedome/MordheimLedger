using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

public class MercenaryStepsViewModelTests
{
    private const int FistfulRuleId = 900;

    private static readonly HiredSword Ogre = new() { Id = 3, Name = "Ogre", HireCost = 80, Upkeep = 15 };
    private static readonly SpecialRule Fistful = new() { Id = FistfulRuleId, Name = "Une Poignée d'Or" };
    private static readonly SpecialRule Gromril = new() { Id = 50, Name = "Gromril", CostMultiplier = 3, Abbreviation = "G" };
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée", Cost = 20 };
    private static readonly EquipmentItem Axe = new() { Id = 2, Name = "Hache", Cost = 5 };

    private static DramatisPersona Persona(int id, string name, string officialId) =>
        new() { Id = id, Name = name, OfficialId = officialId, SpecialRules = [Fistful] };

    /// <summary>Épée en Gromril (60 CO) puis hache (5 CO), dans la réserve d'avant la partie.</summary>
    private static ReserveLine[] SwordAndAxe() =>
    [
        new(Sword, Gromril, 1, ReserveLineOrigin.PreExisting, sourceId: 11),
        new(Axe, null, 1, ReserveLineOrigin.PreExisting, sourceId: 12),
    ];

    private readonly Warband _warband = new() { Id = 7, WarbandArchetypeId = 1, Treasury = 100 };
    private readonly List<Warrior> _engaged = new();
    private readonly FakeMercenaryRoster _roster;
    private readonly IPostBattleSequenceService _sequence;
    private readonly CallRecorder<IPostBattleSequenceService> _sequenceCalls;
    private readonly IWarbandService _warbands;
    private readonly CallRecorder<IWarbandService> _warbandCalls;
    private readonly FakeConnectedGame _connected = new();
    private readonly FakeEndOfGameDialogs _dialogs = new();
    private readonly List<DramatisPersona> _personae = new();
    private readonly List<HiredSword> _hiredSwords = new() { Ogre };
    private readonly Dictionary<int, List<EquipmentQuantityChip>> _startingEquipment = new();
    private EndOfGameSession _session = null!;

    public MercenaryStepsViewModelTests()
    {
        _roster = new FakeMercenaryRoster(_engaged);
        (_sequence, _sequenceCalls) = CallRecorder<IPostBattleSequenceService>.Create();
        (_warbands, _warbandCalls) = CallRecorder<IWarbandService>.Create();
    }

    private MercenaryStepsViewModel Open(int treasury = 100, params ReserveLine[] reserve)
    {
        _session = new EndOfGameSession(new WarbandSnapshot(_warband.Id, treasury, 0, reserve) { Warriors = _engaged.Select(WarriorDraft.From).ToList() });
        var vm = new MercenaryStepsViewModel(_session, AppText.Instance, _dialogs, _warbands, _sequence, _connected);
        vm.Load(_warband, new MercenaryCatalog(_hiredSwords, _personae, FistfulRuleId, _startingEquipment, [Sword, Axe]), _roster);
        foreach (var contributor in vm.Contributors) _session.Register(contributor);
        return vm;
    }

    private Warrior EngageHiredSword()
    {
        var warrior = new Warrior { Id = 21, Name = "Grom", HiredSwordId = Ogre.Id, IsHero = true };
        _engaged.Add(warrior);
        return warrior;
    }

    [Fact]
    public void HiredSwordUpkeep_Unanswered_BlocksNext()
    {
        EngageHiredSword();
        var vm = Open();
        var entry = vm.LivingHiredSwordUpkeepEntries.Single();

        Assert.False(vm.CanGoNext(StepKind.HiredSwords));
        Assert.NotNull(entry.ChoiceError);

        entry.SelectedChoiceLabel = entry.ChoiceLabels[1];

        Assert.Null(entry.ChoiceError);
        Assert.True(vm.CanGoNext(StepKind.HiredSwords));
    }

    [Fact]
    public async Task HiredSwordUpkeep_Refused_TreasuryUnchanged_AndLeaves()
    {
        var grom = EngageHiredSword();
        var vm = Open(treasury: 100);
        var entry = vm.LivingHiredSwordUpkeepEntries.Single();

        entry.SelectedChoiceLabel = entry.ChoiceLabels[2];
        var context = await SaveAsync(vm, SaveStepName.HiredSwordUpkeep);

        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
        var decision = Assert.Single(UpkeepDecisions());
        Assert.Equal((grom, UpkeepChoice.Refuse), (decision.Warrior, decision.Choice));
        Assert.Equal([string.Format(AppText.Instance["HistoryHiredSwordLeftSentence"], "Grom")], context.Sentences);
    }

    [Fact]
    public async Task HiredSwordUpkeep_Paid_LeavesTreasury()
    {
        var grom = EngageHiredSword();
        var vm = Open(treasury: 100);
        var entry = vm.LivingHiredSwordUpkeepEntries.Single();

        entry.SelectedChoiceLabel = entry.ChoiceLabels[1];
        await SaveAsync(vm, SaveStepName.HiredSwordUpkeep);

        Assert.Equal(85, _session.Draft(DraftStage.Final).Treasury);
        var decision = Assert.Single(UpkeepDecisions());
        Assert.Equal((grom, UpkeepChoice.PayGold, 15), (decision.Warrior, decision.Choice, decision.Cost));
    }

    /// <summary>Deux cartes « Une Poignée d'Or » dans l'ordre du catalogue : Ulli et Marquand, puis Aenur.</summary>
    private void AddFistfulCharacters()
    {
        var ulli = Persona(40, "Ulli", "dp.ulli");
        var marquand = Persona(41, "Marquand", "dp.marquand");
        ulli.PairedWithDramatisPersonaId = marquand.Id;
        marquand.PairedWithDramatisPersonaId = ulli.Id;
        marquand.IsHiddenFromSearchPicker = true;
        _personae.AddRange([ulli, marquand, Persona(42, "Aenur", "dp.aenur")]);
    }

    private static void Corrupt(FistfulOfCrownsEntry entry, int amount)
    {
        entry.WantsToRecordCorruption = true;
        entry.CorruptionAmount = amount.ToString();
    }

    [Fact]
    public void FistfulOfCrowns_NotEnoughGold_FallsBackToSeizureThenDuel()
    {
        AddFistfulCharacters();
        var vm = Open(50, SwordAndAxe());
        var (pair, aenur) = (vm.FistfulOfCrownsEntries[0], vm.FistfulOfCrownsEntries[1]);

        Corrupt(pair, 60);
        Corrupt(aenur, 80);

        Assert.True(pair.WantsEquipmentSeizure);
        Assert.Equal([Sword.Id], pair.SeizedEquipmentItems.Select(l => l.Item.Id));
        Assert.Equal(new[] { (Axe.Id, 1) }, _session.Draft(DraftStage.Final).Reserve.Lines.Select(l => (l.Item.Id, l.Quantity)));
        Assert.True(aenur.WantsDuel);
        Assert.True(vm.WantsDuel);
        Assert.Equal([aenur], vm.DuelEntries);
    }

    [Fact]
    public void FistfulOfCrowns_OnlyPaidGoldLeavesTreasury()
    {
        AddFistfulCharacters();
        var vm = Open(100, SwordAndAxe());
        var (pair, aenur) = (vm.FistfulOfCrownsEntries[0], vm.FistfulOfCrownsEntries[1]);

        Corrupt(pair, 70);
        Corrupt(aenur, 50);

        Assert.Equal(PairDebtPayment.Gold, pair.Payment);
        Assert.True(aenur.WantsEquipmentSeizure);
        Assert.Equal(30, _session.Draft(DraftStage.Final).Treasury);
        Assert.False(vm.WantsDuel);
    }

    [Fact]
    public void Connected_OnlyOpponentCharactersOffered()
    {
        _personae.AddRange([Persona(43, "Bertha", "dp.bertha"), Persona(42, "Aenur", "dp.aenur")]);
        _connected.IsActive = true;
        _connected.Opponents = [new ConnectedOpponent("Marc", new HashSet<string> { "o:dp.bertha" })];

        var vm = Open();

        var bertha = Assert.Single(vm.ActiveFistfulOfCrownsEntries);
        Assert.Equal("Bertha", bertha.Name);
        Assert.Equal(string.Format(AppText.Instance["ConnectedPairCorruptionOptionFormat"], "Bertha", "Marc"), bertha.CorruptionLabel);
    }

    private Warrior Engage(DramatisPersona persona, int id, bool isLeader = false)
    {
        var warrior = new Warrior { Id = id, Name = persona.Name, DramatisPersonaId = persona.Id, IsHero = true, IsLeader = isLeader };
        _engaged.Add(warrior);
        return warrior;
    }

    private Warrior EngageLeader()
    {
        var leader = new Warrior { Id = 1, Name = "Capitaine", IsHero = true, IsLeader = true };
        _engaged.Add(leader);
        return leader;
    }

    private static string Text(string key, params object[] args) => string.Format(AppText.Instance[key], args);

    [Fact]
    public void SaveSteps_KeepTheirOrder()
    {
        var vm = Open();

        Assert.Equal(
            [SaveStepName.ClearDramatisPersonaCooldowns, SaveStepName.WandererDepartures, SaveStepName.DramatisPersonaUpkeep,
             SaveStepName.PairEquipmentSeizure, SaveStepName.PairDuel, SaveStepName.HiredSwordUpkeep],
            vm.SaveSteps.Select(s => s.Name));
    }

    [Fact]
    public async Task ClearDramatisPersonaCooldowns_ClearsThisWarband()
    {
        var vm = Open();

        await SaveAsync(vm, SaveStepName.ClearDramatisPersonaCooldowns);

        var args = Assert.Single(_warbandCalls.CallsTo(nameof(IWarbandService.ClearAllDramatisPersonaCooldownsAsync)));
        Assert.Equal(_warband.Id, args[0]);
    }

    [Fact]
    public async Task HiredSwordUpkeep_PrepaidByFavour_NeedsNoChoice()
    {
        var grom = EngageHiredSword();
        grom.HiredSwordUpkeepPrepaid = true;
        var vm = Open();

        Assert.True(vm.CanGoNext(StepKind.HiredSwords));
        var context = await SaveAsync(vm, SaveStepName.HiredSwordUpkeep);

        var decision = Assert.Single(UpkeepDecisions());
        Assert.Equal((grom, UpkeepChoice.Prepaid, 0), (decision.Warrior, decision.Choice, decision.Cost));
        Assert.Equal([Text("HistoryHiredSwordUpkeepPrepaidSentence", "Grom")], context.Sentences);
        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
    }

    [Fact]
    public async Task HiredSwordUpkeep_DeadThisBattle_HasNoUpkeep()
    {
        var grom = EngageHiredSword();
        _roster.Dead.Add(grom);
        var vm = Open();

        Assert.False(vm.HasHiredSwordUpkeep);
        Assert.True(vm.CanGoNext(StepKind.HiredSwords));
        await SaveAsync(vm, SaveStepName.HiredSwordUpkeep);
        Assert.Empty(UpkeepDecisions());
        Assert.Contains(Ogre, vm.EligibleHiredSwords);
    }

    [Fact]
    public void HiredSwords_RecruitableOnlyIfAllowedAndNotEngaged()
    {
        var elf = new HiredSword { Id = 4, Name = "Ranger", HireCost = 40, Upkeep = 10, RestrictedToWarbandArchetypeIds = [1] };
        var dwarf = new HiredSword { Id = 5, Name = "Dwarf", HireCost = 40, Upkeep = 10, RestrictedToWarbandArchetypeIds = [2] };
        _hiredSwords.AddRange([elf, dwarf]);
        EngageHiredSword();
        var vm = Open();

        Assert.Equal([elf], vm.EligibleHiredSwords);
        Assert.True(vm.HasHiredSwordsToRecruit);
        Assert.Equal([null, elf], vm.AvailableHiredSwordRecruitOptions.Select(o => o.HiredSword));
        Assert.Equal(AppText.Instance["LibNoneOption"], vm.AvailableHiredSwordRecruitOptions[0].DisplayName);

        vm.FreeHiredSwordId = elf.Id;

        Assert.Empty(vm.AvailableHiredSwordsToRecruit);
        Assert.False(vm.HasHiredSwordsToRecruit);
        Assert.True(vm.HasAnyHiredSwordRelevance);
    }

    [Fact]
    public void HiredSwords_NothingToPayOrRecruit_StepIsIrrelevant()
    {
        _hiredSwords.Clear();
        var vm = Open();

        Assert.False(vm.HasAnyHiredSwordRelevance);
    }

    /// <summary>Garde du Corps Ogre (Support #3) : rien de fixe, puis deux Épées, deux Haches ou une Épée et une Hache.</summary>
    private static HiredSword OgreWithLoadouts() => new()
    {
        Id = 6,
        Name = "Ogre",
        HireCost = 80,
        Upkeep = 15,
        StartingEquipmentChoices = [[Sword.Id, Sword.Id], [Axe.Id, Axe.Id], [Sword.Id, Axe.Id]],
    };

    [Fact]
    public async Task NewHiredSword_WithLoadouts_HiredWithTheChosenLoadout()
    {
        _hiredSwords.Clear();
        _hiredSwords.Add(OgreWithLoadouts());
        _dialogs.LoadoutChoice = _ => 1;
        var vm = Open(treasury: 100);

        vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[1];
        vm.NewHiredSwordName = "Brok";

        Assert.Equal(1, vm.NewHiredSwordLoadout?.ChoiceIndex);
        Assert.Equal([("Ogre", (int?)null)], _dialogs.LoadoutRequests);
        await SaveAsync(vm, SaveStepName.HiredSwordUpkeep);
        var hired = _sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.HireAsync)).Single();
        Assert.Equal([Axe.Id, Axe.Id], ((IReadOnlyList<EquipmentItem>)hired[3]!).Select(e => e.Id));
    }

    [Fact]
    public void NewHiredSword_LoadoutDismissed_BackToNone()
    {
        _hiredSwords.Clear();
        _hiredSwords.Add(OgreWithLoadouts());
        var vm = Open(treasury: 100);

        vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[1];

        Assert.Null(vm.SelectedNewHiredSwordOption?.HiredSword);
        Assert.Null(vm.SelectedNewHiredSword);
        Assert.Null(vm.NewHiredSwordLoadout);
    }

    [Fact]
    public async Task NewHiredSword_ChangeLoadout_ReopensWithCurrentAndKeepsItOnDismiss()
    {
        _hiredSwords.Clear();
        _hiredSwords.Add(OgreWithLoadouts());
        _dialogs.LoadoutChoice = _ => 2;
        var vm = Open(treasury: 100);
        vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[1];

        _dialogs.LoadoutChoice = _ => null;
        await vm.ChangeNewHiredSwordLoadoutCommand.ExecuteAsync(null);

        Assert.Equal(("Ogre", (int?)2), _dialogs.LoadoutRequests[^1]);
        Assert.Equal(2, vm.NewHiredSwordLoadout?.ChoiceIndex);
        Assert.Equal(["Épée", "Hache"], vm.NewHiredSwordLoadout!.Equipment.Select(c => c.Name));
    }

    [Fact]
    public async Task NewHiredSword_NeedsNameAndGold_ThenIsHired()
    {
        var ogreAxe = new HiredSword { Id = 6, Name = "Ogre", HireCost = 80, Upkeep = 15, StartingEquipmentIds = [Axe.Id] };
        _hiredSwords.Clear();
        _hiredSwords.Add(ogreAxe);
        var vm = Open(treasury: 100);

        vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[1];

        Assert.Same(ogreAxe, vm.SelectedNewHiredSword);
        Assert.Equal(20, _session.Draft(DraftStage.Final).Treasury);
        Assert.True(vm.CanAffordNewHiredSword);
        Assert.False(vm.CanGoNext(StepKind.HiredSwords));
        Assert.Equal(AppText.Instance["LibFieldRequired"], vm.NewHiredSwordNameError);

        vm.NewHiredSwordName = "  Brok ";

        Assert.Null(vm.NewHiredSwordNameError);
        Assert.True(vm.CanGoNext(StepKind.HiredSwords));
        var context = await SaveAsync(vm, SaveStepName.HiredSwordUpkeep);
        var hire = Assert.Single(_sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.HireAsync)));
        Assert.Equal((ogreAxe, "Brok"), ((HiredSword)hire[1]!, (string)hire[2]!));
        Assert.Equal([Axe], (IEnumerable<EquipmentItem>)hire[3]!);
        Assert.Equal([Text("HistoryHiredSwordHiredSentence", "Brok", "Ogre")], context.Sentences);
    }

    [Fact]
    public void NewHiredSword_TooExpensive_BlocksNext()
    {
        var vm = Open(treasury: 50);

        vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[1];
        vm.NewHiredSwordName = "Brok";

        Assert.False(vm.CanAffordNewHiredSword);
        Assert.False(vm.CanGoNext(StepKind.HiredSwords));
        Assert.Equal(AppText.Instance["WarbandsInsufficientFundsMessage"], vm.NewHiredSwordAffordError);

        vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[0];

        Assert.Null(vm.NewHiredSwordAffordError);
        Assert.Equal(string.Empty, vm.NewHiredSwordName);
        Assert.True(vm.CanAffordNewHiredSword);
        Assert.True(vm.CanGoNext(StepKind.HiredSwords));
    }

    [Fact]
    public void NewHiredSword_OptionOutsideTheList_IsIgnored()
    {
        var vm = Open();
        var none = vm.SelectedNewHiredSwordOption;

        vm.SelectedNewHiredSwordOption = null;
        vm.SelectedNewHiredSwordOption = new HiredSwordRecruitOption("Troll", new HiredSword { Id = 99, Name = "Troll" });

        Assert.Same(none, vm.SelectedNewHiredSwordOption);
        Assert.Null(vm.SelectedNewHiredSword);
    }

    [Fact]
    public async Task DramatisPersonaUpkeep_GoldWyrdstoneAndRefusal()
    {
        var johann = new DramatisPersona { Id = 50, Name = "Johann", FeeKind = DramatisPersonaHireFeeKind.Gold, Upkeep = 20 };
        var nicodemus = new DramatisPersona { Id = 51, Name = "Nicodemus", FeeKind = DramatisPersonaHireFeeKind.Wyrdstone };
        var veskit = new DramatisPersona { Id = 52, Name = "Veskit", FeeKind = DramatisPersonaHireFeeKind.Gold, Upkeep = 30 };
        var bertha = new DramatisPersona { Id = 53, Name = "Bertha", FeeKind = DramatisPersonaHireFeeKind.None };
        _personae.AddRange([johann, nicodemus, veskit, bertha]);
        var (w1, w2, w3) = (Engage(johann, 31), Engage(nicodemus, 32), Engage(veskit, 33));
        Engage(bertha, 34);
        var vm = Open(treasury: 100);
        var entries = vm.LivingDramatisPersonaUpkeepEntries.ToList();

        Assert.Equal([w1, w2, w3], entries.Select(e => e.Warrior));
        Assert.False(vm.CanGoNext(StepKind.DramatisPersonae));
        Assert.All(entries, e => Assert.NotNull(e.ChoiceError));

        entries[0].SelectedChoiceLabel = entries[0].ChoiceLabels[1];
        entries[1].SelectedChoiceLabel = entries[1].ChoiceLabels[1];
        entries[2].SelectedChoiceLabel = entries[2].ChoiceLabels[2];

        Assert.True(vm.CanGoNext(StepKind.DramatisPersonae));
        Assert.Equal(80, _session.Draft(DraftStage.Final).Treasury);
        var context = await SaveAsync(vm, SaveStepName.DramatisPersonaUpkeep);
        Assert.Equal(
            [(w1, UpkeepChoice.PayGold, 20), (w2, UpkeepChoice.PayWyrdstone, 1), (w3, UpkeepChoice.Refuse, 30)],
            UpkeepDecisions().Select(d => (d.Warrior, d.Choice, d.Cost)));
        Assert.Equal(
            [Text("HistoryHiredSwordUpkeepPaidSentence", "Johann", 20), Text("HistoryDramatisPersonaWyrdstoneUpkeepPaidSentence", "Nicodemus"),
             Text("HistoryDramatisPersonaUpkeepRefusedSentence", "Veskit")],
            context.Sentences);
    }

    [Fact]
    public void DramatisPersonaUpkeep_DeadThisBattle_HasNoUpkeep()
    {
        var johann = new DramatisPersona { Id = 50, Name = "Johann", FeeKind = DramatisPersonaHireFeeKind.Gold, Upkeep = 20 };
        _personae.Add(johann);
        _roster.Dead.Add(Engage(johann, 31));
        var vm = Open();

        Assert.False(vm.HasDramatisPersonaeUpkeep);
        Assert.True(vm.CanGoNext(StepKind.DramatisPersonae));
    }

    [Fact]
    public async Task WandererDepartures_LivingWanderersLeave_WithCooldownWhenRequired()
    {
        var bertha = new DramatisPersona { Id = 53, Name = "Bertha", IsWanderer = true };
        var aenur = new DramatisPersona { Id = 54, Name = "Aenur", IsWanderer = true, RequiresCooldownBeforeResearch = true };
        var johann = new DramatisPersona { Id = 50, Name = "Johann" };
        var ghost = new DramatisPersona { Id = 55, Name = "Ghost", IsWanderer = true };
        _personae.AddRange([bertha, aenur, johann, ghost]);
        var w1 = Engage(bertha, 31);
        var w2 = Engage(aenur, 32);
        w2.IsHostileThisBattle = true;
        Engage(johann, 33);
        _roster.Dead.Add(Engage(ghost, 34));
        var retired = Engage(ghost, 35);
        retired.Status = WarriorStatus.Retired;
        var vm = Open();

        var context = await SaveAsync(vm, SaveStepName.WandererDepartures);

        var call = Assert.Single(_sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.DepartWanderersAsync)));
        Assert.Equal(_warband.Id, call[0]);
        Assert.Equal([(w1, (int?)null), (w2, (int?)54)],
            ((IEnumerable<WandererDeparture>)call[1]!).Select(d => (d.Warrior, d.CooldownPersonaId)));
        Assert.Equal([Text("HistoryDramatisPersonaDepartedSentence", "Bertha"), Text("HistoryDramatisPersonaCorruptedSentence", "Aenur")],
            context.Sentences);
    }

    [Fact]
    public async Task FistfulOfCrowns_GoldPayments_AreRecorded()
    {
        AddFistfulCharacters();
        var aenur = _personae[2];
        Engage(aenur, 32);
        var vm = Open(100, SwordAndAxe());
        var (pair, retained) = (vm.FistfulOfCrownsEntries[0], vm.FistfulOfCrownsEntries[1]);

        Assert.True(retained.ShowRetention);
        Corrupt(pair, 30);
        retained.RetentionAmount = "20";

        Assert.Equal(50, _session.Draft(DraftStage.Final).Treasury);
        var context = await SaveAsync(vm, SaveStepName.DramatisPersonaUpkeep);
        Assert.Equal([30, 20], _sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.PayPairAsync)).Select(a => (int)a[1]!));
        Assert.Equal([Text("HistoryPairCorruptionPaidSentence", pair.Name, 30), Text("HistoryPairRetentionPaidSentence", "Aenur", 20)],
            context.Sentences);
        Assert.Empty((await SaveAsync(vm, SaveStepName.PairEquipmentSeizure)).Sentences);
    }

    [Fact]
    public async Task FistfulOfCrowns_Seizure_IsRecordedInHistory()
    {
        AddFistfulCharacters();
        var vm = Open(0, SwordAndAxe());
        var pair = vm.FistfulOfCrownsEntries[0];

        Corrupt(pair, 30);

        var context = await SaveAsync(vm, SaveStepName.PairEquipmentSeizure);
        Assert.Equal([Text("HistoryPairEquipmentSeizedSentence", pair.Name, 60)], context.Sentences);
        Assert.Empty(_sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.PayPairAsync)));
    }

    [Fact]
    public async Task FistfulOfCrowns_DuelLost_KillsTheLeader()
    {
        AddFistfulCharacters();
        var leader = EngageLeader();
        var vm = Open(0);
        var (pair, aenur) = (vm.FistfulOfCrownsEntries[0], vm.FistfulOfCrownsEntries[1]);
        Corrupt(pair, 30);
        Corrupt(aenur, 30);

        Assert.Same(leader, vm.DuelLeader);
        Assert.True(vm.CanGoNext(StepKind.PairDuel));
        pair.WonDuel = true;
        aenur.WonDuel = false;

        Assert.True(vm.LostAnyDuel);
        Assert.Same(leader, vm.DuelLoser);
        var context = await SaveAsync(vm, SaveStepName.PairDuel);
        Assert.Equal([leader], _sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.LoseDuelAsync)).Select(a => a[0]));
        Assert.Equal([Text("HistoryPairDuelWonSentence", "Capitaine", pair.Name), Text("HistoryPairDuelLostSentence", "Capitaine", "Aenur")],
            context.Sentences);
    }

    [Fact]
    public async Task FistfulOfCrowns_DuelWon_LeaderSurvives()
    {
        AddFistfulCharacters();
        EngageLeader();
        var vm = Open(0);
        var pair = vm.FistfulOfCrownsEntries[0];
        Corrupt(pair, 30);
        pair.WonDuel = true;

        Assert.False(vm.LostAnyDuel);
        Assert.Null(vm.DuelLoser);
        await SaveAsync(vm, SaveStepName.PairDuel);
        Assert.Empty(_sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.LoseDuelAsync)));
    }

    [Fact]
    public async Task FistfulOfCrowns_NoDuel_WhenLeaderAlreadyDead()
    {
        AddFistfulCharacters();
        _roster.Dead.Add(EngageLeader());
        var vm = Open(0);
        Corrupt(vm.FistfulOfCrownsEntries[0], 30);
        vm.FistfulOfCrownsEntries[0].WonDuel = false;

        Assert.Null(vm.DuelLeader);
        Assert.Null(vm.DuelLoser);
        var context = await SaveAsync(vm, SaveStepName.PairDuel);
        Assert.Empty(context.Sentences);
    }

    [Fact]
    public void FistfulOfCrowns_AmountMissing_BlocksNext()
    {
        AddFistfulCharacters();
        var vm = Open();
        var pair = vm.FistfulOfCrownsEntries[0];

        pair.WantsToRecordCorruption = true;

        Assert.True(vm.HasFistfulOfCrownsStep);
        Assert.False(vm.CanGoNext(StepKind.PairEngagement));
        pair.CorruptionAmount = "10";
        Assert.True(vm.CanGoNext(StepKind.PairEngagement));
    }

    [Fact]
    public void FistfulOfCrowns_RecruitedThisGame_NoCorruptionOffered()
    {
        AddFistfulCharacters();
        var vm = Open();

        vm.IsPersonaRecruitedThisGame = id => id == 41;
        vm.RefreshRoster();

        Assert.Equal(["Aenur"], vm.ActiveFistfulOfCrownsEntries.Select(e => e.Name));
    }

    /// <summary>L'or disponible pour « Une Poignée d'Or » : la solde de Johann, réglée à l'étape d'avant, en sort ; la solde de Grom et
    /// l'engagement d'un Ranger viennent après et n'y touchent pas.</summary>
    [Fact]
    public void FistfulOfCrowns_BaselineCountsOnlyWhatWasPaidBefore()
    {
        AddFistfulCharacters();
        var johann = new DramatisPersona { Id = 50, Name = "Johann", FeeKind = DramatisPersonaHireFeeKind.Gold, Upkeep = 20 };
        _personae.Add(johann);
        Engage(johann, 31);
        EngageHiredSword();
        _hiredSwords.Add(new HiredSword { Id = 4, Name = "Ranger", HireCost = 40, Upkeep = 10 });
        var vm = Open(treasury: 100);
        vm.LivingDramatisPersonaUpkeepEntries.Single().SelectedChoiceLabel = AppText.Instance["EndOfGameHiredSwordPayAction"];
        vm.LivingHiredSwordUpkeepEntries.Single().SelectedChoiceLabel = AppText.Instance["EndOfGameHiredSwordPayAction"];
        vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[1];

        Assert.Equal(Text("EndOfGameDramatisPersonaeBaselineTreasuryFormat", 80), vm.DramatisPersonaeBaselineTreasuryDisplay);
        Corrupt(vm.FistfulOfCrownsEntries[0], 80);
        Assert.Equal(PairDebtPayment.Gold, vm.FistfulOfCrownsEntries[0].Payment);
        Corrupt(vm.FistfulOfCrownsEntries[0], 81);
        Assert.True(vm.FistfulOfCrownsEntries[0].WantsDuel);
    }

    /// <summary>L'Ogre coûte plus que l'or laissé par la corruption : l'épée en Gromril reste en réserve, c'est l'Ogre qui manque
    /// d'or.</summary>
    [Fact]
    public void FistfulOfCrowns_PaidInGold_NothingSeizedByALaterHire()
    {
        AddFistfulCharacters();
        var vm = Open(100, SwordAndAxe());
        Corrupt(vm.FistfulOfCrownsEntries[0], 60);

        vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[1];

        Assert.False(vm.FistfulOfCrownsEntries[0].WantsEquipmentSeizure);
        Assert.Equal([Sword.Id, Axe.Id], _session.Draft(DraftStage.Final).Reserve.Lines.Select(l => l.Item.Id));
        Assert.False(vm.CanAffordNewHiredSword);
    }

    /// <summary>Deux soldes de 15 CO pour 20 CO : chaque solde payée porte le message, qui part dès que l'or suffit.</summary>
    [Fact]
    public void HiredSwordUpkeeps_BeyondTheTreasury_BlockNext_UntilOneLeaves()
    {
        EngageHiredSword();
        _hiredSwords.Add(new HiredSword { Id = 4, Name = "Ranger", HireCost = 40, Upkeep = 15 });
        _engaged.Add(new Warrior { Id = 22, Name = "Lorn", HiredSwordId = 4, IsHero = true });
        var vm = Open(treasury: 20);
        var (grom, lorn) = (vm.HiredSwordUpkeepEntries[0], vm.HiredSwordUpkeepEntries[1]);
        grom.SelectedChoiceLabel = grom.ChoiceLabels[1];
        lorn.SelectedChoiceLabel = lorn.ChoiceLabels[1];

        Assert.False(vm.CanGoNext(StepKind.HiredSwords));
        var message = AppText.Instance["WarbandsInsufficientFundsMessage"];
        Assert.Equal((message, message), (grom.ChoiceError, lorn.ChoiceError));

        lorn.SelectedChoiceLabel = lorn.ChoiceLabels[2];
        Assert.Equal((null, null), (grom.ChoiceError, lorn.ChoiceError));
        Assert.True(vm.CanGoNext(StepKind.HiredSwords));
    }

    /// <summary>Une solde au-dessus des moyens, seule ou avec l'engagement d'un Ogre : le joueur revient vendre du matériel, le message part dès
    /// que l'or suffit, pas avant.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HiredSwords_InsufficientFunds_ClearedOnceEquipmentIsSold(bool hiresAnOgre)
    {
        _hiredSwords.Add(new HiredSword { Id = 4, Name = "Ranger", HireCost = 40, Upkeep = 15 });
        _engaged.Add(new Warrior { Id = 22, Name = "Lorn", HiredSwordId = 4, IsHero = true });
        var vm = Open(treasury: 10);
        var lorn = vm.HiredSwordUpkeepEntries.Single();
        lorn.SelectedChoiceLabel = lorn.ChoiceLabels[1];
        if (hiresAnOgre)
        {
            vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[1];
            vm.NewHiredSwordName = "Brok";
        }
        var sold = 4;
        _session.Register(new DelegateDraftContributor(DraftStage.AfterSales, draft => draft.TreasuryInput = draft.TreasuryInput with { SalesIncome = sold }));
        Assert.False(vm.CanGoNext(StepKind.HiredSwords));

        vm.RefreshTreasury();
        Assert.Equal(AppText.Instance["WarbandsInsufficientFundsMessage"], hiresAnOgre ? vm.NewHiredSwordAffordError : lorn.ChoiceError);

        sold = 500;
        _session.NotifyDecisionsChanged();
        vm.RefreshTreasury();
        Assert.Equal((null, null), (lorn.ChoiceError, vm.NewHiredSwordAffordError));
    }

    [Fact]
    public void Final_RefusedUpkeepsAndDepartingWanderers_LeaveWithoutTheirEquipment()
    {
        var grom = EngageHiredSword();
        grom.Equipment.Add(new WarriorEquipment { Id = 5, Item = Sword, Quantity = 1 });
        var johann = new DramatisPersona { Id = 50, Name = "Johann", FeeKind = DramatisPersonaHireFeeKind.Gold, Upkeep = 20 };
        var veskit = new DramatisPersona { Id = 52, Name = "Veskit", FeeKind = DramatisPersonaHireFeeKind.Gold, Upkeep = 30 };
        var bertha = new DramatisPersona { Id = 53, Name = "Bertha", IsWanderer = true };
        _personae.AddRange([johann, veskit, bertha]);
        var (paid, refused, wanderer) = (Engage(johann, 31), Engage(veskit, 33), Engage(bertha, 34));
        wanderer.Equipment.Add(new WarriorEquipment { Id = 6, Item = Axe, Quantity = 2 });
        var vm = Open();
        var hiredSword = vm.LivingHiredSwordUpkeepEntries.Single();
        hiredSword.SelectedChoiceLabel = hiredSword.ChoiceLabels[2];
        var upkeeps = vm.LivingDramatisPersonaUpkeepEntries.ToList();
        upkeeps[0].SelectedChoiceLabel = upkeeps[0].ChoiceLabels[1];
        upkeeps[1].SelectedChoiceLabel = upkeeps[1].ChoiceLabels[2];

        var final = _session.Draft(DraftStage.Final).Warriors.ToDictionary(w => w.WarriorId);

        Assert.Equal((WarriorStatus.Retired, 0), (final[grom.Id].Status, final[grom.Id].Equipment.Count));
        Assert.Equal(WarriorStatus.Active, final[paid.Id].Status);
        Assert.Equal(WarriorStatus.Retired, final[refused.Id].Status);
        Assert.Equal((WarriorStatus.Retired, 0), (final[wanderer.Id].Status, final[wanderer.Id].Equipment.Count));
        Assert.Equal(WarriorStatus.Active, _session.Draft(DraftStage.AfterRecruitment).Warriors.Single(w => w.WarriorId == grom.Id).Status);
    }

    [Fact]
    public void Final_PrepaidHiredSword_Stays()
    {
        var grom = EngageHiredSword();
        grom.HiredSwordUpkeepPrepaid = true;
        Open();

        Assert.Equal(WarriorStatus.Active, _session.Draft(DraftStage.Final).Warriors.Single().Status);
    }

    [Theory]
    [InlineData(false, WarriorStatus.Dead)]
    [InlineData(true, WarriorStatus.Active)]
    public void Final_Duel_LostKillsTheLeader(bool won, WarriorStatus expected)
    {
        AddFistfulCharacters();
        var leader = EngageLeader();
        var vm = Open(0);
        var pair = vm.FistfulOfCrownsEntries[0];
        Corrupt(pair, 30);
        pair.WonDuel = won;

        Assert.Equal(expected, _session.Draft(DraftStage.Final).Warriors.Single(w => w.WarriorId == leader.Id).Status);
    }

    [Fact]
    public void Decisions_NotifyTheSessionDraft()
    {
        EngageHiredSword();
        var vm = Open();
        var changes = new List<string?>();
        _session.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        vm.LivingHiredSwordUpkeepEntries.Single().SelectedChoiceLabel = vm.LivingHiredSwordUpkeepEntries.Single().ChoiceLabels[1];

        Assert.Contains(nameof(EndOfGameSession.Draft), changes);
    }

    private static List<string?> ChangesOf(System.ComponentModel.INotifyPropertyChanged source, Action act)
    {
        var changes = new List<string?>();
        source.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        act();
        return changes;
    }

    private string[] ChoiceLabels => [AppText.Instance["LibNoneOption"], AppText.Instance["EndOfGameHiredSwordPayAction"], AppText.Instance["WarbandsDismissHiredSwordAction"]];

    [Fact]
    public void UpkeepEntries_OfferNonePayDismiss_AndShowTheirCost()
    {
        var nicodemus = new DramatisPersona { Id = 51, Name = "Nicodemus", FeeKind = DramatisPersonaHireFeeKind.Wyrdstone };
        var johann = new DramatisPersona { Id = 50, Name = "Johann", FeeKind = DramatisPersonaHireFeeKind.Gold, Upkeep = 20 };
        _personae.AddRange([nicodemus, johann]);
        Engage(nicodemus, 31);
        Engage(johann, 32);
        EngageHiredSword();
        var vm = Open();
        var (wyrdstone, gold) = (vm.DramatisPersonaUpkeepEntries[0], vm.DramatisPersonaUpkeepEntries[1]);
        var hired = vm.HiredSwordUpkeepEntries.Single();

        Assert.Equal(ChoiceLabels, wyrdstone.ChoiceLabels);
        Assert.Equal(ChoiceLabels, hired.ChoiceLabels);
        Assert.Equal(AppText.Instance["EndOfGameCharacterWyrdstoneCostValue"], wyrdstone.UpkeepCostDisplay);
        Assert.Equal("20", gold.UpkeepCostDisplay);
        vm.CanGoNext(StepKind.DramatisPersonae);
        vm.CanGoNext(StepKind.HiredSwords);
        Assert.Equal(AppText.Instance["EndOfGameChoiceRequired"], gold.ChoiceError);
        Assert.Equal(AppText.Instance["EndOfGameChoiceRequired"], hired.ChoiceError);
    }

    [Fact]
    public void UpkeepEntries_IgnoreUnknownChoice_AndNotifyWillPay()
    {
        var johann = new DramatisPersona { Id = 50, Name = "Johann", FeeKind = DramatisPersonaHireFeeKind.Gold, Upkeep = 20 };
        _personae.Add(johann);
        Engage(johann, 31);
        EngageHiredSword();
        var vm = Open();
        var (persona, hired) = (vm.DramatisPersonaUpkeepEntries[0], vm.HiredSwordUpkeepEntries[0]);

        persona.SelectedChoiceLabel = persona.ChoiceLabels[1];
        hired.SelectedChoiceLabel = hired.ChoiceLabels[1];
        persona.SelectedChoiceLabel = null;
        hired.SelectedChoiceLabel = "Autre";
        persona.SelectedChoiceLabel = "Autre";
        hired.SelectedChoiceLabel = null;

        Assert.Equal(true, persona.WillPay);
        Assert.Equal(true, hired.WillPay);
        Assert.Contains(nameof(DramatisPersonaUpkeepEntry.WillPay), ChangesOf(persona, () => persona.SelectedChoiceLabel = persona.ChoiceLabels[2]));
        Assert.Contains(nameof(HiredSwordUpkeepEntry.WillPay), ChangesOf(hired, () => hired.SelectedChoiceLabel = hired.ChoiceLabels[2]));
        Assert.Empty(ChangesOf(hired, () => hired.SelectedChoiceLabel = hired.ChoiceLabels[2]));
        Assert.Empty(ChangesOf(persona, () => persona.SelectedChoiceLabel = persona.ChoiceLabels[2]));
        Assert.Equal(false, persona.WillPay);
    }

    [Fact]
    public void DramatisPersonaUpkeep_Choice_NotifiesTheSessionDraft()
    {
        var johann = new DramatisPersona { Id = 50, Name = "Johann", FeeKind = DramatisPersonaHireFeeKind.Gold, Upkeep = 20 };
        _personae.Add(johann);
        Engage(johann, 31);
        var vm = Open();
        var entry = vm.DramatisPersonaUpkeepEntries[0];

        Assert.Contains(nameof(EndOfGameSession.Draft), ChangesOf(_session, () => entry.SelectedChoiceLabel = entry.ChoiceLabels[1]));
    }

    [Fact]
    public void NewHiredSword_Choice_NotifiesTheSessionDraft()
    {
        var vm = Open();

        Assert.Contains(nameof(EndOfGameSession.Draft), ChangesOf(_session, () => vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[1]));
    }

    [Fact]
    public void NewHiredSword_ExactlyAffordable()
    {
        var vm = Open(treasury: 80);

        vm.SelectedNewHiredSwordOption = vm.AvailableHiredSwordRecruitOptions[1];

        Assert.True(vm.CanAffordNewHiredSword);
    }

    [Fact]
    public void HiredSword_UnknownType_HasNoUpkeepEntry()
    {
        _engaged.Add(new Warrior { Id = 22, Name = "Inconnu", HiredSwordId = 99, IsHero = true });
        var vm = Open();

        Assert.Empty(vm.HiredSwordUpkeepEntries);
    }

    [Fact]
    public async Task HiredSwordUpkeep_Paid_IsRecordedInHistory()
    {
        EngageHiredSword();
        var vm = Open();
        var entry = vm.HiredSwordUpkeepEntries[0];
        entry.SelectedChoiceLabel = entry.ChoiceLabels[1];

        var context = await SaveAsync(vm, SaveStepName.HiredSwordUpkeep);

        Assert.Equal([Text("HistoryHiredSwordUpkeepPaidSentence", "Grom", 15)], context.Sentences);
    }

    [Fact]
    public void StepsWithoutRule_AllowNext()
    {
        var vm = Open();

        Assert.True(vm.CanGoNext(StepKind.Result));
    }

    [Fact]
    public void FistfulOfCrowns_HostileCharacter_NeitherKeptNorCorrupted_DeadOneCanBeCorrupted()
    {
        AddFistfulCharacters();
        var aenur = _personae[2];
        var hostile = Engage(aenur, 32);
        hostile.IsHostileThisBattle = true;
        var vm = Open();
        var card = vm.FistfulOfCrownsEntries[1];

        Assert.False(card.ShowRetention);
        Assert.False(card.ShowCorruption);
        _roster.Dead.Add(hostile);
        Assert.False(card.ShowRetention);
        Assert.True(card.ShowCorruption);
        Assert.Equal(Text("EndOfGamePairCorruptionOptionFormat", "Aenur"), card.CorruptionLabel);
    }

    [Fact]
    public void FistfulOfCrowns_UncheckingCorruption_ClearsAmountAndError()
    {
        AddFistfulCharacters();
        var vm = Open();
        var pair = vm.FistfulOfCrownsEntries[0];
        pair.WantsToRecordCorruption = true;
        pair.CorruptionAmount = "0";

        Assert.False(vm.CanGoNext(StepKind.PairEngagement));
        Assert.Equal(AppText.Instance["EndOfGameAmountRequired"], pair.CorruptionError);
        Assert.Equal(0, pair.AmountDue);
        Assert.False(pair.IsCorruptionPaid);

        pair.WantsToRecordCorruption = false;

        Assert.Equal(string.Empty, pair.CorruptionAmount);
        Assert.Null(pair.CorruptionError);
        Assert.True(vm.CanGoNext(StepKind.PairEngagement));
    }

    [Fact]
    public void FistfulOfCrowns_EveryCardIsValidated()
    {
        AddFistfulCharacters();
        var vm = Open();
        var (pair, aenur) = (vm.FistfulOfCrownsEntries[0], vm.FistfulOfCrownsEntries[1]);
        pair.WantsToRecordCorruption = true;
        Corrupt(aenur, 10);

        Assert.False(vm.CanGoNext(StepKind.PairEngagement));
        Assert.NotNull(pair.CorruptionError);
    }

    [Fact]
    public void FistfulOfCrowns_RetentionOfZero_CostsNothing()
    {
        AddFistfulCharacters();
        Engage(_personae[2], 32);
        var vm = Open();
        var card = vm.FistfulOfCrownsEntries[1];

        card.RetentionAmount = "0";

        Assert.Equal(0, card.AmountDue);
        Assert.Equal(PairDebtPayment.None, card.Payment);
        Assert.False(vm.WantsDuel);
    }

    [Fact]
    public void FistfulOfCrowns_SeizureTakesSeveralLines_AndAnnouncesTheirValue()
    {
        AddFistfulCharacters();
        var vm = Open(0, SwordAndAxe());
        var pair = vm.FistfulOfCrownsEntries[0];

        var changes = ChangesOf(pair, () => Corrupt(pair, 62));

        Assert.True(pair.IsUnaffordable);
        Assert.Equal(65, pair.SeizedEquipmentTotalValue);
        Assert.Equal(Text("EndOfGameSeizedEquipmentTotalFormat", 65, 62), pair.SeizedEquipmentTotalDisplay);
        Assert.Empty(_session.Draft(DraftStage.Final).Reserve.Lines);
        Assert.Superset(new HashSet<string?> { nameof(FistfulOfCrownsEntry.Payment), nameof(FistfulOfCrownsEntry.IsUnaffordable),
            nameof(FistfulOfCrownsEntry.WantsEquipmentSeizure), nameof(FistfulOfCrownsEntry.WantsDuel), nameof(FistfulOfCrownsEntry.SeizedEquipmentItems),
            nameof(FistfulOfCrownsEntry.SeizedEquipmentTotalValue), nameof(FistfulOfCrownsEntry.SeizedEquipmentTotalDisplay) }, changes.ToHashSet());
    }

    [Fact]
    public void FistfulOfCrowns_PaidInGold_IsAffordable_AndForgetsTheDuel()
    {
        AddFistfulCharacters();
        var vm = Open(0);
        var pair = vm.FistfulOfCrownsEntries[0];
        Corrupt(pair, 30);
        pair.WonDuel = true;

        Assert.False(pair.IsDuelLost);
        pair.CorruptionAmount = "";
        pair.WantsToRecordCorruption = false;

        Assert.False(pair.IsUnaffordable);
        Assert.False(pair.WonDuel);
        Assert.True(pair.IsDuelLost);
    }

    [Fact]
    public void FistfulOfCrowns_NoLongerActive_CostsNothing()
    {
        AddFistfulCharacters();
        var vm = Open(100);
        Corrupt(vm.FistfulOfCrownsEntries[0], 30);

        vm.IsPersonaRecruitedThisGame = id => id == 40;
        var changes = ChangesOf(vm.FistfulOfCrownsEntries[0], vm.RefreshRoster);

        Assert.True(vm.HasFistfulOfCrownsStep);
        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
        Assert.Superset(new HashSet<string?> { nameof(FistfulOfCrownsEntry.ShowCorruption), nameof(FistfulOfCrownsEntry.ShowRetention),
            nameof(FistfulOfCrownsEntry.IsActive) }, changes.ToHashSet());
    }

    [Fact]
    public void FistfulOfCrowns_DuelOpponents_CarryTheirStartingEquipment()
    {
        AddFistfulCharacters();
        var chips = new List<EquipmentQuantityChip>();
        _startingEquipment[40] = chips;
        var vm = Open();

        Assert.Same(chips, vm.FistfulOfCrownsEntries[0].DuelOpponents[0].Equipment);
        Assert.Empty(vm.FistfulOfCrownsEntries[0].DuelOpponents[1].Equipment);
    }

    [Fact]
    public void RefreshRoster_NotifiesWhatDependsOnTheRoster()
    {
        var vm = Open();

        var changes = ChangesOf(vm, vm.RefreshRoster);

        Assert.Superset(new HashSet<string?> { nameof(vm.LivingHiredSwordUpkeepEntries), nameof(vm.LivingDramatisPersonaUpkeepEntries),
            nameof(vm.HasHiredSwordUpkeep), nameof(vm.HasFistfulOfCrownsStep), nameof(vm.ActiveFistfulOfCrownsEntries), nameof(vm.DuelLeader) },
            changes.ToHashSet());
    }

    [Fact]
    public void RefreshTreasury_NotifiesWhatDependsOnTheTreasury()
    {
        var vm = Open();

        var changes = ChangesOf(vm, vm.RefreshTreasury);

        Assert.Superset(new HashSet<string?> { nameof(vm.WantsDuel), nameof(vm.DuelEntries), nameof(vm.LostAnyDuel),
            nameof(vm.DramatisPersonaeBaselineTreasuryDisplay), nameof(vm.CanAffordNewHiredSword) }, changes.ToHashSet());
    }

    private async Task<SaveContext> SaveAsync(MercenaryStepsViewModel vm, SaveStepName name)
    {
        var context = new SaveContext { Language = "fr", FinalDraft = _session.Draft(DraftStage.Final) };
        await vm.SaveSteps.Single(s => s.Name == name).RunAsync(context);
        return context;
    }

    private List<UpkeepDecision> UpkeepDecisions() =>
        _sequenceCalls.CallsTo(nameof(IPostBattleSequenceService.ApplyUpkeepAsync)).SelectMany(a => (IReadOnlyList<UpkeepDecision>)a[1]!).ToList();
}

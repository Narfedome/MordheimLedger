using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Groupe Recrutement : vétérans, renvois, Héros et Hommes de main recrutés. La bande a un Champion et un groupe de
/// trois Lanciers (2 XP) armés d'une épée et d'une dague.</summary>
[Collection(AppTextCollection.Name)]
public partial class RecruitmentStepsViewModelTests
{
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée", Cost = 10, Category = EquipmentCategory.MeleeWeapon };
    private static readonly EquipmentItem Dagger = new() { Id = 2, Name = "Dague", Cost = 2, Category = EquipmentCategory.MeleeWeapon, IsFreeDagger = true };
    private static readonly SpecialRule Gromril = new() { Id = 50, Name = "Gromril", CostMultiplier = 4, Abbreviation = "G" };

    private static readonly WarriorArchetype Champion = new() { Id = 10, Name = "Champion", Cost = 35, IsHero = true, MaxCount = 2, EquipmentListId = 5 };
    private static readonly WarriorArchetype Mutant = new()
    {
        Id = 11,
        Name = "Mutant",
        Cost = 25,
        IsHero = true,
        CanBuyMutations = true,
        MustStartWithMutation = true,
    };
    private static readonly WarriorArchetype Spearman = new() { Id = 20, Name = "Lancier", Cost = 25, EquipmentListId = 6 };

    private readonly Warband _warband = new() { Id = 7, WarbandArchetypeId = 3 };
    private readonly WarriorOutcomeRow _karl = Row(new Warrior { Id = 1, Name = "Karl", IsHero = true, WarriorArchetypeId = Champion.Id });
    private readonly WarriorOutcomeRow _spearmen = Row(new Warrior
    {
        Id = 2,
        Name = "Lances",
        WarriorArchetypeId = Spearman.Id,
        HeadCount = 3,
        Experience = 2,
        Equipment = [new WarriorEquipment { Id = 21, Item = Sword, Quantity = 1 }, new WarriorEquipment { Id = 22, Item = Dagger, Quantity = 1 }],
    });
    private readonly List<WarriorOutcomeRow> _rows;
    private readonly FakeRecruitmentRoster _roster = new();
    private readonly FakeEndOfGameDialogs _dialogs = new();
    private readonly IRosterChangeService _rosterChanges;
    private readonly CallRecorder<IRosterChangeService> _rosterCalls;
    private readonly ILeaderSuccessionService _leaderSuccession;
    private readonly CallRecorder<ILeaderSuccessionService> _leaderCalls;
    private readonly IWarbandService _warbands;
    private readonly CallRecorder<IWarbandService> _warbandCalls;
    private readonly WarbandArchetype _warbandArchetype = new() { Id = 3, Name = "Mercenaires", MaxWarriors = 15 };
    private readonly List<WarriorArchetype> _otherTypes = new();
    private int? _spearmanMaxCount;
    private Func<WarriorNameSlot, IReadOnlyList<EquipmentPick>> _recruitedWith = slot => slot.Equipment;
    private EndOfGameSession _session = null!;

    public RecruitmentStepsViewModelTests()
    {
        _rows = [_karl, _spearmen];
        (_rosterChanges, _rosterCalls) = CallRecorder<IRosterChangeService>.Create();
        (_leaderSuccession, _leaderCalls) = CallRecorder<ILeaderSuccessionService>.Create();
        (_warbands, _warbandCalls) = CallRecorder<IWarbandService>.Create();
    }

    private static WarriorOutcomeRow Row(Warrior warrior) => new(AppText.Instance, warrior, "Type", warrior.GainsExperience);

    private static ReserveLine InReserve(EquipmentItem item, int quantity, int sourceId, SpecialRule? material = null) =>
        new(item, material, quantity, ReserveLineOrigin.PreExisting, sourceId: sourceId);

    private RecruitmentStepsViewModel Open(int treasury = 200, params ReserveLine[] reserve)
    {
        _roster.ActiveWarriors.AddRange(_rows.Select(r => r.Warrior));
        _session = new EndOfGameSession(new WarbandSnapshot(_warband.Id, treasury, 0, reserve) { Warriors = _roster.ActiveWarriors.Select(WarriorDraft.From).ToList() });
        var vm = new RecruitmentStepsViewModel(_session, AppText.Instance, _dialogs, _rosterChanges, _leaderSuccession, _warbands);
        foreach (var row in _rows) row.RegisterIn(_session);
        _session.Register(vm.DismissalContributor);
        foreach (var contributor in vm.Contributors) _session.Register(contributor);
        // Comme l'assistant : une décision relit ce qui dépend du solde.
        _session.PropertyChanged += (_, _) => vm.RefreshTreasury();
        var spearman = new WarriorArchetype
        {
            Id = Spearman.Id,
            Name = Spearman.Name,
            Cost = Spearman.Cost,
            EquipmentListId = Spearman.EquipmentListId,
            MaxCount = _spearmanMaxCount,
        };
        vm.Load(_warband, _rows, new RecruitmentCatalog(_warbandArchetype, [Champion, Mutant, spearman, .. _otherTypes]), _roster, slot => _recruitedWith(slot));
        return vm;
    }

    private static WarriorRecruitRow RowOf(RecruitmentStepsViewModel vm, WarriorArchetype archetype) =>
        vm.RecruitRows.Single(r => r.Archetype.Id == archetype.Id);

    private int FinalTreasury => _session.Draft(DraftStage.Final).Treasury;

    /// <summary>Deux recrues pour les Lanciers : une épée de la réserve, l'autre achetée 10 CO, les dagues gratuites (une par
    /// figurine) ; 2 × 25 CO de recrutement et 2 × 2 CO par point d'expérience du groupe.</summary>
    [Fact]
    public void TopUp_ReserveFirst_ThenBought()
    {
        var vm = Open(200, InReserve(Sword, 1, sourceId: 11));
        vm.VeteranExperienceRoll = "7";
        var topUp = vm.ExistingHenchmanTopUps.Single();

        vm.IncrementHenchmanTopUpCommand.Execute(topUp);
        vm.IncrementHenchmanTopUpCommand.Execute(topUp);

        Assert.Equal((50, 8, 1, 68), (topUp.Breakdown.RecruitmentCost, topUp.Breakdown.SurchargeCost, topUp.Breakdown.StashItemsUsed, topUp.Breakdown.Total));
        Assert.Equal([new HenchmanEquipmentCostLine("Épée", 2, 10, 1), new HenchmanEquipmentCostLine("Dague", 2, 0, 0)], topUp.Breakdown.EquipmentLines);
        Assert.Equal(132, FinalTreasury);
        Assert.Empty(_session.Draft(DraftStage.AfterRecruitment).Reserve.Lines);
        Assert.Equal("5/∞", topUp.CountDisplay);
    }
}

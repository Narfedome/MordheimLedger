using System.Collections.ObjectModel;
using System.ComponentModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Groupe Recrutement de la Fin de partie : vétérans disponibles (StepKind.AvailableVeterans), renvois
/// (StepKind.DismissWarriors), nouveau chef (StepKind.LeaderSuccession), Héros recrutés (StepKind.RecruitHeroesCount, puis une étape RecruitHeroDetail par Héros), renfort
/// des groupes de la bande (StepKind.RecruitVeteranTopUp) et nouveaux groupes d'Hommes de main (StepKind.RecruitHenchmenCount,
/// RecruitHenchmenEquipment, RecruitHenchmenNames).
///
/// Les recrues ne sont que des brouillons (<see cref="WarriorRecruitRow"/>) jusqu'à Terminer. Contribue l'équipement des renvoyés
/// au stade BeforeSales, ce que les recrues prennent dans la réserve et les guerriers renvoyés, renforcés ou recrutés au stade
/// AfterRecruitment, et le coût des recrues au stade Final.</summary>
public sealed partial class RecruitmentStepsViewModel : StepsViewModel, ITradingRecruits
{
    private readonly IRosterChangeService _rosterChanges;
    private readonly ILeaderSuccessionService _leaderSuccession;
    private readonly IWarbandService _warbands;
    private Warband? _warband;
    private IReadOnlyList<WarriorOutcomeRow> _rows = [];
    private RecruitmentCatalog _catalog = RecruitmentCatalog.Empty;
    private IRecruitmentRoster _roster = EmptyRoster.Instance;
    private Func<WarriorNameSlot, IReadOnlyList<EquipmentPick>> _recruitedWith = slot => slot.Equipment;

    public RecruitmentStepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs, IRosterChangeService rosterChanges,
        ILeaderSuccessionService leaderSuccession, IWarbandService warbands)
        : base(session, loc, dialogs)
    {
        _rosterChanges = rosterChanges;
        _leaderSuccession = leaderSuccession;
        _warbands = warbands;
    }

    /// <summary>Pose la bande, le catalogue et les guerriers engagés ; construit les lignes de recrutement et de renfort. Une seule
    /// fois, à l'ouverture. <paramref name="recruitedWith"/> rend l'équipement avec lequel un Héros a été recruté, avant
    /// Réallouer (groupe Commerce).</summary>
    public void Load(Warband warband, IReadOnlyList<WarriorOutcomeRow> rows, RecruitmentCatalog catalog, IRecruitmentRoster roster,
        Func<WarriorNameSlot, IReadOnlyList<EquipmentPick>> recruitedWith)
    {
        _warband = warband;
        _rows = rows;
        _catalog = catalog;
        _roster = roster;
        _recruitedWith = recruitedWith;
        foreach (var archetype in catalog.WarriorArchetypes)
            RecruitRows.Add(new WarriorRecruitRow(archetype, Loc));
        foreach (var row in RecruitRows)
            row.ExternalHeadCount = ExistingCountForArchetype(row.Archetype.Id);
        LoadHenchmanTopUps();
        foreach (var row in rows)
            row.PropertyChanged += OnWarriorChanged;
    }

    private void OnWarriorChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Annoncé à chaque renvoi (DismissCount), à chaque mort et à chaque promotion.
        if (e.PropertyName == nameof(WarriorOutcomeRow.EffectiveDismissCount)) RefreshDepartures();
    }

    private Warband Warband => _warband ?? throw new InvalidOperationException("RecruitmentStepsViewModel.Load n'a pas été appelé.");

    public WarbandArchetype WarbandArchetype => _catalog.WarbandArchetype;

    /// <summary>Réserve consommée par les recrues, guerriers changés ou créés, puis coût. L'équipement rendu par les renvoyés passe par
    /// <see cref="DismissalContributor"/>.</summary>
    public override IEnumerable<IDraftContributor> Contributors =>
    [
        new DelegateDraftContributor(DraftStage.AfterRecruitment, draft => ConsumeReserve(draft.Reserve)),
        new DelegateDraftContributor(DraftStage.AfterRecruitment, ContributeWarriors),
        new DelegateDraftContributor(DraftStage.Final, ContributeCosts),
    ];

    public override bool CanGoNext(StepKind kind) => kind switch
    {
        StepKind.AvailableVeterans => Require(!int.TryParse(VeteranExperienceRoll, out _), () => VeteranExperienceRollError = Loc["EndOfGameRollRequired"]),
        StepKind.RecruitVeteranTopUp => !IsTreasuryBlocked && !IsVeteranBudgetExceeded,
        StepKind.RecruitHenchmenEquipment => !IsTreasuryBlocked,
        StepKind.RecruitHenchmenNames => ValidateHenchmenNames(),
        _ => true,
    };

    // --- Lignes et effectifs ------------------------------------------------------------------------------------------

    /// <summary>Un type de guerrier recrutable par ligne, Héros et Hommes de main.</summary>
    public ObservableCollection<WarriorRecruitRow> RecruitRows { get; } = new();

    public IEnumerable<WarriorRecruitRow> HeroRecruitRows => RecruitRows.Where(r => r.IsHero);

    public IEnumerable<WarriorRecruitRow> HenchmanRecruitRows => RecruitRows.Where(r => !r.IsHero);

    /// <summary>Types de Héros recrutés : une étape Détail par recrue.</summary>
    public IEnumerable<WarriorRecruitRow> RecruitedHeroRows => HeroRecruitRows.Where(r => r.Count > 0);

    public IEnumerable<WarriorRecruitRow> RecruitedHenchmanRows => HenchmanRecruitRows.Where(r => r.Count > 0);

    private IEnumerable<HenchmanGroupDraft> NewHenchmanGroups => HenchmanRecruitRows.SelectMany(r => r.HenchmanGroupDrafts);

    /// <summary>Effectif projeté de la bande et son maximum, « 12/15 » (« ∞ » sans maximum).</summary>
    public string RecruitmentRosterCountDisplay => $"{TotalHeadCount}/{WarbandArchetype.MaxWarriors?.ToString() ?? "∞"}";

    /// <summary>Effectif de la bande après ce recrutement, comparé à MaxWarriors.</summary>
    private int TotalHeadCount => RosterHeadCount(_ => true) + RecruitRows.Sum(r => r.Count) + LivingHenchmanTopUps.Sum(t => t.AddCount)
        + _roster.JoinedHeadCount;

    /// <summary>Figurines déjà dans la bande, malades comprises, sans les morts de la bataille ni les renvoyés. Un promu de la
    /// partie, qui n'a pas encore son guerrier, est compté avec son groupe, sauf dévoré par la Fosse. Francs-Tireurs et
    /// Dramatis Personae ne comptent pas dans les maximums du livre.</summary>
    private int RosterHeadCount(Func<Warrior, bool> filter) => _roster.ActiveWarriors
        .Where(w => !w.IsHiredSword && !w.IsDramatisPersona && filter(w))
        .Sum(w => _rows.FirstOrDefault(r => ReferenceEquals(r.Warrior, w)) is { } row ? row.SurvivingHeadCount - row.EffectiveDismissCount : w.HeadCount)
        - _roster.PromotedHeroRows.Count(r => r.IsDead && filter(r.Warrior));

    /// <summary>Effectif de ce type dans la bande avant les recrues, comparé à MaxCount.</summary>
    private int ExistingCountForArchetype(int warriorArchetypeId) =>
        RosterHeadCount(w => w.WarriorArchetypeId == warriorArchetypeId) + _roster.JoinedCountFor(warriorArchetypeId);

    /// <summary>Le même, recrues comprises : nouveaux guerriers et renforts des groupes.</summary>
    private int HeadCountForArchetype(int warriorArchetypeId) => ExistingCountForArchetype(warriorArchetypeId)
        + RecruitRows.Where(r => r.Archetype.Id == warriorArchetypeId).Sum(r => r.Count)
        + LivingHenchmanTopUps.Where(t => t.WarriorArchetypeId == warriorArchetypeId).Sum(t => t.AddCount);

    // --- Trésorerie ---------------------------------------------------------------------------------------------------

    private int RemainingTreasury => Session.Draft(DraftStage.Final).Treasury;

    public string RecruitmentTreasuryDisplay => string.Format(Loc["EndOfGameRareItemTreasuryFormat"], RemainingTreasury);

    /// <summary>Un solde négatif bloque Suivant sur les étapes qui dépensent.</summary>
    public bool IsTreasuryBlocked => RemainingTreasury < 0;

    private void ContributeCosts(WarbandDraft draft)
    {
        var served = ServedReservePicks();
        draft.TreasuryInput = draft.TreasuryInput with
        {
            HeroRecruitsCost = HeroRecruitRows.Sum(r => r.Count * r.Cost),
            HeroEquipmentCost = RecruitedHeroes.Sum(slot => OutfitCost(slot, served)),
            HenchmanRecruitmentCost = PlanTopUps().Sum(plan => BreakdownOf(plan.Key, plan.Value).Total)
                + NewHenchmanGroups.Sum(g => GroupCost(g, served)),
        };
    }

    /// <summary>Équipement et mutations d'un Héros recruté (livre : « + the cost of mutations »).</summary>
    private int OutfitCost(WarriorNameSlot slot, IReadOnlySet<EquipmentPick> served) =>
        _recruitedWith(slot).Sum(p => RecruitPicks.Cost(p, served)) + MutationPricing.TotalCost(slot.Mutations);

    /// <summary>Recrutement, équipement et mutations d'un nouveau groupe : chaque figurine paie les siens.</summary>
    private static int GroupCost(HenchmanGroupDraft group, IReadOnlySet<EquipmentPick> served) =>
        group.Count * (group.Row.Cost + group.Equipment.Sum(p => RecruitPicks.Cost(p, served)) + MutationPricing.TotalCost(group.Mutations));

    // --- Réserve ------------------------------------------------------------------------------------------------------

    /// <summary>Les renforts, puis les Héros recrutés (un exemplaire) et les nouveaux groupes (un par figurine). Rend les choix
    /// réellement servis par la réserve (voir <see cref="RecruitPicks"/>).</summary>
    private HashSet<EquipmentPick> ConsumeReserve(ReserveCollection reserve)
    {
        foreach (var plan in PlanTopUps().Values.SelectMany(p => p))
            reserve.ConsumeUpTo(plan.Equipment.Item.Id, plan.Equipment.MaterialRule?.Id, plan.FromStash);

        var heroPicks = RecruitedHeroes.SelectMany(_recruitedWith).Select(p => (p, 1));
        var groupPicks = NewHenchmanGroups.SelectMany(g => g.Equipment.Select(p => (p, g.Count)));
        return RecruitPicks.TakeFromReserve(reserve, heroPicks.Concat(groupPicks));
    }

    /// <summary>Choix des recrues que la réserve sert en ce moment.</summary>
    private HashSet<EquipmentPick> ServedReservePicks() => ConsumeReserve(Session.Draft(DraftStage.AfterSales).Reserve);

    // --- Relectures ---------------------------------------------------------------------------------------------------

    /// <summary>Le brouillon ou l'étape a changé : ce qui dépend du solde se relit (le « + » des types à recruter compris), comme le coût
    /// des renforts, qui suit la réserve et les ventes, l'équipement rendu, qui suit les objets
    /// consommés, et les messages sur le chef et la limite de Héros, qui dépendent des morts.</summary>
    public void RefreshTreasury()
    {
        OnPropertyChanged(nameof(IsTreasuryBlocked));
        OnPropertyChanged(nameof(RecruitmentTreasuryDisplay));
        OnPropertyChanged(nameof(RecoveredDismissedEquipmentChips));
        RefreshLeaderRecruitment();
        RefreshHeroLimit();
        RefreshHenchmanTopUps();
        RefreshCanIncrement();
    }

    /// <summary>Qui est encore dans la bande a pu changer : relu aussi à chaque changement d'étape.</summary>
    public void RefreshRoster()
    {
        OnPropertyChanged(nameof(LivingHenchmanTopUps));
        OnPropertyChanged(nameof(HasExistingHenchmanGroups));
        OnPropertyChanged(nameof(DismissibleWarriorRows));
    }

    /// <summary>L'effectif maximum et la trésorerie dépendent de toutes les lignes : chacune relit son compteur et son « + ». Les
    /// étapes de recrutement apparaissent et disparaissent avec RecruitedHeroRows et RecruitedHenchmanRows, toujours annoncées
    /// ensemble.</summary>
    private void RefreshEligibility()
    {
        OnPropertyChanged(nameof(RecruitedHeroRows));
        OnPropertyChanged(nameof(RecruitedHenchmanRows));
        OnPropertyChanged(nameof(RecruitmentRosterCountDisplay));
        RefreshLeaderRecruitment();
        RefreshHeroLimit();
        foreach (var row in RecruitRows)
            row.ExternalHeadCount = HeadCountForArchetype(row.Archetype.Id) - row.Count;
        RefreshCanIncrement();
    }

    private void RefreshCanIncrement()
    {
        var treasury = RemainingTreasury;
        foreach (var row in RecruitRows)
            row.CanIncrement = CanRecruit(row, treasury);
    }

    private bool CanRecruit(WarriorRecruitRow row, int treasury) => RecruitmentRules.CanRecruit(HeadCountForArchetype(row.Archetype.Id),
        row.Archetype.MaxCount, TotalHeadCount, WarbandArchetype.MaxWarriors, isExistingWarband: false, treasury, row.Cost);

    /// <summary>Avant <see cref="Load"/> : personne.</summary>
    private sealed class EmptyRoster : IRecruitmentRoster
    {
        public static readonly EmptyRoster Instance = new();

        public IReadOnlyList<Warrior> ActiveWarriors => [];

        public int JoinedHeadCount => 0;

        public int JoinedCountFor(int warriorArchetypeId) => 0;

        public string RoleNameOf(Warrior warrior) => string.Empty;

        public Warrior? SurvivingLeader => null;

        public Warrior? LeaderDeadThisGame => null;

        public IEnumerable<WarriorOutcomeRow> PromotedHeroRows => [];

        public int PromotedDraftIdOf(WarriorOutcomeRow promotedRow) => 0;
    }
}

using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Exchange;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Groupe Mercenaires de la Fin de partie : soldes des Dramatis Personae (StepKind.DramatisPersonae), « Une
/// Poignée d'Or » (StepKind.PairEngagement), duel avec le meneur (StepKind.PairDuel), soldes et engagement des
/// Francs-Tireurs (StepKind.HiredSwords).
///
/// Contribue au stade BeforeSales du brouillon : or des soldes et de l'engagement, or réellement versé pour « Une Poignée
/// d'Or », lignes de réserve cédées. Le règlement d'« Une Poignée d'Or » (or, saisie, duel) ne lit que le brouillon
/// d'AfterExploration (un contributeur ne lit qu'un stade antérieur au sien) : l'or disponible y est la trésorerie avec les
/// gains de la partie, moins les soldes des Dramatis Personae, réglées juste avant ; la réserve à saisir, celle d'avant les
/// ventes. Les Francs-Tireurs viennent après : si l'or leur manque, c'est leur étape qui refuse, le règlement ne change pas.</summary>
public sealed partial class MercenaryStepsViewModel : StepsViewModel
{
    private readonly IWarbandService _warbands;
    private readonly IPostBattleSequenceService _sequence;
    private readonly IConnectedGame _connected;
    private readonly IDraftContributor _contributor;
    private readonly IDraftContributor _rosterChanges;
    private Warband? _warband;
    private MercenaryCatalog _catalog = MercenaryCatalog.Empty;
    private IMercenaryRoster _roster = EmptyRoster.Instance;
    private bool _settling;

    public MercenaryStepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs, IWarbandService warbands,
        IPostBattleSequenceService sequence, IConnectedGame connected)
        : base(session, loc, dialogs)
    {
        _warbands = warbands;
        _sequence = sequence;
        _connected = connected;
        _contributor = new DelegateDraftContributor(DraftStage.BeforeSales, Contribute);
        _rosterChanges = new DelegateDraftContributor(DraftStage.Final, ContributeRosterChanges);
    }

    /// <summary>Pose la bande, le catalogue et les guerriers, puis construit les cartes de soldes et d'« Une Poignée
    /// d'Or ». Une seule fois, à l'ouverture ; le règlement suit au premier <see cref="RefreshTreasury"/>.</summary>
    public void Load(Warband warband, MercenaryCatalog catalog, IMercenaryRoster roster)
    {
        _warband = warband;
        _catalog = catalog;
        _roster = roster;
        BuildHiredSwordUpkeepEntries();
        BuildDramatisPersonaUpkeepEntries();
        BuildFistfulOfCrownsEntries();
    }

    private Warband Warband => _warband ?? throw new InvalidOperationException("MercenaryStepsViewModel.Load n'a pas été appelé.");

    public override IEnumerable<IDraftContributor> Contributors => [_contributor, _rosterChanges];

    public override bool CanGoNext(StepKind kind) => kind switch
    {
        StepKind.HiredSwords => ValidateHiredSwordsStep(),
        StepKind.DramatisPersonae => ValidateDramatisPersonaeStep(),
        StepKind.PairEngagement => ValidatePairEngagementStep(),
        _ => true,
    };

    /// <summary>Le roster vivant ou les recrutements de personnages ont changé : soldes, cartes et chef du duel se relisent.</summary>
    public void RefreshRoster()
    {
        foreach (var entry in FistfulOfCrownsEntries) entry.Refresh();
        OnPropertyChanged(nameof(LivingHiredSwordUpkeepEntries));
        OnPropertyChanged(nameof(LivingDramatisPersonaUpkeepEntries));
        OnPropertyChanged(nameof(HasHiredSwordUpkeep));
        OnPropertyChanged(nameof(HasFistfulOfCrownsStep));
        OnPropertyChanged(nameof(ActiveFistfulOfCrownsEntries));
        OnPropertyChanged(nameof(DuelLeader));
    }

    /// <summary>Le brouillon a changé : règle de nouveau « Une Poignée d'Or » et relit ce qui dépend du solde.</summary>
    public void RefreshTreasury()
    {
        if (_settling) return;
        _settling = true;
        try
        {
            var outcomes = Settle(Session.Draft(DraftStage.AfterExploration), AmountsDue());
            for (var i = 0; i < FistfulOfCrownsEntries.Count; i++) FistfulOfCrownsEntries[i].ApplyOutcome(outcomes[i]);
        }
        finally
        {
            _settling = false;
        }
        if (!IsTreasuryBlocked) ClearInsufficientFunds();
        OnPropertyChanged(nameof(WantsDuel));
        OnPropertyChanged(nameof(DuelEntries));
        OnPropertyChanged(nameof(LostAnyDuel));
        OnPropertyChanged(nameof(DramatisPersonaeBaselineTreasuryDisplay));
        OnPropertyChanged(nameof(CanAffordNewHiredSword));
    }

    /// <summary>Une décision du groupe a changé : règlement recalculé, puis les lecteurs du brouillon sont prévenus.</summary>
    private void DecisionsChanged()
    {
        RefreshTreasury();
        Session.NotifyDecisionsChanged();
    }

    private void Contribute(WarbandDraft draft)
    {
        var amounts = AmountsDue();
        var outcomes = Settle(Session.Draft(DraftStage.AfterExploration), amounts);
        var paid = amounts.Where((_, i) => outcomes[i].Payment == PairDebtPayment.Gold).Sum();
        draft.TreasuryInput = WithPersonaUpkeep(draft.TreasuryInput) with
        {
            FistfulOfCrownsPaid = paid,
            HiredSwordUpkeep = LivingHiredSwordUpkeepEntries.Select(e => new UpkeepLine(e.UpkeepCost, e.WillPay == true)).ToList(),
            NewHiredSwordHireCost = SelectedNewHiredSword?.HireCost ?? 0,
        };
        // Nicodemus : sa solde est un éclat, hors du règlement en or.
        draft.Wyrdstone -= LivingDramatisPersonaUpkeepEntries.Where(e => e is { WillPay: true, IsWyrdstoneFee: true }).Sum(e => e.UpkeepCost);
        // Lignes d'avant la partie (réserve d'AfterExploration = celle de l'ouverture) : une pile entière par ligne.
        foreach (var line in outcomes.SelectMany(o => o.SeizedLines))
            draft.Reserve.RemoveSource(line.SourceId!.Value);
    }

    /// <summary>Effectif, comme l'écriture : vagabonds repartis et soldes refusées (Retired, sans
    /// leur équipement, WarriorDepartureService), meneur tué par le premier duel perdu ; puis le Franc-Tireur engagé, avec son
    /// équipement de départ.</summary>
    private void ContributeRosterChanges(WarbandDraft draft)
    {
        var leaving = _roster.EngagedWarriors.Where(IsDepartingWanderer)
            .Concat(LivingDramatisPersonaUpkeepEntries.Where(e => e.WillPay != true).Select(e => e.Warrior))
            .Concat(LivingHiredSwordUpkeepEntries.Where(e => !e.IsPrepaidFree && e.WillPay != true).Select(e => e.Warrior));
        foreach (var warrior in leaving)
            draft.UpdateWarrior(warrior.Id, w => w with { Status = WarriorStatus.Retired, Equipment = [] });
        if (DuelLoser is { } loser)
            draft.UpdateWarrior(loser.Id, w => w with { Status = WarriorStatus.Dead });
        if (SelectedNewHiredSword is not { } hiredSword) return;
        draft.Warriors.Add(WarriorDraft.From(hiredSword.ToWarrior(NewHiredSwordName.Trim())) with
        {
            WarriorId = CreatedWarriorDraftIds.HiredSword,
            Equipment = NewHiredSwordEquipment(hiredSword).GroupBy(i => i.Id).Select(g => (g.Key, (int?)null, g.Count())).ToList(),
        });
    }

    /// <summary>Équipement de départ du Franc-Tireur engagé, lot au choix compris.</summary>
    private List<EquipmentItem> NewHiredSwordEquipment(HiredSword hiredSword) =>
        HiredSwordLoadouts.StartingEquipment(hiredSword, NewHiredSwordLoadout?.ChoiceIndex, _catalog.Equipment);

    /// <summary>Or des soldes payées aux Dramatis Personae ; une solde en pierre magique ne compte pas (PostBattleTreasury).</summary>
    private PostBattleTreasuryInput WithPersonaUpkeep(PostBattleTreasuryInput input) => input with
    {
        DramatisPersonaUpkeep = LivingDramatisPersonaUpkeepEntries.Select(e => new UpkeepLine(e.UpkeepCost, e.WillPay == true, e.IsWyrdstoneFee)).ToList(),
    };

    // --- Francs-Tireurs (StepKind.HiredSwords) ------------------------------------------------------------------

    /// <summary>Solde de chaque Franc-Tireur engagé, une carte par guerrier, construites une fois à l'ouverture. La solde
    /// se règle après chaque bataille ou il quitte la bande.</summary>
    public ObservableCollection<HiredSwordUpkeepEntry> HiredSwordUpkeepEntries { get; } = new();

    /// <summary>Un Franc-Tireur mort cette bataille n'a plus de solde à payer (ni à refuser : le refus le retirerait de la
    /// base au lieu de le laisser Mort).</summary>
    public IEnumerable<HiredSwordUpkeepEntry> LivingHiredSwordUpkeepEntries => HiredSwordUpkeepEntries.Where(e => !_roster.IsDead(e.Warrior));

    public bool HasHiredSwordUpkeep => LivingHiredSwordUpkeepEntries.Any();

    /// <summary>Franc-Tireur offert par l'Exploration (« Une Faveur Rendue »), posé par elle : jamais proposé deux
    /// fois dans la même Fin de partie.</summary>
    public int? FreeHiredSwordId { get; set; }

    /// <summary>Francs-Tireurs permis à cette bande (sans restriction, ou restreints à elle), moins les types déjà engagés
    /// et vivants - un type mort ou parti redevient recrutable. Base commune des deux sélecteurs (celui-ci et le
    /// Franc-Tireur offert par l'Exploration).</summary>
    public List<HiredSword> EligibleHiredSwords => _catalog.HiredSwords
        .Where(h => h.RestrictedToWarbandArchetypeIds.Count == 0 || h.RestrictedToWarbandArchetypeIds.Contains(Warband.WarbandArchetypeId))
        .Where(h => !_roster.EngagedWarriors.Any(w => !_roster.IsDead(w) && w.HiredSwordId == h.Id))
        .ToList();

    /// <summary>Recrutement payant : sans le Franc-Tireur offert par l'Exploration.</summary>
    public List<HiredSword> AvailableHiredSwordsToRecruit => EligibleHiredSwords.Where(h => h.Id != FreeHiredSwordId).ToList();

    /// <summary>« Aucun » en premier (HiredSword null) plutôt qu'un sélecteur vide.</summary>
    public List<HiredSwordRecruitOption> AvailableHiredSwordRecruitOptions =>
        new List<HiredSwordRecruitOption> { new(Loc["LibNoneOption"], null) }
            .Concat(AvailableHiredSwordsToRecruit.Select(h => new HiredSwordRecruitOption(h.Name, h)))
            .ToList();

    private HiredSwordRecruitOption? selectedNewHiredSwordOption;

    /// <summary>Le sélecteur est lié TwoWay : au réattachement d'une vue d'étape mise en cache, il peut remonter un null
    /// transitoire qui effacerait le choix. Toute valeur absente d'AvailableHiredSwordRecruitOptions est ignorée.</summary>
    public HiredSwordRecruitOption? SelectedNewHiredSwordOption
    {
        get => selectedNewHiredSwordOption;
        set
        {
            if (value is null || !AvailableHiredSwordRecruitOptions.Contains(value)) return;
            if (!SetProperty(ref selectedNewHiredSwordOption, value)) return;
            SelectedNewHiredSword = value.HiredSword;
            NewHiredSwordLoadout = null;
            if (value.HiredSword is { StartingEquipmentChoices.Count: > 0 } hiredSword) _ = AskNewHiredSwordLoadoutAsync(hiredSword);
        }
    }

    /// <summary>Lot d'équipement du Franc-Tireur choisi ci-dessus (s'il en a) - null sinon.</summary>
    [ObservableProperty]
    private HiredSwordLoadoutPick? newHiredSwordLoadout;

    /// <summary>Juste après le choix d'un Franc-Tireur qui a des lots : ✕ revient à « Aucun », comme s'il n'avait pas été
    /// choisi.</summary>
    private async Task AskNewHiredSwordLoadoutAsync(HiredSword hiredSword)
    {
        var loadout = await Dialogs.ChooseHiredSwordLoadoutAsync(hiredSword, _catalog.Equipment, null);
        if (SelectedNewHiredSword != hiredSword) return;
        if (loadout is null) SelectedNewHiredSwordOption = AvailableHiredSwordRecruitOptions[0];
        else NewHiredSwordLoadout = loadout;
    }

    /// <summary>« Changer l'équipement » : rouvre le choix du lot ; ✕ garde l'actuel.</summary>
    [RelayCommand]
    private async Task ChangeNewHiredSwordLoadout()
    {
        if (SelectedNewHiredSword is not { } hiredSword) return;
        var loadout = await Dialogs.ChooseHiredSwordLoadoutAsync(hiredSword, _catalog.Equipment, NewHiredSwordLoadout?.ChoiceIndex);
        if (loadout is not null && SelectedNewHiredSword == hiredSword) NewHiredSwordLoadout = loadout;
    }

    /// <summary>L'étape Francs-Tireurs n'apparaît que s'il y a une solde à régler ou un Franc-Tireur à recruter.</summary>
    public bool HasAnyHiredSwordRelevance => HasHiredSwordUpkeep || AvailableHiredSwordsToRecruit.Count > 0;

    public bool HasHiredSwordsToRecruit => AvailableHiredSwordsToRecruit.Count > 0;

    [ObservableProperty]
    private HiredSword? selectedNewHiredSword;

    partial void OnSelectedNewHiredSwordChanged(HiredSword? value)
    {
        NewHiredSwordAffordError = null;
        if (value is null) NewHiredSwordName = string.Empty;
        DecisionsChanged();
    }

    [ObservableProperty]
    private string newHiredSwordName = string.Empty;

    partial void OnNewHiredSwordNameChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) NewHiredSwordNameError = null;
    }

    [ObservableProperty]
    private string? newHiredSwordNameError;

    [ObservableProperty]
    private string? newHiredSwordAffordError;

    /// <summary>Le coût d'engagement est déjà dans le brouillon final : il suffit que son solde, toutes dépenses de la Fin
    /// de partie comprises, ne passe pas sous zéro.</summary>
    public bool CanAffordNewHiredSword => SelectedNewHiredSword is null || !IsTreasuryBlocked;

    private bool IsTreasuryBlocked => Session.Draft(DraftStage.Final).Treasury < 0;

    private void BuildHiredSwordUpkeepEntries()
    {
        foreach (var warrior in _roster.EngagedWarriors.Where(w => w.IsHiredSword))
        {
            var hiredSword = _catalog.HiredSwords.FirstOrDefault(h => h.Id == warrior.HiredSwordId);
            if (hiredSword is null) continue;
            var entry = new HiredSwordUpkeepEntry(warrior, hiredSword, Loc);
            entry.PropertyChanged += OnUpkeepChoiceChanged;
            HiredSwordUpkeepEntries.Add(entry);
        }
        SelectedNewHiredSwordOption = AvailableHiredSwordRecruitOptions[0];
    }

    private void OnUpkeepChoiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(HiredSwordUpkeepEntry.SelectedChoiceLabel)) return;
        // Une solde de moins peut suffire à payer le reste : le manque d'or se revérifie au prochain Suivant.
        ClearInsufficientFunds();
        DecisionsChanged();
    }

    /// <summary>Sous une solde payée, le seul message possible est le manque d'or.</summary>
    private void ClearInsufficientFunds()
    {
        foreach (var entry in PaidHiredSwordUpkeepEntries) entry.ChoiceError = null;
        NewHiredSwordAffordError = null;
    }

    private bool ValidateHiredSwordsStep()
    {
        var valid = true;
        foreach (var entry in LivingHiredSwordUpkeepEntries.Where(e => e.HasChoice))
            valid &= Require(entry.WillPay is null, () => entry.ChoiceError = Loc["EndOfGameChoiceRequired"]);

        if (SelectedNewHiredSword is not null)
        {
            valid &= Require(string.IsNullOrWhiteSpace(NewHiredSwordName), () => NewHiredSwordNameError = Loc["LibFieldRequired"]);
            valid &= Require(!CanAffordNewHiredSword, () => NewHiredSwordAffordError = Loc["WarbandsInsufficientFundsMessage"]);
        }
        else
        {
            foreach (var entry in PaidHiredSwordUpkeepEntries)
                valid &= Require(IsTreasuryBlocked, () => entry.ChoiceError = Loc["WarbandsInsufficientFundsMessage"]);
        }
        return valid;
    }

    private IEnumerable<HiredSwordUpkeepEntry> PaidHiredSwordUpkeepEntries => LivingHiredSwordUpkeepEntries.Where(e => e.WillPay == true);

    // --- Dramatis Personae (StepKind.DramatisPersonae) -----------------------------------------------------------

    /// <summary>Solde de chaque Dramatis Persona engagé à frais récurrents : en or (Upkeep renseigné) ou en pierre
    /// magique. Ceux d'« Une Poignée d'Or » se règlent à part.</summary>
    public ObservableCollection<DramatisPersonaUpkeepEntry> DramatisPersonaUpkeepEntries { get; } = new();

    public IEnumerable<DramatisPersonaUpkeepEntry> LivingDramatisPersonaUpkeepEntries => DramatisPersonaUpkeepEntries.Where(e => !_roster.IsDead(e.Warrior));

    public bool HasDramatisPersonaeUpkeep => LivingDramatisPersonaUpkeepEntries.Any();

    private DramatisPersona? PersonaOf(Warrior warrior) => _catalog.DramatisPersonae.FirstOrDefault(p => p.Id == warrior.DramatisPersonaId);

    private void BuildDramatisPersonaUpkeepEntries()
    {
        foreach (var warrior in _roster.EngagedWarriors.Where(w => w.IsDramatisPersona))
        {
            var persona = PersonaOf(warrior);
            var hasGoldUpkeep = persona is { FeeKind: DramatisPersonaHireFeeKind.Gold, Upkeep: not null };
            var hasWyrdstoneUpkeep = persona?.FeeKind == DramatisPersonaHireFeeKind.Wyrdstone;
            if (persona is null || !(hasGoldUpkeep || hasWyrdstoneUpkeep)) continue;
            var entry = new DramatisPersonaUpkeepEntry(warrior, persona, Loc);
            entry.PropertyChanged += OnUpkeepChoiceChanged;
            DramatisPersonaUpkeepEntries.Add(entry);
        }
    }

    private bool ValidateDramatisPersonaeStep()
    {
        var valid = true;
        foreach (var entry in LivingDramatisPersonaUpkeepEntries)
            valid &= Require(entry.WillPay is null, () => entry.ChoiceError = Loc["EndOfGameChoiceRequired"]);
        return valid;
    }

    /// <summary>Vagabond qui repart après la bataille (Bertha, Aenur, Ulli et Marquand) : engagé, encore en vie.</summary>
    public bool IsDepartingWanderer(Warrior warrior) =>
        warrior.IsDramatisPersona && !_roster.IsDead(warrior) && warrior.Status is not (WarriorStatus.Dead or WarriorStatus.Retired)
        && PersonaOf(warrior) is { IsWanderer: true };

    // --- Une Poignée d'Or (StepKind.PairEngagement) -------------------------------------------------------------

    /// <summary>Une carte par personnage ou duo portant « Une Poignée d'Or » (Core.Rules.FistfulOfCrownsRules) : corruption
    /// s'il n'est pas dans la bande, rétention s'il y est. Règlement dans l'ordre des cartes
    /// (Core.Rules.PairDebtRules.SettleInOrder).</summary>
    public List<FistfulOfCrownsEntry> FistfulOfCrownsEntries { get; private set; } = new();

    public IEnumerable<FistfulOfCrownsEntry> ActiveFistfulOfCrownsEntries => FistfulOfCrownsEntries.Where(e => e.IsActive);

    public bool HasFistfulOfCrownsStep => FistfulOfCrownsEntries.Any(e => e.IsActive);

    /// <summary>Personnage engagé par une recherche « Personnage spécial » réussie de cette Fin de partie, posé par l'assistant :
    /// sa corruption n'est pas proposée.</summary>
    public Func<int, bool> IsPersonaRecruitedThisGame { get; set; } = _ => false;

    /// <summary>Or disponible pour « Une Poignée d'Or » : trésorerie avec les gains de la partie (brouillon
    /// d'AfterExploration), moins les soldes des Dramatis Personae.</summary>
    public string DramatisPersonaeBaselineTreasuryDisplay =>
        string.Format(Loc["EndOfGameDramatisPersonaeBaselineTreasuryFormat"], Baseline(Session.Draft(DraftStage.AfterExploration)));

    private int Baseline(WarbandDraft afterExploration) => PostBattleTreasury.BeforeFistfulOfCrowns(WithPersonaUpkeep(afterExploration.TreasuryInput));

    private List<int> AmountsDue() => FistfulOfCrownsEntries.Select(e => e.IsActive ? e.AmountDue : 0).ToList();

    private List<PairDebtOutcome<ReserveLine>> Settle(WarbandDraft afterExploration, IReadOnlyList<int> amounts) =>
        PairDebtRules.SettleInOrder(amounts, Baseline(afterExploration), afterExploration.Reserve.Lines, line => line.SellValue);

    private void BuildFistfulOfCrownsEntries()
    {
        // Partie connectée : corruption proposée seulement pour un personnage qu'un adversaire aligne, avec le nom du
        // joueur. Une entrée Personnalisée n'a pas de clé officielle : elle n'est pas reconnue chez l'adversaire.
        var opponents = _connected.IsActive ? _connected.Opponents : null;
        string? HolderOf(FistfulOfCrownsGroup group) => opponents is null ? null
            : new[] { group.Primary, group.Partner }
                .Select(p => p?.OfficialId is { } id
                    ? opponents.FirstOrDefault(o => o.DramatisPersonaKeys.Contains(CatalogEntry.OfficialPrefix + id))?.PlayerName
                    : null)
                .FirstOrDefault(name => name is not null);

        FistfulOfCrownsEntries = FistfulOfCrownsRules.Groups(_catalog.DramatisPersonae, _catalog.FistfulOfCrownsRuleId).Select(group =>
        {
            var owned = _roster.EngagedWarriors.Where(w => w.DramatisPersonaId is { } id && group.Contains(id)).ToList();
            var duelOpponents = new[] { group.Primary, group.Partner }.OfType<DramatisPersona>()
                .Select(p => new DuelOpponentDisplay(p, _catalog.DramatisPersonaStartingEquipment.GetValueOrDefault(p.Id) ?? new()))
                .ToList();
            return new FistfulOfCrownsEntry(group, owned, _roster.IsDead, duelOpponents, IsBeingRecruited, OnFistfulOfCrownsChanged, Loc,
                isConnected: opponents is not null, heldBy: HolderOf(group));
        }).ToList();
    }

    private bool IsBeingRecruited(FistfulOfCrownsGroup group) =>
        IsPersonaRecruitedThisGame(group.Primary.Id) || (group.Partner is { } partner && IsPersonaRecruitedThisGame(partner.Id));

    private void OnFistfulOfCrownsChanged()
    {
        if (_settling) return;
        DecisionsChanged();
    }

    private bool ValidatePairEngagementStep()
    {
        var valid = true;
        foreach (var entry in ActiveFistfulOfCrownsEntries) valid &= entry.Validate();
        return valid;
    }

    // --- Duel avec le meneur (StepKind.PairDuel) ----------------------------------------------------------------

    /// <summary>Le chef de la bande, s'il est engagé et encore en vie avant le duel ; null sinon (la carte reste vide).</summary>
    public Warrior? DuelLeader => _roster.EngagedWarriors.FirstOrDefault(w => w.IsLeader && !_roster.IsDeadBeforeDuel(w));

    /// <summary>Cartes qui finissent en duel : un duel par personnage ou duo impayé.</summary>
    public List<FistfulOfCrownsEntry> DuelEntries => ActiveFistfulOfCrownsEntries.Where(e => e.WantsDuel).ToList();

    public bool WantsDuel => DuelEntries.Count > 0;

    /// <summary>Le meneur meurt s'il perd un seul de ses duels.</summary>
    public bool LostAnyDuel => DuelEntries.Any(e => !e.WonDuel);

    /// <summary>Le meneur tué en duel, null s'il n'y a pas de duel perdu.</summary>
    public Warrior? DuelLoser => WantsDuel && LostAnyDuel ? DuelLeader : null;

    // --- Enregistrement --------------------------------------------------------------------------------------------

    public override IEnumerable<SaveStep> SaveSteps =>
    [
        // Lève d'abord les délais de re-recherche d'avant (le sélecteur de cette Fin de partie les a déjà exclus) :
        // avant les départs, qui en posent de nouveaux.
        new(SaveStepName.ClearDramatisPersonaCooldowns, _ => _warbands.ClearAllDramatisPersonaCooldownsAsync(Warband.Id)),
        new(SaveStepName.WandererDepartures, c => ApplyWandererDeparturesAsync(c.Sentences)),
        new(SaveStepName.DramatisPersonaUpkeep, c => ApplyDramatisPersonaUpkeepAsync(c.Sentences)),
        new(SaveStepName.PairEquipmentSeizure, c =>
        {
            ApplyPairEquipmentSeizure(c.Sentences);
            return Task.CompletedTask;
        }),
        new(SaveStepName.PairDuel, c => ApplyPairDuelAsync(c.Sentences)),
        new(SaveStepName.HiredSwordUpkeep, c => ApplyHiredSwordUpkeepAsync(c.Sentences)),
    ];

    /// <summary>Vagabonds engagés dans cette bataille : ils repartent tous (un personnage recruté pendant cette Fin de
    /// partie n'est pas engagé, il reste pour la prochaine). Un personnage rendu hostile part avec une autre phrase.</summary>
    private async Task ApplyWandererDeparturesAsync(List<string> sentences)
    {
        var departures = new List<WandererDeparture>();
        foreach (var warrior in _roster.EngagedWarriors.Where(IsDepartingWanderer))
        {
            var persona = PersonaOf(warrior)!;
            departures.Add(new WandererDeparture(warrior, persona.RequiresCooldownBeforeResearch ? persona.Id : null));
            sentences.Add(string.Format(warrior.IsHostileThisBattle ? Loc["HistoryDramatisPersonaCorruptedSentence"] : Loc["HistoryDramatisPersonaDepartedSentence"], warrior.Name));
        }
        await _sequence.DepartWanderersAsync(Warband.Id, departures);
    }

    /// <summary>Soldes des Dramatis Personae (or ou pierre magique ; refusée = il quitte la bande), puis l'or versé pour
    /// « Une Poignée d'Or » (seulement les paiements réglés en or : saisie et duel couvrent toute la dette).</summary>
    private async Task ApplyDramatisPersonaUpkeepAsync(List<string> sentences)
    {
        var decisions = new List<UpkeepDecision>();
        foreach (var entry in LivingDramatisPersonaUpkeepEntries)
        {
            var warrior = entry.Warrior;
            if (entry.WillPay == true && entry.IsWyrdstoneFee)
            {
                decisions.Add(new UpkeepDecision(warrior, UpkeepChoice.PayWyrdstone, entry.UpkeepCost));
                sentences.Add(string.Format(Loc["HistoryDramatisPersonaWyrdstoneUpkeepPaidSentence"], warrior.Name));
            }
            else if (entry.WillPay == true)
            {
                decisions.Add(new UpkeepDecision(warrior, UpkeepChoice.PayGold, entry.UpkeepCost));
                sentences.Add(string.Format(Loc["HistoryHiredSwordUpkeepPaidSentence"], warrior.Name, entry.UpkeepCost));
            }
            else
            {
                decisions.Add(new UpkeepDecision(warrior, UpkeepChoice.Refuse, entry.UpkeepCost));
                sentences.Add(string.Format(Loc["HistoryDramatisPersonaUpkeepRefusedSentence"], warrior.Name));
            }
        }
        await _sequence.ApplyUpkeepAsync(Warband, decisions);

        foreach (var entry in ActiveFistfulOfCrownsEntries.Where(e => e.Payment == PairDebtPayment.Gold))
        {
            await _sequence.PayPairAsync(Warband, entry.AmountDue);
            sentences.Add(entry.IsCorruptionPaid
                ? string.Format(Loc["HistoryPairCorruptionPaidSentence"], entry.Name, entry.AmountDue)
                : string.Format(Loc["HistoryPairRetentionPaidSentence"], entry.Name, entry.AmountDue));
        }
    }

    /// <summary>« Céder du matériel » : les lignes cédées sortent de la réserve par le brouillon (écrite par la SaveStep
    /// Reserve) ; ici, seulement la phrase d'Historique.</summary>
    private void ApplyPairEquipmentSeizure(List<string> sentences)
    {
        foreach (var entry in ActiveFistfulOfCrownsEntries.Where(e => e.WantsEquipmentSeizure && e.SeizedEquipmentItems.Count > 0))
            sentences.Add(string.Format(Loc["HistoryPairEquipmentSeizedSentence"], entry.Name, entry.SeizedEquipmentTotalValue));
    }

    /// <summary>Duels dans l'ordre des cartes : le premier perdu tue le meneur (sans jet de Blessure), les suivants n'ont
    /// pas lieu.</summary>
    private async Task ApplyPairDuelAsync(List<string> sentences)
    {
        if (!WantsDuel || DuelLeader is not { } leader) return;
        foreach (var entry in DuelEntries)
        {
            if (entry.WonDuel)
            {
                sentences.Add(string.Format(Loc["HistoryPairDuelWonSentence"], leader.Name, entry.Name));
                continue;
            }
            sentences.Add(string.Format(Loc["HistoryPairDuelLostSentence"], leader.Name, entry.Name));
            await _sequence.LoseDuelAsync(leader);
            return;
        }
    }

    /// <summary>Soldes des Francs-Tireurs (payée, refusée = il quitte la bande et perd son XP, déjà réglée par « Une Faveur
    /// Rendue »), puis l'engagement du nouveau Franc-Tireur avec son équipement de départ.</summary>
    private async Task ApplyHiredSwordUpkeepAsync(List<string> sentences)
    {
        var decisions = new List<UpkeepDecision>();
        foreach (var entry in LivingHiredSwordUpkeepEntries)
        {
            var warrior = entry.Warrior;
            if (entry.IsPrepaidFree)
            {
                decisions.Add(new UpkeepDecision(warrior, UpkeepChoice.Prepaid, 0));
                sentences.Add(string.Format(Loc["HistoryHiredSwordUpkeepPrepaidSentence"], warrior.Name));
            }
            else if (entry.WillPay == true)
            {
                decisions.Add(new UpkeepDecision(warrior, UpkeepChoice.PayGold, entry.UpkeepCost));
                sentences.Add(string.Format(Loc["HistoryHiredSwordUpkeepPaidSentence"], warrior.Name, entry.UpkeepCost));
            }
            else
            {
                decisions.Add(new UpkeepDecision(warrior, UpkeepChoice.Refuse, entry.UpkeepCost));
                sentences.Add(string.Format(Loc["HistoryHiredSwordLeftSentence"], warrior.Name));
            }
        }
        await _sequence.ApplyUpkeepAsync(Warband, decisions);

        if (SelectedNewHiredSword is { } hiredSword)
        {
            var name = NewHiredSwordName.Trim();
            await _sequence.HireAsync(Warband, hiredSword, name, NewHiredSwordEquipment(hiredSword));
            sentences.Add(string.Format(Loc["HistoryHiredSwordHiredSentence"], name, hiredSword.Name));
        }
    }

    /// <summary>Avant Load : aucun guerrier.</summary>
    private sealed class EmptyRoster : IMercenaryRoster
    {
        public static readonly EmptyRoster Instance = new();

        public IReadOnlyList<Warrior> EngagedWarriors => [];

        public bool IsDead(Warrior warrior) => false;

        public bool IsDeadBeforeDuel(Warrior warrior) => false;
    }
}

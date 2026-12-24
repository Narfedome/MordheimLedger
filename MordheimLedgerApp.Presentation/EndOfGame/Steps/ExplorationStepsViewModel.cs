using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Groupe Exploration de la Fin de partie (séquence d'après-bataille, « Revenus » - voir Core.Rules.ExplorationChart
/// et Models.Library.ExplorationResult/ExplorationOutcome) : le jet (StepKind.ExplorationRoll, dés en plus, relance et
/// ajustement d'un dé - partial Effects) et le résultat déclenché par les doubles, triples… (StepKind.ExplorationResult) :
/// sous-jet, test de caractéristique, double au 2D6, branche au choix, objet bonus, choix réservés aux Héros (partial
/// Grants), lignes à seuils indépendants (partial IndependentOutcomes). La résolution des règles (quelle Outcome
/// s'applique) vit dans Core.Rules.ExplorationOutcomeResolver, testée ; ce ViewModel ne fait qu'orchestrer les saisies.
///
/// Puis la vente de pierre magique (StepKind.WyrdstoneSale - partial WyrdstoneSale).
///
/// Contribue au stade AfterExploration l'or et la pierre magique trouvés et leur vente, le coût du prisonnier équipé, les
/// guerriers gagnés (prisonnier, Hommes de main et Franc-Tireur offerts) et l'XP d'Exploration des Héros (celle d'un promu est contribuée par le groupe Progression, avec sa promotion) ; au stade
/// BeforeSales les objets trouvés, versés dans la réserve après les sorties d'avant-Exploration (« Céder du matériel »,
/// paiement en objet) qui ne portent que sur la réserve d'avant la bataille. Ses écritures de Terminer sont dans le partial Save.</summary>
public sealed partial class ExplorationStepsViewModel : StepsViewModel
{
    private readonly IExplorationRewardService _rewards;
    private readonly IPostBattleSequenceService _sequence;
    private Warband? _warband;
    private IReadOnlyList<WarriorOutcomeRow> _rows = [];
    private ExplorationCatalog _catalog = ExplorationCatalog.Empty;
    private IExplorationRoster? _roster;

    /// <summary>Repris de la bande à l'ouverture : rappel du Traînard (dé en plus à écarter) et de l'Entrée des
    /// Catacombes (relance permanente), jamais consommés pendant l'assistant.</summary>
    private bool _pendingExplorationBonusDie;
    private bool _hasCatacombReroll;

    public ExplorationStepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs,
        IExplorationRewardService rewards, IPostBattleSequenceService sequence)
        : base(session, loc, dialogs)
    {
        _rewards = rewards;
        _sequence = sequence;
        _afterExploration = new DelegateDraftContributor(DraftStage.AfterExploration, ContributeAfterExploration);
        _reserveItems = new DelegateDraftContributor(DraftStage.BeforeSales, ContributeReserveItems);
    }

    public void Load(Warband warband, IReadOnlyList<WarriorOutcomeRow> rows, ExplorationCatalog catalog, IExplorationRoster roster)
    {
        _warband = warband;
        _rows = rows;
        _catalog = catalog;
        _roster = roster;
        _pendingExplorationBonusDie = warband.PendingExplorationBonusDie;
        _hasCatacombReroll = warband.HasCatacombReroll;
        foreach (var row in rows)
            row.PropertyChanged += OnHeroRowChanged;
    }

    /// <summary>Le reste à répartir suit l'XP répartie de chaque Héros, promus compris.</summary>
    private void OnHeroRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WarriorOutcomeRow.DistributedExplorationExperience))
            OnPropertyChanged(nameof(DistributedExperienceRemaining));
    }

    private IExplorationRoster Roster => _roster ?? throw new InvalidOperationException("ExplorationStepsViewModel.Load n'a pas été appelé.");

    /// <summary>Lignes des guerriers engagés, puis celles des Héros promus.</summary>
    private IEnumerable<WarriorOutcomeRow> AllOutcomeRows => _rows.Concat(_roster?.PromotedHeroRows ?? []);

    /// <summary>Héros encore en vie désignables par un résultat d'Exploration, promus compris.</summary>
    private List<WarriorOutcomeRow> ExplorationEligibleHeroes =>
        _rows.Where(r => r.IsHero && !r.IsDeadFromInjuries).Concat(_roster?.PromotedHeroRows ?? []).ToList();

    // --- Jet (StepKind.ExplorationRoll) -------------------------------------------------------------------------------
    // Un D6 par Héros survivant sans être hors de combat (jamais les Hommes de main) + 1D6 si la bande a gagné, plafonné à
    // 6 dés (Core.Rules.ExplorationChart). Le nombre de dés ne varie qu'avant d'atteindre cette étape : SyncExplorationDice
    // n'est appelée qu'en y entrant (PrepareRollStep). Dramatis Personae exclus (2026-09-01) : IsHero vaut vrai pour eux,
    // mais ce ne sont pas des Héros au sens de cette règle. Les Héros promus pendant cette Fin de partie comptent.

    public int SurvivingHeroCount => _rows.Count(r => r.IsHero && !r.IsOutOfAction && !r.Warrior.IsDramatisPersona) + (_roster?.PromotionCount ?? 0);

    /// <summary>Nombre de dés du livre, dés bonus cochés compris (ExplorationBonusDice). Le dé en plus du Traînard n'y est
    /// pas : « lancez un dé de PLUS et écartez-en un au choix » - le joueur l'écarte avant de saisir, seul un rappel
    /// s'affiche (ShowPendingExplorationBonusDieReminder).</summary>
    public int ExplorationDiceCount => ExplorationChart.ComputeDiceCount(SurvivingHeroCount, _roster?.IsVictory == true, ExplorationBonusDice);

    /// <summary>Nombre de dés choisi par le joueur avec les boutons -/+ (null = celui du livre). Depuis le 2026-10-26 le
    /// calcul du livre n'est plus qu'une suggestion : l'écart est signalé par ExplorationDiceCountWarning, jamais
    /// bloquant.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EffectiveExplorationDiceCount))]
    [NotifyPropertyChangedFor(nameof(ExplorationDiceCountWarning))]
    [NotifyPropertyChangedFor(nameof(HasExplorationDiceCountWarning))]
    private int? chosenExplorationDiceCount;

    public int EffectiveExplorationDiceCount => ChosenExplorationDiceCount ?? ExplorationDiceCount;

    private const int MaxExplorationDice = 12;

    [RelayCommand]
    private void IncrementExplorationDice() => SetExplorationDiceCount(EffectiveExplorationDiceCount + 1);

    [RelayCommand]
    private void DecrementExplorationDice() => SetExplorationDiceCount(EffectiveExplorationDiceCount - 1);

    private void SetExplorationDiceCount(int count)
    {
        count = Math.Clamp(count, 1, MaxExplorationDice);
        ChosenExplorationDiceCount = count == ExplorationDiceCount ? null : count;
        SyncExplorationDice();
        ResolveExplorationResult();
    }

    public string? ExplorationDiceCountWarning => EffectiveExplorationDiceCount == ExplorationDiceCount ? null
        : string.Format(Loc["EndOfGameExplorationDiceCountWarning"], ExplorationDiceCount);

    public bool HasExplorationDiceCountWarning => ExplorationDiceCountWarning is not null;

    /// <summary>Rappel purement textuel du Traînard (voir ExplorationDiceCount).</summary>
    public bool ShowPendingExplorationBonusDieReminder => _pendingExplorationBonusDie;

    /// <summary>Entrée des Catacombes (Warband.HasCatacombReroll) : rappel affiché à chaque Fin de partie une fois acquise,
    /// le joueur relance lui-même le dé de son choix (simplification demandée par l'utilisateur, 2026-08-21).</summary>
    public bool ShowCatacombRerollReminder => _hasCatacombReroll;

    public ObservableCollection<ExplorationDieEntry> ExplorationDice { get; } = new();

    /// <summary>Arrivée sur l'étape du jet : lignes d'effets (dés en plus, relances) puis autant de dés que le nombre
    /// retenu.</summary>
    public void PrepareRollStep()
    {
        PrepareExplorationEffects();
        SyncExplorationDice();
    }

    private void SyncExplorationDice()
    {
        var count = EffectiveExplorationDiceCount;
        OnPropertyChanged(nameof(EffectiveExplorationDiceCount));
        OnPropertyChanged(nameof(ExplorationDiceCountWarning));
        OnPropertyChanged(nameof(HasExplorationDiceCountWarning));
        while (ExplorationDice.Count < count)
        {
            var entry = new ExplorationDieEntry(ExplorationDice.Count + 1);
            entry.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ExplorationDieEntry.ManualRoll)) ResolveExplorationResult();
            };
            ExplorationDice.Add(entry);
        }
        while (ExplorationDice.Count > count)
            ExplorationDice.RemoveAt(ExplorationDice.Count - 1);
    }

    [RelayCommand]
    private void AutoRollExplorationDie(ExplorationDieEntry entry) => entry.ManualRoll = ExplorationChart.RollDie().ToString();

    /// <summary>« Additionnez les résultats et consultez le barème » (Core.Rules.WyrdstoneShardsTable) : second effet du
    /// même jet, en plus d'un éventuel résultat de doublons, appliqué même sans doublon. 0 tant qu'un dé est vide.</summary>
    public int BaselineWyrdstoneShardsFound => ExplorationDice.Any(d => d.Value is null)
        ? 0
        : WyrdstoneShardsTable.GetShards(ExplorationDice.Sum(d => d.Value!.Value));

    /// <summary>Le total des dés derrière BaselineWyrdstoneShardsFound (retour utilisateur 2026-08-28 : « détailler le
    /// résultat »).</summary>
    public string BaselineWyrdstoneShardsFoundDisplay => string.Format(Loc["EndOfGameBaselineWyrdstoneFormat"],
        ExplorationDice.Any(d => d.Value is null) ? 0 : ExplorationDice.Sum(d => d.Value!.Value), BaselineWyrdstoneShardsFound);

    // --- Résultat déclenché (StepKind.ExplorationResult) --------------------------------------------------------------

    /// <summary>Au plus un résultat par jet (ExplorationChart.DetectMultiples) - null tant qu'un dé est vide ou sans
    /// doublon (issue normale de la table). L'étape ExplorationResult n'existe que s'il y en a un.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasExplorationResult))]
    [NotifyPropertyChangedFor(nameof(ShowExplorationSubRoll))]
    [NotifyPropertyChangedFor(nameof(ExplorationNoteText))]
    [NotifyPropertyChangedFor(nameof(IsWarbandConditionedResult))]
    [NotifyPropertyChangedFor(nameof(ExplorationResultDescriptionText))]
    [NotifyPropertyChangedFor(nameof(ShowExplorationNoteInBranchSection))]
    [NotifyPropertyChangedFor(nameof(BonusItemOutcome))]
    [NotifyPropertyChangedFor(nameof(HasBonusItem))]
    [NotifyPropertyChangedFor(nameof(BonusItem))]
    [NotifyPropertyChangedFor(nameof(ShowStatTest))]
    [NotifyPropertyChangedFor(nameof(ShowStatTestHeroPicker))]
    [NotifyPropertyChangedFor(nameof(StatTestLeaderUnavailable))]
    [NotifyPropertyChangedFor(nameof(StatTestAutoPasses))]
    [NotifyPropertyChangedFor(nameof(HasStatTestAutoPassOption))]
    [NotifyPropertyChangedFor(nameof(StatTestTesterWarning))]
    [NotifyPropertyChangedFor(nameof(HasStatTestTesterWarning))]
    [NotifyPropertyChangedFor(nameof(ShowStatTestRoll))]
    [NotifyPropertyChangedFor(nameof(StatTestHeroDisplayPrefix))]
    [NotifyPropertyChangedFor(nameof(StatTestFieldLabel))]
    [NotifyPropertyChangedFor(nameof(StatTestRollPlaceholder))]
    [NotifyPropertyChangedFor(nameof(ShowDoubleRollCheck))]
    [NotifyPropertyChangedFor(nameof(ShowExplorationGoldRoll))]
    [NotifyPropertyChangedFor(nameof(ShowBonusStatTest))]
    [NotifyPropertyChangedFor(nameof(BonusStatTestFieldLabel))]
    [NotifyPropertyChangedFor(nameof(BonusStatTestRollPlaceholder))]
    [NotifyPropertyChangedFor(nameof(BonusStatTestStatValue))]
    [NotifyPropertyChangedFor(nameof(BonusStatTestOutcome))]
    [NotifyPropertyChangedFor(nameof(HasBonusStatTestOutcome))]
    [NotifyPropertyChangedFor(nameof(BonusStatTestItem))]
    [NotifyPropertyChangedFor(nameof(ShowSentHeroPicker))]
    [NotifyPropertyChangedFor(nameof(IsIndependentThresholdResult))]
    private ExplorationResult? triggeredExplorationResult;

    public bool HasExplorationResult => TriggeredExplorationResult is not null;

    /// <summary>Recalcule le résultat déclenché dès que tous les dés sont renseignés - remet à zéro tout ce qui en dépend
    /// (sous-jet, branche, montants, choix) à chaque nouveau tirage plutôt que de laisser une résolution obsolète.</summary>
    private void ResolveExplorationResult()
    {
        OnPropertyChanged(nameof(BaselineWyrdstoneShardsFound));
        OnPropertyChanged(nameof(BaselineWyrdstoneShardsFoundDisplay));
        TriggeredExplorationResult = null;
        ExplorationSubRoll = string.Empty;
        ExplorationSubRollError = null;
        ResolvedExplorationOutcome = null;
        ClearAmounts();
        // Par les options (pas StatTestHero/SentHero directement) : le Picker affiche « Aucun » / « Passer son chemin »
        // plutôt qu'un placeholder vide.
        SelectedStatTestHeroOption = StatTestHeroOptions[0];
        StatTestRoll = string.Empty;
        StatTestError = null;
        ExplorationDoubleDie1 = string.Empty;
        ExplorationDoubleDie2 = string.Empty;
        ExplorationDoubleRollError = null;
        BonusStatTestRoll = string.Empty;
        BonusStatTestError = null;
        SelectedSentHeroOption = SentHeroOptions[0];
        ArtefactRoll = string.Empty;
        ArtefactRollError = null;
        // Lignes d'un Trésor Caché précédent : un jet sans double (ou sans résultat) ne passe pas par
        // SyncIndependentOutcomeEntries, et leur or et leurs pierres resteraient comptés.
        IndependentOutcomeEntries.Clear();
        OnPropertyChanged(nameof(FoundWyrdstoneShards));
        RefreshWyrdstoneSale();
        ResetGrants();
        WarbandBranchOptions = new();
        selectedWarbandBranch = null;
        OnPropertyChanged(nameof(SelectedWarbandBranch));
        OnPropertyChanged(nameof(WarbandBranchWarning));
        OnPropertyChanged(nameof(HasWarbandBranchWarning));

        if (ExplorationDice.Any(d => d.Value is null)) return;

        var multiple = ExplorationChart.DetectMultiples(ExplorationDice.Select(d => d.Value!.Value).ToList());
        if (multiple is null) return;

        TriggeredExplorationResult = _catalog.Results
            .FirstOrDefault(r => r.DiceCount == multiple.Value.DiceCount && r.Value == multiple.Value.Value);
        if (TriggeredExplorationResult is null) return;

        // Test que le livre fait passer au chef (Taverne) : le chef est pré-choisi (un autre Héros reste possible, voir
        // StatTestTesterWarning), et « Réussite automatique » pré-cochée pour les bandes du livre.
        StatTestUseAutoPass = HasStatTestAutoPassOption && StatTestAutoPassAllowedByBook;
        if (TriggeredExplorationResult.StatTestTargetsLeader
            && StatTestHeroOptions.FirstOrDefault(o => o.Hero?.Warrior.IsLeader == true) is { } leaderOption)
            SelectedStatTestHeroOption = leaderOption;
        ResolveStatTest();

        // Une branche Auto se résout tout de suite, seule (Masures en Ruine) ou avec une branche à sous-jet sur le MÊME dé
        // (Boutique, voir BonusItemOutcome). Quand toutes les branches ont un sous-jet (Cadavre), ShowExplorationSubRoll
        // prend le relais ; un test de caractéristique (Puits) attend le Héros et son jet (ResolveStatTest).
        var autoOutcome = ExplorationOutcomeResolver.ResolveAutoOutcome(TriggeredExplorationResult);
        if (autoOutcome is not null) ApplyResolvedOutcome(autoOutcome);
        else if (ExplorationOutcomeResolver.ResolveWarbandOutcome(TriggeredExplorationResult, _catalog.WarbandArchetypeOfficialId) is { } warbandOutcome)
        {
            // Conditionné par la bande (Traînard, Prisonniers, Cimetière, Sanctuaire) : toutes les branches, celle du livre
            // pour cette bande pré-cochée (voir SelectedWarbandBranch).
            WarbandBranchOptions = TriggeredExplorationResult.Outcomes
                .Select(o => new ExplorationBranchOption(o, o.BranchText ?? o.Note ?? string.Empty)).ToList();
            SelectedWarbandBranch = WarbandBranchOptions.First(b => ReferenceEquals(b.Outcome, warbandOutcome));
        }

        // Trésor Caché/Bande Massacrée : « lancez pour chaque objet séparément » - liste vide pour toute autre forme.
        SyncIndependentOutcomeEntries();
    }

    /// <summary>Montants de la branche (or, quantité, valeur trouvée, pierres) remis à vide.</summary>
    private void ClearAmounts()
    {
        ExplorationGoldAmount = string.Empty;
        ExplorationItemQuantity = string.Empty;
        ExplorationItemFoundValue = string.Empty;
        ExplorationWyrdstoneAmount = string.Empty;
        ExplorationAmountError = null;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExplorationGold))]
    [NotifyPropertyChangedFor(nameof(IsExplorationItem))]
    [NotifyPropertyChangedFor(nameof(IsExplorationWyrdstone))]
    [NotifyPropertyChangedFor(nameof(IsExplorationNone))]
    [NotifyPropertyChangedFor(nameof(ExplorationNoteText))]
    [NotifyPropertyChangedFor(nameof(ExplorationResultDescriptionText))]
    [NotifyPropertyChangedFor(nameof(ShowExplorationNoteInBranchSection))]
    [NotifyPropertyChangedFor(nameof(ResolvedFreeHenchman))]
    [NotifyPropertyChangedFor(nameof(HasDistributedHeroExperienceGrant))]
    [NotifyPropertyChangedFor(nameof(DistributedExperienceRemaining))]
    [NotifyPropertyChangedFor(nameof(HasOptionalEquippedHenchmanGrant))]
    [NotifyPropertyChangedFor(nameof(HasWeaponBlessingGrant))]
    [NotifyPropertyChangedFor(nameof(HasFreeHiredSwordGrant))]
    [NotifyPropertyChangedFor(nameof(ShowExplorationItemQuantityRoll))]
    [NotifyPropertyChangedFor(nameof(ShowExplorationItemFoundValueRoll))]
    [NotifyPropertyChangedFor(nameof(ShowExplorationWyrdstoneRoll))]
    [NotifyPropertyChangedFor(nameof(ResolvedExplorationItem))]
    [NotifyPropertyChangedFor(nameof(ResolvedExplorationSecondaryItem))]
    [NotifyPropertyChangedFor(nameof(HasExplorationItemChoice))]
    [NotifyPropertyChangedFor(nameof(ExplorationItemChoicePrimaryItem))]
    [NotifyPropertyChangedFor(nameof(ExplorationItemChoiceAlternativeItem))]
    [NotifyPropertyChangedFor(nameof(ChosenExplorationItemId))]
    [NotifyPropertyChangedFor(nameof(BonusItemOutcome))]
    [NotifyPropertyChangedFor(nameof(HasBonusItem))]
    [NotifyPropertyChangedFor(nameof(BonusItem))]
    [NotifyPropertyChangedFor(nameof(StatTestSickHero))]
    [NotifyPropertyChangedFor(nameof(PitDevouredHero))]
    [NotifyPropertyChangedFor(nameof(ShowArtefactRoll))]
    [NotifyPropertyChangedFor(nameof(FreeHiredSword))]
    private ExplorationOutcome? resolvedExplorationOutcome;

    /// <summary>Retient la branche - ne tire rien automatiquement pour Or/Objet-à-jet/Pierres (revenu dessus le
    /// 2026-08-17) : le joueur tape son jet ou clique le dé. Seule exception : une quantité FIXE (« 1 », pas un jet) se
    /// renseigne directement.</summary>
    private void ApplyResolvedOutcome(ExplorationOutcome outcome)
    {
        ResolvedExplorationOutcome = outcome;
        SelectedExplorationItemId = outcome.EquipmentItemOfficialId;
        // ItemQuantityFormula sert aussi à la quantité d'Hommes de main offerts (Prisonniers : D3 Zombies), même convention.
        if ((outcome.Kind == ExplorationOutcomeKind.Item || outcome.GrantsFreeHenchmanArchetypeOfficialId is not null)
            && outcome.ItemQuantityFormula is { } itemFormula && !itemFormula.Contains('D', StringComparison.OrdinalIgnoreCase))
            ExplorationItemQuantity = itemFormula;
        else if (outcome.Kind == ExplorationOutcomeKind.Wyrdstone && outcome.GoldFormula is { } wyrdstoneFormula
            && !wyrdstoneFormula.Contains('D', StringComparison.OrdinalIgnoreCase))
            ExplorationWyrdstoneAmount = wyrdstoneFormula;

        // Traînard, branche Possédés : XP fixe au chef, posée sur sa ligne pour que la Progression voie un palier franchi
        // (WarriorOutcomeRow.ExplorationMilestoneCount) ; ignorée si le chef n'est pas disponible cette partie.
        if (outcome.GrantsLeaderExperience is { } leaderXp
            && _rows.FirstOrDefault(r => r.Warrior.IsLeader && !r.IsDeadFromInjuries) is { } leaderRow)
            leaderRow.LeaderExplorationExperience = leaderXp;
    }

    /// <summary>Texte d'une branche Kind.None : sa Note, sinon le nom du résultat déclenché.</summary>
    public string ExplorationNoteText => ResolvedExplorationOutcome?.Note ?? TriggeredExplorationResult?.Name ?? string.Empty;

    /// <summary>Résultat « conditionné par la bande » (Traînard, Prisonniers, Cimetière, Sanctuaire - voir
    /// Core.Rules.ExplorationOutcomeResolver.ResolveWarbandOutcome).</summary>
    public bool IsWarbandConditionedResult => TriggeredExplorationResult is { } result && ExplorationOutcomeResolver.IsWarbandConditionedResult(result);

    /// <summary>En haut de l'étape : la description du livre, sauf pour un résultat conditionné par la bande où seule la
    /// phrase d'intro (ShortDescription) est montrée, chaque branche ayant son bouton radio.</summary>
    public string ExplorationResultDescriptionText => IsWarbandConditionedResult
        ? TriggeredExplorationResult?.ShortDescription ?? string.Empty
        : TriggeredExplorationResult?.Description ?? string.Empty;

    /// <summary>Le bloc Note de la branche ne répète pas ce que la description affiche déjà pour un résultat conditionné.</summary>
    public bool ShowExplorationNoteInBranchSection => IsExplorationNone && !IsWarbandConditionedResult;

    public bool IsExplorationGold => ResolvedExplorationOutcome?.Kind == ExplorationOutcomeKind.Gold;

    /// <summary>Faux pour une branche qui déclenche la table des Artefacts (ShowArtefactRoll) : son objet n'est connu
    /// qu'après ce second jet.</summary>
    public bool IsExplorationItem => ResolvedExplorationOutcome is { Kind: ExplorationOutcomeKind.Item, TriggersArtefactRoll: false };

    public bool IsExplorationWyrdstone => ResolvedExplorationOutcome?.Kind == ExplorationOutcomeKind.Wyrdstone;

    /// <summary>Branche sans effet trésorerie/inventaire (Charrette Renversée 5-6...) : informative, consignée dans
    /// l'Historique à Terminer.</summary>
    public bool IsExplorationNone => ResolvedExplorationOutcome?.Kind == ExplorationOutcomeKind.None;

    // --- Sous-jet ------------------------------------------------------------------------------------------------------

    /// <summary>Branches mutuellement exclusives départagées par un sous-jet D6 (Cadavre) - pas pour une branche unique, ni
    /// pour un résultat à choix du joueur. Pour La Fosse, caché tant qu'aucun Héros n'est envoyé (« si vous le
    /// souhaitez »).</summary>
    public bool ShowExplorationSubRoll => TriggeredExplorationResult is { RollsIndependently: false } r
        && r.Outcomes.Count > 1 && r.Outcomes.All(o => o.SubRollMin.HasValue)
        && (!r.RequiresSentHero || SentHero is not null);

    [ObservableProperty]
    private string explorationSubRoll = string.Empty;

    [ObservableProperty]
    private string? explorationSubRollError;

    partial void OnExplorationSubRollChanged(string value)
    {
        ExplorationSubRollError = null;
        ResolvedExplorationOutcome = null;
        ClearAmounts();
        ArtefactRoll = string.Empty;
        ArtefactRollError = null;

        if (TriggeredExplorationResult is null || !int.TryParse(value, out var roll)) return;

        var outcome = ExplorationOutcomeResolver.ResolveSubRollOutcome(TriggeredExplorationResult, roll);
        if (outcome is not null) ApplyResolvedOutcome(outcome);
    }

    [RelayCommand]
    private void AutoRollExplorationSubRoll() => ExplorationSubRoll = ExplorationChart.RollDie().ToString();

    // --- Objets trouvés -----------------------------------------------------------------------------------------------

    /// <summary>L'objet de la branche (choix du joueur compris), avec son matériau et sa valeur trouvée, dans un
    /// WarbandEquipment jamais persisté - même rendu qu'un objet en Gromril dans l'inventaire (« Épée (O) »).</summary>
    public WarbandEquipment? ResolvedExplorationItem =>
        BuildDisplayItem(ChosenExplorationItemId, ResolvedExplorationOutcome?.MaterialRuleOfficialId, ParsedExplorationItemFoundValue);

    /// <summary>Valeur trouvée saisie, null tant qu'elle est vide ou sans objet (ShowExplorationItemFoundValueRoll).</summary>
    private int? ParsedExplorationItemFoundValue =>
        ResolvedExplorationOutcome?.FoundValueFormula is not null && int.TryParse(ExplorationItemFoundValue, out var value) ? value : null;

    /// <summary>Second objet de la branche (Charrette Renversée : Épée + Dague), même matériau.</summary>
    public WarbandEquipment? ResolvedExplorationSecondaryItem =>
        BuildDisplayItem(ResolvedExplorationOutcome?.SecondaryEquipmentItemOfficialId, ResolvedExplorationOutcome?.MaterialRuleOfficialId);

    /// <summary>Branche à choix (Armurerie 1-2 : « D3 Boucliers ou Rondaches ») : deux boutons radio.</summary>
    public bool HasExplorationItemChoice => ResolvedExplorationOutcome?.AlternativeEquipmentItemOfficialId is not null;

    public WarbandEquipment? ExplorationItemChoicePrimaryItem =>
        BuildDisplayItem(ResolvedExplorationOutcome?.EquipmentItemOfficialId, ResolvedExplorationOutcome?.MaterialRuleOfficialId);

    public WarbandEquipment? ExplorationItemChoiceAlternativeItem =>
        BuildDisplayItem(ResolvedExplorationOutcome?.AlternativeEquipmentItemOfficialId, ResolvedExplorationOutcome?.MaterialRuleOfficialId);

    /// <summary>Id officiel de l'objet coché (Value de chaque bouton radio) ; l'objet principal par défaut.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResolvedExplorationItem))]
    private string? selectedExplorationItemId;

    /// <summary>L'objet réellement retenu, choix du joueur compris.</summary>
    public string? ChosenExplorationItemId => HasExplorationItemChoice
        ? SelectedExplorationItemId
        : ResolvedExplorationOutcome?.EquipmentItemOfficialId;

    private WarbandEquipment? BuildDisplayItem(string? itemOfficialId, string? materialRuleOfficialId, int? foundValueOverride = null)
    {
        if (itemOfficialId is not { } id || _catalog.EquipmentItemsByOfficialId.GetValueOrDefault(id) is not { } item) return null;
        var materialRule = materialRuleOfficialId is { } ruleId ? _catalog.SpecialRulesByOfficialId.GetValueOrDefault(ruleId) : null;
        return new WarbandEquipment { Item = item, MaterialRule = materialRule, FoundValueOverride = foundValueOverride };
    }

    /// <summary>Sauf indication du livre (Forge : « D3 Hallebardes »), un seul exemplaire : formule « 1 », pas un jet.</summary>
    public bool ShowExplorationItemQuantityRoll =>
        ResolvedExplorationOutcome?.ItemQuantityFormula?.Contains('D', StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Objet dont la valeur de revente n'est pas le coût du catalogue (Bijoutier) - toujours un vrai jet.</summary>
    public bool ShowExplorationItemFoundValueRoll => ResolvedExplorationOutcome?.FoundValueFormula is not null;

    /// <summary>Pierres : « 1 » fixe (Puits) sans jet, une vraie formule (« D3 », « D6+1 ») avec son champ et son dé.</summary>
    public bool ShowExplorationWyrdstoneRoll =>
        ResolvedExplorationOutcome?.GoldFormula?.Contains('D', StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Faux pour l'or calculé depuis le 2D6 du double (Maison du Marchand) : pas de second jet contradictoire.</summary>
    public bool ShowExplorationGoldRoll => !ShowDoubleRollCheck;

    // --- Table des Artefacts Magiques (Villa d'un Noble) ---------------------------------------------------------------

    public bool ShowArtefactRoll => ResolvedExplorationOutcome?.TriggersArtefactRoll == true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResolvedArtefactItemId))]
    [NotifyPropertyChangedFor(nameof(ResolvedArtefactItem))]
    private string artefactRoll = string.Empty;

    [ObservableProperty]
    private string? artefactRollError;

    /// <summary>Id officiel de l'objet tiré sur la table - null tant que le jet n'est pas renseigné.</summary>
    public string? ResolvedArtefactItemId => ShowArtefactRoll && int.TryParse(ArtefactRoll, out var roll)
        ? MagicalArtefactTable.RollForItemId(roll) : null;

    public WarbandEquipment? ResolvedArtefactItem => BuildDisplayItem(ResolvedArtefactItemId, null);

    partial void OnArtefactRollChanged(string value) { if (!string.IsNullOrWhiteSpace(value)) ArtefactRollError = null; }

    [RelayCommand]
    private void AutoRollArtefact() => ArtefactRoll = ExplorationChart.RollDie().ToString();

    // --- Objet bonus sur le dé de l'or (Boutique) ----------------------------------------------------------------------

    /// <summary>Boutique (2,2) : la branche Or (« D6 po ») et « sur un 1, en plus, un Porte-bonheur » partagent le MÊME dé ;
    /// déduit du jet d'or (Core.Rules.ExplorationOutcomeResolver.ResolveBonusItemOutcome, qui exige que l'or résolu soit la
    /// branche Auto - bug du 2026-08-18 sur Cadavre).</summary>
    public ExplorationOutcome? BonusItemOutcome => TriggeredExplorationResult is not null && int.TryParse(ExplorationGoldAmount, out var roll)
        ? ExplorationOutcomeResolver.ResolveBonusItemOutcome(TriggeredExplorationResult, ResolvedExplorationOutcome, roll)
        : null;

    public bool HasBonusItem => BonusItemOutcome is not null;

    public WarbandEquipment? BonusItem =>
        BuildDisplayItem(BonusItemOutcome?.EquipmentItemOfficialId, BonusItemOutcome?.MaterialRuleOfficialId);

    // --- Test de caractéristique (Puits/Endurance, Taverne/Commandement) -----------------------------------------------
    // Un Héros et son jet comparé à sa caractéristique départagent Réussite/Échec - 2D6 pour Commandement, 1D6 sinon
    // (ExplorationChart.RollStatTest). Taverne : toujours le chef par le livre (pré-choisi) et réussite automatique pour
    // certaines bandes (AutoPassStatTestWarbandArchetypeOfficialIds).

    public bool ShowStatTest => TriggeredExplorationResult?.StatTestField is not null;

    public List<WarriorOutcomeRow> StatTestEligibleHeroes => ExplorationEligibleHeroes;

    /// <summary>« Aucun » en premier (Hero null) plutôt qu'un Picker vide (retour utilisateur 2026-09-22).</summary>
    public List<StatTestHeroOption> StatTestHeroOptions =>
        new List<StatTestHeroOption> { new(Loc["LibNoneOption"], null) }
            .Concat(StatTestEligibleHeroes.Select(h => new StatTestHeroOption(h.Name, h)))
            .ToList();

    public sealed record StatTestHeroOption(string DisplayName, WarriorOutcomeRow? Hero);

    private StatTestHeroOption? selectedStatTestHeroOption;

    /// <summary>Champ manuel (2026-09-23, même correctif que ResultStepsViewModel.SelectedResult) : le Picker TwoWay de la
    /// vue mise en cache peut remonter un null transitoire au réattachement - toute valeur absente des options est
    /// ignorée.</summary>
    public StatTestHeroOption? SelectedStatTestHeroOption
    {
        get => selectedStatTestHeroOption;
        set
        {
            if (value is null || !StatTestHeroOptions.Contains(value)) return;
            if (!SetProperty(ref selectedStatTestHeroOption, value)) return;
            StatTestHero = value.Hero;
        }
    }

    /// <summary>Toujours affiché depuis le 2026-10-24 (« l'appli propose au lieu d'imposer »).</summary>
    public bool ShowStatTestHeroPicker => ShowStatTest;

    /// <summary>Message ambre quand un test réservé au chef est confié à un autre Héros - jamais bloquant.</summary>
    public string? StatTestTesterWarning =>
        ShowStatTest && TriggeredExplorationResult?.StatTestTargetsLeader == true && StatTestHero is { } tester && !tester.Warrior.IsLeader
            ? Loc["EndOfGameStatTestNotLeaderWarning"] : null;

    public bool HasStatTestTesterWarning => StatTestTesterWarning is not null;

    /// <summary>Case « Réussite automatique » proposée à toutes les bandes quand le résultat en prévoit une, cochée d'office
    /// pour celles du livre.</summary>
    public bool HasStatTestAutoPassOption => TriggeredExplorationResult?.AutoPassStatTestWarbandArchetypeOfficialIds.Count > 0;

    private bool StatTestAutoPassAllowedByBook =>
        TriggeredExplorationResult?.AutoPassStatTestWarbandArchetypeOfficialIds.Contains(_catalog.WarbandArchetypeOfficialId) == true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatTestAutoPasses))]
    [NotifyPropertyChangedFor(nameof(ShowStatTestRoll))]
    [NotifyPropertyChangedFor(nameof(StatTestAutoPassWarning))]
    [NotifyPropertyChangedFor(nameof(HasStatTestAutoPassWarning))]
    private bool statTestUseAutoPass;

    partial void OnStatTestUseAutoPassChanged(bool value)
    {
        StatTestError = null;
        ResolveStatTest();
    }

    public string? StatTestAutoPassWarning => StatTestAutoPasses && !StatTestAutoPassAllowedByBook
        ? string.Format(Loc["EndOfGameBranchReservedWarning"], string.Join(", ", TriggeredExplorationResult!.AutoPassStatTestWarbandArchetypeOfficialIds
            .Select(id => _catalog.WarbandArchetypeNamesByOfficialId.GetValueOrDefault(id, id))))
        : null;

    public bool HasStatTestAutoPassWarning => StatTestAutoPassWarning is not null;

    /// <summary>Test réservé au chef alors qu'il n'est pas disponible : rien à valider.</summary>
    public bool StatTestLeaderUnavailable => ShowStatTest && TriggeredExplorationResult?.StatTestTargetsLeader == true && StatTestHero is null;

    public bool StatTestAutoPasses => HasStatTestAutoPassOption && StatTestUseAutoPass;

    public bool ShowStatTestRoll => StatTestHero is not null && !StatTestAutoPasses;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatTestStatValue))]
    [NotifyPropertyChangedFor(nameof(StatTestSickHero))]
    [NotifyPropertyChangedFor(nameof(StatTestLeaderUnavailable))]
    [NotifyPropertyChangedFor(nameof(ShowStatTestRoll))]
    [NotifyPropertyChangedFor(nameof(StatTestHeroDisplayPrefix))]
    [NotifyPropertyChangedFor(nameof(StatTestTesterWarning))]
    [NotifyPropertyChangedFor(nameof(HasStatTestTesterWarning))]
    private WarriorOutcomeRow? statTestHero;

    public string StatTestHeroDisplayPrefix => !ShowStatTestHeroPicker && StatTestHero is not null ? $"{StatTestHero.Name} - " : string.Empty;

    [ObservableProperty]
    private string statTestRoll = string.Empty;

    [ObservableProperty]
    private string? statTestError;

    /// <summary>Caractéristique testée du Héros choisi, affichée à côté du jet.</summary>
    public int? StatTestStatValue => StatValue(StatTestHero, TriggeredExplorationResult?.StatTestField);

    public string StatTestFieldLabel => StatFieldLabel(TriggeredExplorationResult?.StatTestField);

    public string StatTestRollPlaceholder => RollNotation(TriggeredExplorationResult?.StatTestField);

    /// <summary>Caractéristique testée d'un guerrier : Endurance ou Commandement, null sans guerrier ou sans test.</summary>
    private static int? StatValue(WarriorOutcomeRow? tester, ExplorationStatField? statField) => tester is null ? null : statField switch
    {
        ExplorationStatField.Toughness => tester.Warrior.Toughness,
        ExplorationStatField.Leadership => tester.Warrior.Leadership,
        _ => null
    };

    /// <summary>« 2D6 » pour Commandement, « D6 » sinon - notation des dés, identique en français et en anglais.</summary>
    private static string RollNotation(ExplorationStatField? statField) => statField == ExplorationStatField.Leadership ? "2D6" : "D6";

    private string StatFieldLabel(ExplorationStatField? statField) => statField switch
    {
        ExplorationStatField.Toughness => Loc["EndOfGameStatFieldToughness"],
        ExplorationStatField.Leadership => Loc["EndOfGameStatFieldLeadership"],
        _ => string.Empty
    };

    partial void OnStatTestHeroChanged(WarriorOutcomeRow? value) => ResolveStatTest();

    partial void OnStatTestRollChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) StatTestError = null;
        ResolveStatTest();
    }

    private void ResolveStatTest()
    {
        ResolvedExplorationOutcome = null;
        ClearAmounts();

        if (StatTestAutoPasses)
        {
            if (TriggeredExplorationResult!.Outcomes.FirstOrDefault(o => o.StatTestPass == true) is { } passOutcome)
                ApplyResolvedOutcome(passOutcome);
            return;
        }

        if (TriggeredExplorationResult?.StatTestField is null || StatTestHero is null
            || StatTestStatValue is not { } statValue || !int.TryParse(StatTestRoll, out var roll))
            return;

        var outcome = ExplorationOutcomeResolver.ResolveStatTestOutcome(TriggeredExplorationResult, roll, statValue);
        if (outcome is not null) ApplyResolvedOutcome(outcome);
    }

    [RelayCommand]
    private void AutoRollStatTest()
    {
        if (TriggeredExplorationResult?.StatTestField is { } statField) StatTestRoll = ExplorationChart.RollStatTest(statField).ToString();
    }

    /// <summary>Puits raté : le Héros testé tombe malade (statut posé à Terminer).</summary>
    public WarriorOutcomeRow? StatTestSickHero => ResolvedExplorationOutcome?.CausesSickness == true ? StatTestHero : null;

    // --- Test de Commandement additionnel du chef (Bâtiment Éventré) ---------------------------------------------------
    // S'ajoute à la branche Auto déjà résolue (les pierres) au lieu de la décider ; toujours le chef, pas de Picker.

    public bool ShowBonusStatTest => TriggeredExplorationResult?.BonusStatTestField is not null;

    /// <summary>Null si le chef n'est pas disponible cette partie : le test est simplement indisponible.</summary>
    public WarriorOutcomeRow? BonusStatTestLeader => _rows.FirstOrDefault(r => r.Warrior.IsLeader && !r.IsDeadFromInjuries);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BonusStatTestOutcome))]
    [NotifyPropertyChangedFor(nameof(HasBonusStatTestOutcome))]
    [NotifyPropertyChangedFor(nameof(BonusStatTestItem))]
    private string bonusStatTestRoll = string.Empty;

    [ObservableProperty]
    private string? bonusStatTestError;

    public int? BonusStatTestStatValue => StatValue(BonusStatTestLeader, TriggeredExplorationResult?.BonusStatTestField);

    public string BonusStatTestFieldLabel => StatFieldLabel(TriggeredExplorationResult?.BonusStatTestField);

    public string BonusStatTestRollPlaceholder => RollNotation(TriggeredExplorationResult?.BonusStatTestField);

    /// <summary>Résolu en direct, jamais dans ResolvedExplorationOutcome (réservé à la branche Auto) : les deux coexistent.</summary>
    public ExplorationOutcome? BonusStatTestOutcome => TriggeredExplorationResult is not null
        && BonusStatTestStatValue is { } statValue && int.TryParse(BonusStatTestRoll, out var roll)
        ? ExplorationOutcomeResolver.ResolveBonusStatTestOutcome(TriggeredExplorationResult, roll, statValue)
        : null;

    public bool HasBonusStatTestOutcome => BonusStatTestOutcome is not null;

    public WarbandEquipment? BonusStatTestItem =>
        BuildDisplayItem(BonusStatTestOutcome?.EquipmentItemOfficialId, BonusStatTestOutcome?.MaterialRuleOfficialId);

    partial void OnBonusStatTestRollChanged(string value) { if (!string.IsNullOrWhiteSpace(value)) BonusStatTestError = null; }

    [RelayCommand]
    private void AutoRollBonusStatTest()
    {
        if (TriggeredExplorationResult?.BonusStatTestField is { } statField) BonusStatTestRoll = ExplorationChart.RollStatTest(statField).ToString();
    }

    /// <summary>Le chef a pu mourir ou revenir en arrière : relu à chaque changement d'étape.</summary>
    public void RefreshRoster() => OnPropertyChanged(nameof(BonusStatTestLeader));

    // --- Double au 2D6 (Maison du Marchand) ----------------------------------------------------------------------------
    // Deux champs de dé : le total seul (2D6x5) ne dit pas si c'était un double.

    /// <summary>Jamais en même temps que le sous-jet ou un test de caractéristique.</summary>
    public bool ShowDoubleRollCheck => TriggeredExplorationResult?.RequiresDoubleRoll == true;

    [ObservableProperty]
    private string explorationDoubleDie1 = string.Empty;

    [ObservableProperty]
    private string explorationDoubleDie2 = string.Empty;

    [ObservableProperty]
    private string? explorationDoubleRollError;

    partial void OnExplorationDoubleDie1Changed(string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) ExplorationDoubleRollError = null;
        ResolveDoubleRoll();
    }

    partial void OnExplorationDoubleDie2Changed(string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) ExplorationDoubleRollError = null;
        ResolveDoubleRoll();
    }

    private void ResolveDoubleRoll()
    {
        ResolvedExplorationOutcome = null;
        ClearAmounts();

        if (TriggeredExplorationResult is null || !int.TryParse(ExplorationDoubleDie1, out var die1) || !int.TryParse(ExplorationDoubleDie2, out var die2))
            return;

        var outcome = ExplorationOutcomeResolver.ResolveDoubleRollOutcome(TriggeredExplorationResult, die1, die2);
        if (outcome is null) return;
        ApplyResolvedOutcome(outcome);

        // Le même 2D6 départage Or/Objet et, sans double, calcule l'or lui-même : le livre ne prévoit qu'un seul jet.
        if (outcome.Kind == ExplorationOutcomeKind.Gold && outcome.GoldFormula is { } formula)
            ExplorationGoldAmount = DiceFormula.Apply(formula, new[] { die1, die2 }).ToString();
    }

    [RelayCommand]
    private void AutoRollExplorationDoubleDie1() => ExplorationDoubleDie1 = ExplorationChart.RollDie().ToString();

    [RelayCommand]
    private void AutoRollExplorationDoubleDie2() => ExplorationDoubleDie2 = ExplorationChart.RollDie().ToString();

    // --- Montants de la branche ----------------------------------------------------------------------------------------
    // Jamais remplis automatiquement à la résolution (2026-08-17) : le joueur tape son jet ou clique le dé.

    /// <summary>Or trouvé - le même jet alimente aussi BonusItemOutcome (Boutique).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BonusItemOutcome))]
    [NotifyPropertyChangedFor(nameof(HasBonusItem))]
    [NotifyPropertyChangedFor(nameof(BonusItem))]
    [NotifyPropertyChangedFor(nameof(EquippedHenchmanTreasuryAfter))]
    [NotifyPropertyChangedFor(nameof(CanAffordEquippedHenchman))]
    private string explorationGoldAmount = string.Empty;

    [ObservableProperty]
    private string explorationItemQuantity = string.Empty;

    /// <summary>Valeur de revente trouvée (ShowExplorationItemFoundValueRoll), gardée sur la ligne de réserve créée.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResolvedExplorationItem))]
    private string explorationItemFoundValue = string.Empty;

    /// <summary>Pierres d'une branche Kind.Wyrdstone (Puits, Bâtiment Éventré, La Fosse) - GoldFormula sert de formule.</summary>
    [ObservableProperty]
    private string explorationWyrdstoneAmount = string.Empty;

    /// <summary>Un seul message pour Or/Objet/Pierres, mutuellement exclusifs.</summary>
    [ObservableProperty]
    private string? explorationAmountError;

    partial void OnExplorationGoldAmountChanged(string value) { if (!string.IsNullOrWhiteSpace(value)) ExplorationAmountError = null; }
    partial void OnExplorationItemQuantityChanged(string value) { if (!string.IsNullOrWhiteSpace(value)) ExplorationAmountError = null; }
    partial void OnExplorationItemFoundValueChanged(string value) { if (!string.IsNullOrWhiteSpace(value)) ExplorationAmountError = null; }

    partial void OnExplorationWyrdstoneAmountChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) ExplorationAmountError = null;
        OnPropertyChanged(nameof(FoundWyrdstoneShards));
        RefreshWyrdstoneSale();
    }

    [RelayCommand]
    private void AutoRollExplorationGold()
    {
        if (ResolvedExplorationOutcome?.GoldFormula is { } formula) ExplorationGoldAmount = DiceFormula.Roll(formula).ToString();
    }

    [RelayCommand]
    private void AutoRollExplorationItemQuantity()
    {
        if (ResolvedExplorationOutcome?.ItemQuantityFormula is { } formula) ExplorationItemQuantity = DiceFormula.Roll(formula).ToString();
    }

    [RelayCommand]
    private void AutoRollExplorationItemFoundValue()
    {
        if (ResolvedExplorationOutcome?.FoundValueFormula is { } formula) ExplorationItemFoundValue = DiceFormula.Roll(formula).ToString();
    }

    [RelayCommand]
    private void AutoRollExplorationWyrdstone()
    {
        if (ResolvedExplorationOutcome?.GoldFormula is { } formula) ExplorationWyrdstoneAmount = DiceFormula.Roll(formula).ToString();
    }

    // --- Gains de l'Exploration ----------------------------------------------------------------------------------------

    /// <summary>Or trouvé : celui de la branche et des lignes Trésor Caché/Bande Massacrée passées.</summary>
    public int FoundGold =>
        (ResolvedExplorationOutcome?.Kind == ExplorationOutcomeKind.Gold && int.TryParse(ExplorationGoldAmount, out var gold) ? gold : 0)
        + IndependentOutcomeGold;

    /// <summary>Pierres trouvées : barème des dés, pierre localisée par la branche, lignes Trésor Caché/Bande Massacrée.</summary>
    public int FoundWyrdstoneShards => BaselineWyrdstoneShardsFound
        + (IsExplorationWyrdstone && int.TryParse(ExplorationWyrdstoneAmount, out var located) ? located : 0)
        + IndependentOutcomeWyrdstoneShards;

    /// <summary>Objets que la table fait entrer dans la réserve (branche, second objet, artefact, lignes à seuils, objets
    /// bonus de Boutique et Bâtiment Éventré), valeur trouvée comprise - seule définition de ces apports.</summary>
    public IEnumerable<ReserveInflow> PendingExplorationItems()
    {
        if (ResolvedExplorationItem is { } item && int.TryParse(ExplorationItemQuantity, out var itemQuantity) && itemQuantity > 0)
            yield return new ReserveInflow(item.Item, item.MaterialRule, itemQuantity, item.FoundValueOverride);

        // Le second objet est toujours un « ET » en un exemplaire.
        if (ResolvedExplorationSecondaryItem is { } secondaryItem)
            yield return new ReserveInflow(secondaryItem.Item, secondaryItem.MaterialRule, 1);

        if (ShowArtefactRoll && ResolvedArtefactItem is { } artefactItem)
            yield return new ReserveInflow(artefactItem.Item, artefactItem.MaterialRule, 1);

        if (IsIndependentThresholdResult)
        {
            foreach (var entry in IndependentOutcomeEntries.Where(e => e.ShowResult))
            {
                if (entry.IsArtefact && entry.ResolvedArtefactItem is { } entryArtefact)
                    yield return new ReserveInflow(entryArtefact.Item, entryArtefact.MaterialRule, 1);
                else if (entry.IsItem && entry.ResolvedItem is { } entryItem && int.TryParse(entry.ItemQuantity, out var entryQuantity) && entryQuantity > 0)
                    yield return new ReserveInflow(entryItem.Item, entryItem.MaterialRule, entryQuantity);
            }
        }

        if (BonusItem is { } bonusItem)
            yield return new ReserveInflow(bonusItem.Item, bonusItem.MaterialRule, 1);

        if (BonusStatTestItem is { } bonusStatItem)
            yield return new ReserveInflow(bonusStatItem.Item, bonusStatItem.MaterialRule, 1);
    }

    // --- Suivant -------------------------------------------------------------------------------------------------------

    public override bool CanGoNext(StepKind kind) => kind switch
    {
        StepKind.ExplorationRoll => CanGoNextOnRoll(),
        StepKind.ExplorationResult => CanGoNextOnResult(),
        _ => true
    };

    /// <summary>Tous les dés d'Exploration sont renseignés.</summary>
    private bool CanGoNextOnRoll()
    {
        var valid = true;
        foreach (var die in ExplorationDice)
            valid &= Require(die.Value is null, () => die.RollError = Loc["EndOfGameRollRequired"]);
        return valid;
    }

    /// <summary>Sous-jet résolu, jets des tests faits, montants saisis, XP répartie, choix exigés faits.</summary>
    private bool CanGoNextOnResult()
    {
        if (IsIndependentThresholdResult) return CanGoNextOnIndependentOutcomes();

        if (ShowExplorationSubRoll && !Require(ResolvedExplorationOutcome is null, () => ExplorationSubRollError = Loc["EndOfGameRollRequired"]))
            return false;

        // Test réservé au chef absent ou réussite automatique : rien à saisir. StatTestRoll (pas ResolvedExplorationOutcome)
        // distingue « pas joué » d'un Échec, qui ne résout rien depuis le 2026-08-20 (Taverne).
        if (ShowStatTest && !StatTestLeaderUnavailable && !StatTestAutoPasses
            && !Require(string.IsNullOrWhiteSpace(StatTestRoll), () => StatTestError = Loc["EndOfGameRollRequired"]))
            return false;

        if (ShowDoubleRollCheck && !Require(ResolvedExplorationOutcome is null, () => ExplorationDoubleRollError = Loc["EndOfGameRollRequired"]))
            return false;

        // Chef absent : bonus indisponible. BonusStatTestRoll, un Échec ne produisant aucune Outcome.
        if (ShowBonusStatTest && BonusStatTestLeader is not null
            && !Require(string.IsNullOrWhiteSpace(BonusStatTestRoll), () => BonusStatTestError = Loc["EndOfGameRollRequired"]))
            return false;

        if (ShowArtefactRoll && !Require(string.IsNullOrWhiteSpace(ArtefactRoll), () => ArtefactRollError = Loc["EndOfGameRollRequired"]))
            return false;

        // XP répartie : le total est saisi et chaque point affecté à un Héros.
        if (HasDistributedHeroExperienceGrant
            && !Require(string.IsNullOrWhiteSpace(DistributedExperienceTotal) || DistributedExperienceRemaining != 0,
                () => DistributedExperienceError = Loc["EndOfGameRollRequired"]))
            return false;

        // Prisonnier équipé : seul un groupe choisi dont le coût dépasse la trésorerie bloque.
        if (HasOptionalEquippedHenchmanGrant && SelectedEquippedHenchmanGroupOption?.Group is not null
            && !Require(!CanAffordEquippedHenchman, () => EquippedHenchmanError = Loc["EndOfGameEquippedHenchmanUnaffordable"]))
            return false;

        // Une Faveur Rendue : le livre n'offre pas de refuser, sauf si aucun Franc-Tireur n'est éligible.
        if (HasFreeHiredSwordGrant && HasEligibleFreeHiredSwords
            && !Require(SelectedFreeHiredSword is null, () => FreeHiredSwordError = Loc["EndOfGameChoiceRequired"]))
            return false;

        var amountMissing = ResolvedExplorationOutcome?.Kind switch
        {
            ExplorationOutcomeKind.Gold => string.IsNullOrWhiteSpace(ExplorationGoldAmount),
            ExplorationOutcomeKind.Item => !ShowArtefactRoll && (string.IsNullOrWhiteSpace(ExplorationItemQuantity)
                || (ShowExplorationItemFoundValueRoll && string.IsNullOrWhiteSpace(ExplorationItemFoundValue))),
            ExplorationOutcomeKind.Wyrdstone => string.IsNullOrWhiteSpace(ExplorationWyrdstoneAmount),
            _ => false
        };

        // Hommes de main offerts à quantité variable (Prisonniers : D3 Zombies) : Kind.None, validés à part.
        var henchmanQuantityMissing = ResolvedFreeHenchman is not null && ShowExplorationItemQuantityRoll
            && string.IsNullOrWhiteSpace(ExplorationItemQuantity);

        return Require(amountMissing == true || henchmanQuantityMissing, () => ExplorationAmountError = Loc["EndOfGameRollRequired"]);
    }

    // --- Brouillon ----------------------------------------------------------------------------------------------------

    private readonly IDraftContributor _afterExploration;
    private readonly IDraftContributor _reserveItems;

    /// <summary>AfterExploration : or, pierres et leur vente, prisonnier équipé et XP d'Exploration. BeforeSales : objets trouvés, à
    /// enregistrer après les sorties de réserve d'avant l'Exploration (la page tient encore cet ordre).</summary>
    public override IEnumerable<IDraftContributor> Contributors => [_afterExploration];

    /// <summary>Objets trouvés versés dans la réserve au stade BeforeSales ; la page l'enregistre à sa place, après les
    /// paiements en objet des Mercenaires, qui ne portent que sur la réserve d'avant la bataille.</summary>
    public IDraftContributor ReserveItemsContributor => _reserveItems;

    private void ContributeAfterExploration(WarbandDraft draft)
    {
        draft.TreasuryInput = draft.TreasuryInput with
        {
            TreasuryWithGains = draft.TreasuryInput.TreasuryWithGains + FoundGold + WyrdstoneSaleValue,
            EquippedHenchmenCost = EquippedHenchmanCost,
        };
        draft.Wyrdstone += FoundWyrdstoneShards - ShardsToSell;
        if (LeaderExperience is { } leader)
            draft.UpdateWarrior(leader.Leader.Id, w => w with { Experience = w.Experience + leader.Experience });
        foreach (var (hero, experience) in DistributedExperience)
            draft.UpdateWarrior(hero.Id, w => w with { Experience = w.Experience + experience });
        ContributeNewcomers(draft);
    }

    /// <summary>Ids provisoires des guerriers créés par l'Exploration : loin de ceux des promus (-1, -2...,
    /// AdvanceStepsViewModel). Comme eux, ils sont retrouvés en base par leur type et leur nom
    /// (WarriorDraft.CreationKey).</summary>
    private const int FreeHenchmenDraftId = int.MinValue;
    private const int FreeHiredSwordDraftId = int.MinValue + 1;

    /// <summary>Guerriers gagnés, comme l'écrit ExplorationRewardService : le prisonnier équipé rejoint son groupe ; les
    /// Hommes de main offerts, le premier groupe engagé du même type, sinon ils en forment un ; le Franc-Tireur offert arrive
    /// avec son équipement de départ.</summary>
    private void ContributeNewcomers(WarbandDraft draft)
    {
        if (ExplorationEquippedHenchmanGroup is { } prisonerGroup) JoinGroup(draft, prisonerGroup, 1);

        if (FreeHiredSword is { } hiredSword)
            draft.Warriors.Add(WarriorDraft.From(hiredSword.ToWarrior(hiredSword.Name)) with
            {
                WarriorId = FreeHiredSwordDraftId,
                Equipment = FreeHiredSwordEquipment(hiredSword).GroupBy(i => i.Id).Select(g => (g.Key, (int?)null, g.Count())).ToList(),
            });

        if (FreeHenchmen is not { Count: > 0 } henchmen) return;
        if (_rows.FirstOrDefault(r => !r.IsHero && r.Warrior.WarriorArchetypeId == henchmen.Archetype.Id) is { } group)
            JoinGroup(draft, group, henchmen.Count);
        else
            draft.Warriors.Add(WarriorDraft.From(henchmen.Archetype.ToWarrior(henchmen.Archetype.Name)) with
            {
                WarriorId = FreeHenchmenDraftId,
                HeadCount = henchmen.Count,
            });
    }

    /// <summary>Les nouveaux venus sont écrits avant les morts de la bataille (WarriorOutcomes) : un groupe dont toutes les
    /// figurines sont mortes survit avec eux.</summary>
    private static void JoinGroup(WarbandDraft draft, WarriorOutcomeRow group, int count) =>
        draft.UpdateWarrior(group.Warrior.Id, w => WarriorOutcomeRules.IsGroupWipedOut(group.HeadCount, group.FigureDeathCount)
            ? w with { Status = group.Status, HeadCount = group.HeadCount + count - group.FigureDeathCount }
            : w with { HeadCount = w.HeadCount + count });

    private void ContributeReserveItems(WarbandDraft draft)
    {
        foreach (var inflow in PendingExplorationItems()) draft.Reserve.Add(inflow, ReserveLineOrigin.Exploration);
    }
}

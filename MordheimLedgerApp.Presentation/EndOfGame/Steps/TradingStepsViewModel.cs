using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Groupe Commerce de la Fin de partie : recherche d'objets rares et de personnages spéciaux (StepKind.RareItems), leur
/// achat (StepKind.RareItemPurchase), sort des Grimoires acquis (StepKind.TomeOfMagic), Achat/Vente
/// (StepKind.EquipmentTrading), Réallouer (StepKind.EquipmentReallocation) ; Marchandage sur tout achat de l'après-bataille
/// (.Haggle).
///
/// Contribue l'or des objets rares et des engagements au stade AfterExploration ; au stade BeforeSales, ce qui paie un
/// personnage autrement qu'en or (ligne de réserve, pierre magique), les personnages engagés, puis les objets achetés
/// et les sorts des Grimoires ; les ventes au stade AfterSales ; au stade Final, les déplacements de Réallouer, l'or
/// des achats et des ventes et les économies du Marchandage.</summary>
public sealed partial class TradingStepsViewModel : StepsViewModel
{
    private readonly IPostBattleTradingService _trading;
    private readonly ISpellLearningService _spells;
    private readonly IRosterChangeService _rosterChanges;
    private Warband? _warband;
    private IReadOnlyList<WarriorOutcomeRow> _rows = [];
    private TradingCatalog _catalog = TradingCatalog.Empty;
    private ITradingRoster _roster = EmptyRoster.Instance;
    private ITradingRecruits _recruits = EmptyRoster.Instance;

    public TradingStepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs, IPostBattleTradingService trading,
        ISpellLearningService spells, IRosterChangeService rosterChanges)
        : base(session, loc, dialogs)
    {
        _trading = trading;
        _spells = spells;
        _rosterChanges = rosterChanges;
    }

    /// <summary>Pose la bande, le catalogue et les guerriers engagés ; construit une recherche par Héros. Une seule fois, à
    /// l'ouverture.</summary>
    public void Load(Warband warband, IReadOnlyList<WarriorOutcomeRow> rows, TradingCatalog catalog, ITradingRoster roster,
        ITradingRecruits recruits)
    {
        _warband = warband;
        _rows = rows;
        _catalog = catalog;
        _roster = roster;
        _recruits = recruits;
        LoadRareItemSearches();
    }

    private Warband Warband => _warband ?? throw new InvalidOperationException("TradingStepsViewModel.Load n'a pas été appelé.");

    /// <summary>Paiements des personnages spéciaux ; les objets achetés passent par <see cref="ReserveContributors"/>.</summary>
    public override IEnumerable<IDraftContributor> Contributors =>
    [
        new DelegateDraftContributor(DraftStage.AfterExploration,
            draft => draft.TreasuryInput = draft.TreasuryInput with { RareItemsCost = RareItemPurchaseTotalCost }),
        new DelegateDraftContributor(DraftStage.BeforeSales, ContributePersonaPayments),
        new DelegateDraftContributor(DraftStage.BeforeSales, ContributeRecruitedPersonae),
        new DelegateDraftContributor(DraftStage.Final, draft => draft.TreasuryInput = draft.TreasuryInput with { HaggleSavings = HaggleSavings }),
    ];

    /// <summary>Objets achetés, versés dans la réserve au stade BeforeSales, puis sorts des Grimoires qu'elle vient de
    /// recevoir. La page les enregistre à leur place, après les trouvailles de l'Exploration et du scénario.</summary>
    public IEnumerable<IDraftContributor> ReserveContributors =>
    [
        new DelegateDraftContributor(DraftStage.BeforeSales, ContributeReserveItems),
        new DelegateDraftContributor(DraftStage.BeforeSales, ContributeTomeSpells),
    ];

    /// <summary>Achats, ventes et déplacements de Réallouer. La page les enregistre après l'équipement rendu par les renvoyés.</summary>
    public IEnumerable<IDraftContributor> EquipmentContributors =>
    [
        new DelegateDraftContributor(DraftStage.BeforeSales, ContributePurchases),
        new DelegateDraftContributor(DraftStage.AfterSales, ContributeSales),
        new DelegateDraftContributor(DraftStage.Final, ContributeMoves),
        new DelegateDraftContributor(DraftStage.Final, draft => draft.TreasuryInput = draft.TreasuryInput with
        {
            ReservePurchasesCost = PurchasedReserveItems.Sum(p => p.Cost),
            SalesIncome = PendingSalesTotal,
        }),
    ];

    public override IEnumerable<SaveStep> SaveSteps =>
    [
        new(SaveStepName.RareItemSearch, c => ApplyRareItemSearchAsync(c.Sentences)),
        new(SaveStepName.TomeOfMagic, c => ApplyTomeOfMagicAsync(c.Sentences)),
        new(SaveStepName.EquipmentTrading, c => ApplyEquipmentTradingAsync(c.Sentences)),
        new(SaveStepName.HaggleSavings, ApplyHaggleSavingsAsync),
        new(SaveStepName.EquipmentReallocation, c => ApplyEquipmentReallocationAsync(c.Sentences)),
    ];

    public override bool CanGoNext(StepKind kind) => kind switch
    {
        StepKind.RareItems => ValidateRareItemsStep(),
        StepKind.RareItemPurchase => ValidateRareItemPurchaseStep(),
        StepKind.EquipmentTrading => !IsTreasuryBlocked,
        _ => true,
    };

    /// <summary>Une vente et un déplacement visent une ligne précise de la réserve ou d'un guerrier : quitter leur étape par
    /// Précédent les annule, pour qu'aucun changement plus haut ne les laisse viser un objet disparu. Les achats restent.</summary>
    public override void OnLeavingBack(StepKind kind)
    {
        if (kind == StepKind.EquipmentReallocation) UndoReallocation();
        if (kind != StepKind.EquipmentTrading || PendingSales.Count == 0) return;
        PendingSales.Clear();
        Session.NotifyDecisionsChanged();
    }

    /// <summary>Le brouillon a changé : ce qui dépend du solde ou d'un achat se relit.</summary>
    public void RefreshTreasury()
    {
        RefreshHaggleRows();
        foreach (var entry in RareItemSearchEntries) entry.NotifyPaymentChanged();
        OnPropertyChanged(nameof(RemainingTreasury));
        OnPropertyChanged(nameof(RemainingTreasuryDisplay));
        OnPropertyChanged(nameof(IsTreasuryBlocked));
        OnPropertyChanged(nameof(PurchasedReserveItemsCost));
        OnPropertyChanged(nameof(PendingSalesTotal));
        OnPropertyChanged(nameof(EquipmentTradingNetTotal));
    }

    /// <summary>Avant <see cref="Load"/> : personne.</summary>
    private sealed class EmptyRoster : ITradingRoster, ITradingRecruits
    {
        public static readonly EmptyRoster Instance = new();

        public bool HasPromotedHeroes => false;

        public IReadOnlyList<TradingWarrior> LivingWarriors => [];

        public IReadOnlyList<WarriorNameSlot> RecruitedHeroes => [];

        public IEnumerable<EquipmentPick> RecruitPurchases => [];

        public int RecruitPurchaseCost(EquipmentPick pick) => 0;

        public EffectSubject SubjectFor(WarriorOutcomeRow row) => new(row.Warrior);
    }
}

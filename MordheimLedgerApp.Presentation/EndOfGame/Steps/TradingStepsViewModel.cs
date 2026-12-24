using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Groupe Commerce de la Fin de partie : recherche d'objets rares et de personnages spéciaux (StepKind.RareItems), leur
/// achat (StepKind.RareItemPurchase), sort des Grimoires acquis (StepKind.TomeOfMagic) ; Marchandage sur tout achat de l'après-bataille (.Haggle).
///
/// Contribue l'or des objets rares et des engagements au stade AfterExploration ; au stade BeforeSales, ce qui paie un
/// personnage autrement qu'en or (ligne de réserve, pierre magique), les personnages engagés, puis les objets achetés
/// et les sorts des Grimoires ;
/// au stade Final, les économies du Marchandage.</summary>
public sealed partial class TradingStepsViewModel : StepsViewModel
{
    private readonly IPostBattleTradingService _trading;
    private readonly ISpellLearningService _spells;
    private Warband? _warband;
    private IReadOnlyList<WarriorOutcomeRow> _rows = [];
    private TradingCatalog _catalog = TradingCatalog.Empty;
    private ITradingRoster _roster = EmptyRoster.Instance;

    public TradingStepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs, IPostBattleTradingService trading,
        ISpellLearningService spells)
        : base(session, loc, dialogs)
    {
        _trading = trading;
        _spells = spells;
    }

    /// <summary>Pose la bande, le catalogue et les guerriers engagés ; construit une recherche par Héros. Une seule fois, à
    /// l'ouverture.</summary>
    public void Load(Warband warband, IReadOnlyList<WarriorOutcomeRow> rows, TradingCatalog catalog, ITradingRoster roster)
    {
        _warband = warband;
        _rows = rows;
        _catalog = catalog;
        _roster = roster;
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

    public override IEnumerable<SaveStep> SaveSteps =>
    [
        new(SaveStepName.RareItemSearch, c => ApplyRareItemSearchAsync(c.Sentences)),
        new(SaveStepName.TomeOfMagic, c => ApplyTomeOfMagicAsync(c.Sentences)),
        new(SaveStepName.HaggleSavings, ApplyHaggleSavingsAsync),
    ];

    public override bool CanGoNext(StepKind kind) => kind switch
    {
        StepKind.RareItems => ValidateRareItemsStep(),
        StepKind.RareItemPurchase => ValidateRareItemPurchaseStep(),
        _ => true,
    };

    /// <summary>Le brouillon a changé : ce qui dépend du solde ou d'un achat se relit.</summary>
    public void RefreshTreasury()
    {
        RefreshHaggleRows();
        foreach (var entry in RareItemSearchEntries) entry.NotifyPaymentChanged();
        OnPropertyChanged(nameof(RareItemPurchaseRemainingTreasury));
        OnPropertyChanged(nameof(RareItemPurchaseRemainingTreasuryDisplay));
        OnPropertyChanged(nameof(IsRareItemPurchaseBlocked));
    }

    /// <summary>Avant <see cref="Load"/> : personne.</summary>
    private sealed class EmptyRoster : ITradingRoster
    {
        public static readonly EmptyRoster Instance = new();

        public bool HasPromotedHeroes => false;

        public IReadOnlyList<TradingWarrior> LivingWarriors => [];

        public IEnumerable<EquipmentPick> ReservePurchases => [];

        public IEnumerable<EquipmentPick> RecruitPurchases => [];

        public int RecruitPurchaseCost(EquipmentPick pick) => 0;

        public EffectSubject SubjectFor(WarriorOutcomeRow row) => new(row.Warrior);
    }
}

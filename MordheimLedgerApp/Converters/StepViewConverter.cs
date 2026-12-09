using System.Globalization;
using MordheimLedgerApp.Features.Warbands.EndOfGame;
using MordheimLedgerApp.Features.Warbands.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Converters
{
    /// <summary>Choisit la vue de l'étape courante du wizard Fin de Partie (2026-09-22, voir
    /// EndOfGamePageViewModel.CurrentStepKind's own doc) - une instance PAR StepKind, créée une seule
    /// fois puis réutilisée (_cache), pas reconstruite à chaque conversion. Revenu sur le choix initial
    /// "jamais de cache" (retour utilisateur 2026-09-22 - le Picker Résultat "apparaît une demi seconde
    /// puis disparaît") : EndOfGamePageViewModel.InitializeAsync termine par un
    /// OnPropertyChanged(string.Empty) (rafraîchissement générique, nécessaire pour d'autres propriétés -
    /// voir sa doc), qui refait relire CurrentStepKind par ce convertisseur MÊME QUAND l'étape n'a pas
    /// changé (Résultat, toujours l'étape 0, encore active à ce moment-là) - sans cache, ce second appel
    /// construisait une DEUXIÈME instance de ResultStepView, dont le Picker n'a alors plus le temps de se
    /// stabiliser avant d'être affiché (masquant/perdant la sélection déjà correcte de la première
    /// instance). Avec le cache, ce second appel renvoie la MÊME instance (déjà correctement affichée),
    /// donc ContentView.Content ne change même pas de référence - rien à reconstruire. Chaque étape ne
    /// garde son état que dans EndOfGamePageViewModel (source unique partagée par toutes les étapes) -
    /// réutiliser l'instance de vue ne change rien à ça, juste une économie de reconstruction.</summary>
    public sealed class StepViewConverter : IValueConverter
    {
        private readonly Dictionary<StepKind, ContentView> _cache = new();

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not StepKind kind) return null;
            if (_cache.TryGetValue(kind, out var cached)) return cached;

            ContentView? view = kind switch
            {
                StepKind.Result => new ResultStepView(),
                StepKind.ScenarioRewards => new ScenarioRewardsStepView(),
                StepKind.OutOfAction => new OutOfActionStepView(),
                StepKind.Injury => new InjuryStepView(),
                StepKind.PitFight => new PitFightStepView(),
                StepKind.InjuryRecap => new InjuryRecapStepView(),
                StepKind.Captives => new CaptivesStepView(),
                StepKind.SingleUse => new SingleUseStepView(),
                StepKind.Experience => new ExperienceStepView(),
                StepKind.Advance => new AdvanceStepView(),
                StepKind.ExplorationRoll => new ExplorationRollStepView(),
                StepKind.ExplorationResult => new ExplorationResultStepView(),
                StepKind.WyrdstoneSale => new WyrdstoneSaleStepView(),
                StepKind.AvailableVeterans => new AvailableVeteransStepView(),
                StepKind.RareItems => new RareItemsStepView(),
                StepKind.RareItemPurchase => new RareItemPurchaseStepView(),
                StepKind.TomeOfMagic => new TomeOfMagicStepView(),
                StepKind.HiredSwords => new HiredSwordsStepView(),
                StepKind.DramatisPersonae => new DramatisPersonaeStepView(),
                StepKind.PairEngagement => new PairEngagementStepView(),
                StepKind.PairDuel => new PairDuelStepView(),
                StepKind.DismissWarriors => new DismissWarriorsStepView(),
                StepKind.EquipmentTrading => new EquipmentTradingStepView(),
                StepKind.LeaderSuccession => new LeaderSuccessionStepView(),
                StepKind.RecruitHeroesCount => new RecruitHeroesCountStepView(),
                StepKind.RecruitHeroDetail => new RecruitHeroDetailStepView(),
                StepKind.RecruitVeteranTopUp => new RecruitVeteranTopUpStepView(),
                StepKind.RecruitHenchmenCount => new RecruitHenchmenCountStepView(),
                StepKind.RecruitHenchmenEquipment => new RecruitHenchmenEquipmentStepView(),
                StepKind.RecruitHenchmenNames => new RecruitHenchmenNamesStepView(),
                StepKind.EquipmentReallocation => new EquipmentReallocationStepView(),
                StepKind.Recap => new RecapStepView(),
                _ => null
            };

            if (view is not null) _cache[kind] = view;
            return view;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}

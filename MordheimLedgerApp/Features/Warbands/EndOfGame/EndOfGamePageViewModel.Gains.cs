using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Point central de ce que CETTE partie rapporte à la bande, toutes étapes confondues (retour
/// utilisateur 2026-09-25 - "on mutualise et on centralise nos mécaniques d'objet, d'XP et d'or") :
/// chaque nouvelle source de gain se branche ICI une seule fois plutôt que chez chaque lecteur.
///
/// - **Objets** : trouvailles d'Exploration, puis Récompenses du scénario (ResultStepsViewModel), puis objets
///   rares achetés (RarePurchaseGains), chacun avec son origine. Versés dans la réserve par _session.Draft
///   (EndOfGamePageViewModel.Reserve.cs), la seule source de vérité de la réserve, créés en base une seule fois à
///   Terminer (ReserveSaveStep).
/// - **Or** : GainedGoldThisGame ; l'or trouvé est contribué au stade AfterExploration par ExplorationStepsViewModel, la
///   vente de pierres par la page (WithExplorationTreasury), l'or du scénario par ResultStepsViewModel au stade
///   AfterInjuries.
/// - **Pierres magiques** : FoundThisGameWyrdstoneShards (EndOfGamePageViewModel.PostBattle.cs), déjà
///   central - Exploration + scénario.
/// - **XP** : une seule saisie par guerrier, WarriorOutcomeRow.ExperienceGained (étape Expérience -
///   survie, victoire, scénario...), à part l'XP propre à l'Exploration et aux blessures qui a ses règles.</summary>
public partial class EndOfGamePageViewModel
{
    /// <summary>Objets gagnés pendant cette partie, dans l'ordre des étapes : Exploration, scénario, objets rares
    /// achetés.</summary>
    private IEnumerable<ReserveInflow> ReserveGains() => Exploration.PendingExplorationItems()
        .Concat(Result.ScenarioRewardItems.Select(p => new ReserveInflow(p.Item, p.MaterialRule, 1)))
        .Concat(RarePurchaseGains());

    /// <summary>Objets rares achetés pendant cette partie (retour utilisateur 2026-09-25 - "les objets rares
    /// n'apparaissent pas dans la réserve").</summary>
    private IEnumerable<ReserveInflow> RarePurchaseGains() =>
        RareItemSearchEntries.Where(e => e.IsPurchased).Select(e => new ReserveInflow(e.SelectedItem!, e.SelectedMaterial, 1));

    /// <summary>Or rapporté par cette partie hors scénario et hors Blessures : Exploration (y compris chaque ligne d'un
    /// Trésor Caché/Bande Massacrée, ExplorationStepsViewModel.FoundGold) et vente de pierres magiques. L'or des Blessures (rançons, combats de gladiateur) et des
    /// prisonniers ennemis est contribué par InjuryStepsViewModel au stade AfterInjuries.</summary>
    public int GainedGoldThisGame => Exploration.FoundGold + WyrdstoneSaleValue;
}

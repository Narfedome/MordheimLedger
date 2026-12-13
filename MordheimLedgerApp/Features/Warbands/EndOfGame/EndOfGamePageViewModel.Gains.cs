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
/// - **Or** : GainedGoldThisGame, ajouté au solde unique du wizard au stade AfterExploration
///   (TreasuryGainsAfterScenario -> EndOfGameTreasuryRemaining) ; l'or du scénario y est déjà, contribué par
///   ResultStepsViewModel au stade AfterInjuries.
/// - **Pierres magiques** : FoundThisGameWyrdstoneShards (EndOfGamePageViewModel.PostBattle.cs), déjà
///   central - Exploration + scénario.
/// - **XP** : une seule saisie par guerrier, WarriorOutcomeRow.ExperienceGained (étape Expérience -
///   survie, victoire, scénario...), à part l'XP propre à l'Exploration et aux blessures qui a ses règles.</summary>
public partial class EndOfGamePageViewModel
{
    /// <summary>Objets gagnés pendant cette partie, dans l'ordre des étapes : Exploration, scénario, objets rares
    /// achetés.</summary>
    private IEnumerable<ReserveInflow> ReserveGains() => PendingExplorationItems()
        .Concat(Result.ScenarioRewardItems.Select(p => new ReserveInflow(p.Item, p.MaterialRule, 1)))
        .Concat(RarePurchaseGains());

    /// <summary>Objets rares achetés pendant cette partie (retour utilisateur 2026-09-25 - "les objets rares
    /// n'apparaissent pas dans la réserve").</summary>
    private IEnumerable<ReserveInflow> RarePurchaseGains() =>
        RareItemSearchEntries.Where(e => e.IsPurchased).Select(e => new ReserveInflow(e.SelectedItem!, e.SelectedMaterial, 1));

    /// <summary>Or rapporté par cette partie hors scénario : Exploration (y compris chaque ligne d'un Trésor
    /// Caché/Bande Massacrée), vente de pierres magiques, prisonniers ennemis rançonnés ou vendus.</summary>
    public int GainedGoldThisGame =>
        (ResolvedExplorationOutcome?.Kind == ExplorationOutcomeKind.Gold && int.TryParse(ExplorationGoldAmount, out var gold) ? gold : 0)
        + IndependentOutcomeGold
        + WyrdstoneSaleValue
        + CapturedEnemiesGold;

    /// <summary>Or des lignes Trésor Caché/Bande Massacrée passées - mêmes conditions qu'
    /// ApplyExplorationOutcomeAsync. Absent du solde jusqu'au 2026-11-02 (retour utilisateur - la
    /// trésorerie écrite à Terminer ne correspondait pas à celle affichée).</summary>
    private int IndependentOutcomeGold => IndependentOutcomeEntries
        .Where(e => e.ShowResult && e.IsGold)
        .Sum(e => int.TryParse(e.AmountRoll, out var amount) ? amount : 0);

    /// <summary>Pierres magiques des lignes Trésor Caché/Bande Massacrée passées - même principe
    /// qu'IndependentOutcomeGold, rejoint FoundThisGameWyrdstoneShards (vendables dans la même séance).</summary>
    private int IndependentOutcomeWyrdstoneShards => IndependentOutcomeEntries
        .Where(e => e.ShowResult && e.IsWyrdstone)
        .Sum(e => int.TryParse(e.AmountRoll, out var amount) ? amount : 0);

    /// <summary>Prisonniers ennemis rançonnés/vendus aux esclavagistes - mêmes conditions
    /// qu'ApplyCapturedEnemiesAsync.</summary>
    private int CapturedEnemiesGold => !HasCapturedEnemies ? 0 : CapturedEnemies
        .Where(e => e.SelectedFate is CapturedEnemyFate.Ransomed or CapturedEnemyFate.SoldToSlavers)
        .Sum(e => int.TryParse(e.GoldAmount, out var amount) ? amount : 0);

    /// <summary>Gains de cette partie hors scénario + l'or des Blessures (rançons payées, combats de gladiateur -
    /// WarriorOutcomeRow.TreasuryDelta), ajoutés au stade AfterExploration à la trésorerie d'ouverture et à l'or du
    /// scénario - base de EndOfGameTreasuryRemaining, qui retranche ensuite toutes les dépenses décidées dans le
    /// wizard. Rien n'est écrit avant Terminer.</summary>
    private int TreasuryGainsAfterScenario => GainedGoldThisGame + WarriorRows.Sum(r => r.TreasuryDelta);
}

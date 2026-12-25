using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Réactions de la page aux morts de la partie. Les guerriers eux-mêmes, et qui est encore dans la bande, sont dans
/// <see cref="EndOfGameRoster"/> : une mort s'y lit sur la ligne du guerrier, donc un retour en arrière qui change un jet le ressuscite
/// partout.</summary>
public partial class EndOfGamePageViewModel
{
    /// <summary>Remplacé à chaque nouvelle session (StartSession), vide jusqu'à la fin du chargement.</summary>
    private EndOfGameRoster _roster = null!;

    /// <summary>Une ligne par guerrier engagé, chef d'abord ; annoncée au chargement (InitializeAsync).</summary>
    public IReadOnlyList<WarriorOutcomeRow> WarriorRows => _roster.WarriorRows;

    /// <summary>Reporte sur les lignes du roster les deux morts décidées APRÈS l'étape Blessure, pour que
    /// toutes les étapes suivantes (renvoi, vente, recrutement, réallocation...) et Terminer les voient
    /// comme n'importe quelle autre mort (WarriorOutcomeRow.IsDead) : le Héros dévoré dans la Fosse
    /// (Exploration) et le chef vaincu en duel par Ulli &amp; Marquand (WonDuel décoché = défaite, comme à
    /// Terminer). Idempotente - appelée à chaque changement de PitDevouredHero/WantsDuel/WonDuel et à
    /// chaque changement d'étape ; un retour en arrière qui annule la cause annule la mort.</summary>
    private void SyncPostInjuryDeaths()
    {
        if (WarriorRows.Count == 0) return;

        var devoured = Exploration.PitDevouredHero;
        var sick = Exploration.StatTestSickHero;
        var duelLoser = Mercenaries.DuelLoser;
        // Héros promus compris : désignables pour la Fosse et le Puits (voir EndOfGamePageViewModel.Promotion).
        foreach (var row in AllOutcomeRows)
        {
            row.IsKilledByExploration = ReferenceEquals(row, devoured);
            row.IsSickenedByExploration = ReferenceEquals(row, sick);
            row.IsKilledInDuel = ReferenceEquals(row.Warrior, duelLoser);
        }
    }

    /// <summary>Une mort, ou un retour en arrière qui l'annule, relit tout ce qui dépend du roster vivant. Le groupe Recrutement,
    /// abonné avant la page, a déjà relu ses renforts. Ne touche jamais aux saisies de l'étape Blessure, seule
    /// à décider de la mort.</summary>
    private void OnWarriorDeathStateChanged()
    {
        NotifyRosterChanged();
        NotifyTreasuryChanged();
    }

    /// <summary>Toutes les vues "roster vivant" - aussi rappelée à chaque changement d'étape (les vues
    /// d'étape sont mises en cache, voir OnStepIndexChanged).</summary>
    private void NotifyRosterChanged()
    {
        OnPropertyChanged(nameof(DuelLeaderRow));
        Mercenaries.RefreshRoster();
        Exploration.RefreshRoster();
        Trading.RefreshReallocation();
        Recruitment.RefreshRoster();
        OnPropertyChanged(nameof(StepLabel));
        OnPropertyChanged(nameof(IsLastStep));
    }
}

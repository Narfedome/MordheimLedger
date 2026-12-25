using System.ComponentModel;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Héros promus pendant cette Fin de partie : leurs lignes sont tenues par le groupe Progression
/// (<see cref="Presentation.EndOfGame.Steps.AdvanceStepsViewModel"/>). La page leur ouvre une
/// recherche d'objet rare (groupe Commerce) et prévient le groupe Exploration, qui les compte comme Héros (un dé d'Exploration
/// de plus, résultats qui visent « un de vos Héros »). Pas pour l'Arme bénie : elle vise une ligne d'équipement déjà en base, et celui du
/// promu n'est copié qu'à l'enregistrement.</summary>
public partial class EndOfGamePageViewModel
{
    /// <summary>WarriorRows + lignes des Héros promus : tout ce qui peut porter un jet de Progression.</summary>
    private IEnumerable<WarriorOutcomeRow> AllOutcomeRows => Advances.AllOutcomeRows;

    /// <summary>Lignes des Héros promus à jour (appelée à chaque changement d'étape) ; les choix qui en dépendent sont
    /// relus si une ligne est apparue ou a disparu.</summary>
    private void SyncPromotedHeroRows()
    {
        if (!Advances.SyncPromotedHeroRows()) return;
        Exploration.PromotedHeroesChanged(null);
        OnPropertyChanged(nameof(StepLabel));
        OnPropertyChanged(nameof(IsLastStep));
    }

    /// <summary>Un Héros promu fait sa recherche d'objet rare, comme les autres Héros.</summary>
    private void OnPromotedHeroRowAdded(WarriorOutcomeRow row)
    {
        row.PropertyChanged += OnPromotedHeroRowChanged;
        Trading.AddSearch(row);
    }

    private void OnPromotedHeroRowRemoved(WarriorOutcomeRow row)
    {
        Trading.RemoveSearch(row);
        row.PropertyChanged -= OnPromotedHeroRowChanged;
        // Un choix d'Exploration qui le désignait retombe sur « aucun » plutôt que de viser un Héros disparu.
        Exploration.PromotedHeroesChanged(row);
    }

    /// <summary>Même rafraîchissement que l'abonnement aux WarriorRows (InitializeAsync) pour ce qui concerne un Héros
    /// promu : second passage Progression.</summary>
    private void OnPromotedHeroRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WarriorOutcomeRow.DistributedExplorationExperience) or nameof(WarriorOutcomeRow.LeaderExplorationExperience))
        {
            OnPropertyChanged(nameof(StepLabel));
            OnPropertyChanged(nameof(IsLastStep));
        }
    }
}

using System.ComponentModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Héros promus pendant cette Fin de partie : leurs lignes sont tenues par le groupe Progression
/// (<see cref="Presentation.EndOfGame.Steps.AdvanceStepsViewModel"/>). La page, qui tient encore l'Exploration et les
/// objets rares, leur attache une recherche d'objet rare et les compte comme Héros (un dé d'Exploration de plus, résultats
/// qui visent « un de vos Héros »). Pas pour l'Arme bénie : elle vise une ligne d'équipement déjà en base, et celui du
/// promu n'est copié qu'à l'enregistrement.</summary>
public partial class EndOfGamePageViewModel
{
    private PromotionContext _promotionContext = new(0, []);

    private IEnumerable<WarriorOutcomeRow> PromotedHeroRows => Advances.PromotedHeroRows;

    /// <summary>WarriorRows + lignes des Héros promus : tout ce qui peut porter un jet de Progression.</summary>
    private IEnumerable<WarriorOutcomeRow> AllOutcomeRows => Advances.AllOutcomeRows;

    /// <summary>Lignes du récapitulatif : chaque guerrier, puis chaque Héros promu (ce que l'Exploration lui apporte).</summary>
    public List<WarriorOutcomeRow> RecapWarriorRows => AllOutcomeRows.ToList();

    /// <summary>Héros encore en vie désignables par un résultat d'Exploration, promus compris.</summary>
    private List<WarriorOutcomeRow> ExplorationEligibleHeroes =>
        WarriorRows.Where(r => r.IsHero && !r.IsDeadFromInjuries).Concat(PromotedHeroRows).ToList();

    /// <summary>Promotions dont le Héros est déjà constitué (nom et deux listes choisis).</summary>
    private IEnumerable<(AdvanceRollEntry Entry, Warrior Hero)> PromotedHeroes => Advances.PromotedHeroes;

    /// <summary>Un dé d'Exploration par Héros promu - le modèle a survécu à la bataille (il a gagné de l'XP).</summary>
    private int PromotedHeroCount => Advances.PromotionCount;

    /// <summary>Lignes des Héros promus à jour (appelée à chaque changement d'étape) ; les choix qui en dépendent sont
    /// relus si une ligne est apparue ou a disparu.</summary>
    private void SyncPromotedHeroRows()
    {
        if (!Advances.SyncPromotedHeroRows()) return;
        OnPropertyChanged(nameof(HasEligibleHeroesForRareItems));
        OnPropertyChanged(nameof(SentHeroOptions));
        OnPropertyChanged(nameof(StatTestHeroOptions));
        OnPropertyChanged(nameof(DistributedExperienceEligibleHeroes));
        OnPropertyChanged(nameof(DistributedExperienceRemaining));
        OnPropertyChanged(nameof(StepLabel));
        OnPropertyChanged(nameof(IsLastStep));
    }

    /// <summary>Un Héros promu fait sa recherche d'objet rare, comme les autres Héros.</summary>
    private void OnPromotedHeroRowAdded(WarriorOutcomeRow row)
    {
        row.PropertyChanged += OnPromotedHeroRowChanged;
        var search = new RareItemSearchEntry(row, Loc, _ownedEquipmentItemIds);
        search.PropertyChanged += OnRareItemSearchEntryChanged;
        RareItemSearchEntries.Add(search);
    }

    private void OnPromotedHeroRowRemoved(WarriorOutcomeRow row)
    {
        foreach (var search in RareItemSearchEntries.Where(s => s.Hero == row).ToList())
        {
            search.PropertyChanged -= OnRareItemSearchEntryChanged;
            RareItemSearchEntries.Remove(search);
        }
        row.PropertyChanged -= OnPromotedHeroRowChanged;
        // Un choix d'Exploration qui le désignait retombe sur « aucun » plutôt que de viser un Héros disparu.
        if (SentHero == row) SelectedSentHeroOption = SentHeroOptions[0];
        if (StatTestHero == row) SelectedStatTestHeroOption = StatTestHeroOptions[0];
    }

    /// <summary>Même rafraîchissement que l'abonnement aux WarriorRows (InitializeAsync) pour ce qui concerne un Héros
    /// promu : XP répartie et second passage Progression.</summary>
    private void OnPromotedHeroRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WarriorOutcomeRow.DistributedExplorationExperience) or nameof(WarriorOutcomeRow.LeaderExplorationExperience))
        {
            OnPropertyChanged(nameof(StepLabel));
            OnPropertyChanged(nameof(IsLastStep));
        }
        if (e.PropertyName == nameof(WarriorOutcomeRow.DistributedExplorationExperience))
            OnPropertyChanged(nameof(DistributedExperienceRemaining));
    }
}

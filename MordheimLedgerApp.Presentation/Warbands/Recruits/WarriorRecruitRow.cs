using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.Warbands.Recruits;

/// <summary>Un type de guerrier recrutable (WarriorRecruitListView) : effectif choisi et recrues en brouillon, créées en base à
/// l'enregistrement seulement.</summary>
public partial class WarriorRecruitRow : ObservableObject
{
    private readonly ILocalizer _loc;

    public WarriorArchetype Archetype { get; }

    /// <summary>Nom lu par ChipView.</summary>
    public string Name => Archetype.Name;
    public int Cost => Archetype.Cost;

    public string CostDisplay => $"{Cost} {_loc["LibGoldCrownsAbbr"]}";

    public bool IsHero => Archetype.IsHero;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountDisplay))]
    [NotifyPropertyChangedFor(nameof(CanDecrement))]
    private int count;

    public bool CanDecrement => Count > 0;

    /// <summary>Un par Héros recruté ; vide pour un type d'Hommes de main.</summary>
    public ObservableCollection<WarriorNameSlot> NameSlots { get; } = new();

    /// <summary>Groupes d'Hommes de main recrutés ; vide pour un type de Héros.</summary>
    public ObservableCollection<HenchmanGroupDraft> HenchmanGroupDrafts { get; } = new();

    /// <summary>Effectif déjà dans la bande et absent de <see cref="Count"/> : en Fin de partie, qui ne compte ici que les
    /// nouvelles recrues. 0 dans l'assistant de création, où les guerriers en base ont leur brouillon.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountDisplay))]
    private int externalHeadCount;

    public string CountDisplay => $"{Count + ExternalHeadCount}/{(Archetype.MaxCount?.ToString() ?? "∞")}";

    /// <summary>Poussé par l'écran de recrutement : budget et effectif de la bande dépendent aussi des autres lignes.</summary>
    [ObservableProperty]
    private bool canIncrement = true;

    /// <summary>Bande déjà sauvegardée, rouverte pour édition.</summary>
    public bool IsEditingWarband { get; }

    /// <summary>Effectif déjà en base, donc déjà payé, des recrues encore présentes.</summary>
    public int ExistingCount => NameSlots.Count(s => s.ExistingWarrior != null)
        + HenchmanGroupDrafts.Where(g => g.ExistingWarrior != null).Sum(g => g.BaselineHeadCount);

    public WarriorRecruitRow(WarriorArchetype archetype, ILocalizer loc, bool isEditingWarband = false)
    {
        Archetype = archetype;
        _loc = loc;
        IsEditingWarband = isEditingWarband;
    }
}

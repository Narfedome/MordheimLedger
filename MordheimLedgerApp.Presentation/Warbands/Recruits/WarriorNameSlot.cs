using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Presentation.Warbands.Recruits;

/// <summary>Un Héros recruté, en brouillon. Il se reconnaît à son instance, la même jusqu'à l'enregistrement.</summary>
public partial class WarriorNameSlot : RecruitSlot
{
    /// <summary>Nom saisi, vide tant qu'il ne l'est pas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayLabel))]
    private string name = string.Empty;

    /// <summary>Nom de son type, numéroté (« Champion 2 ») si plusieurs recrues le partagent ; tenu à jour par l'écran de
    /// recrutement, seul à voir les autres recrues.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayLabel))]
    private string archetypeLabel = string.Empty;

    /// <summary>Titre de sa carte à l'étape Équipement, avant l'étape Noms : seul un Héros déjà en base a son nom.</summary>
    public string DisplayLabel => ExistingWarrior != null ? Name : ArchetypeLabel;

    public WarriorNameSlot(WarriorRecruitRow row, bool isExistingWarband, Warrior? existingWarrior = null) : base(row, isExistingWarband, existingWarrior)
    {
        archetypeLabel = row.Archetype.Name;
        if (existingWarrior is not null) name = existingWarrior.Name;
    }
}

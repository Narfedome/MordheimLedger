using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Presentation.Warbands.Recruits;

/// <summary>Un groupe nommé d'Hommes de main d'un même type, avec son équipement partagé. Un type recruté démarre avec un seul
/// groupe ; le joueur le divise pour l'équiper autrement (livre des règles, « Warband roster » : chaque groupe a un nom).</summary>
public partial class HenchmanGroupDraft : RecruitSlot
{
    [ObservableProperty]
    private string name;

    /// <summary>Effectif de ce groupe : la somme des groupes d'une ligne vaut <see cref="WarriorRecruitRow.Count"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSplit))]
    private int count;

    /// <summary>Vrai aussi pour un type sans équipement : des groupes distincts ont leur propre expérience et leurs propres
    /// pertes.</summary>
    public bool CanSplit => Count > 1;

    public HenchmanGroupDraft(WarriorRecruitRow row, string name, int count, bool isExistingWarband, Warrior? existingWarrior = null) : base(row, isExistingWarband, existingWarrior)
    {
        this.name = name;
        this.count = count;
    }
}

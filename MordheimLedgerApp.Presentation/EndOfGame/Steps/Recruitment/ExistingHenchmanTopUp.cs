using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

/// <summary>Recrues ajoutées à un groupe d'Hommes de main de la bande (livre des règles, « New Recruits and Existing Henchman
/// Groups ») : chacune prend l'expérience du groupe sur le jet des vétérans (« you can hire as many warriors as you wish, as
/// long as their combined Experience does not exceed your dice roll ») et reçoit d'office l'équipement du groupe, servi par la
/// réserve d'abord.</summary>
public partial class ExistingHenchmanTopUp : ObservableObject
{
    private readonly WarriorRecruitRow _archetypeRow;
    private readonly ILocalizer _loc;

    public WarriorOutcomeRow Row { get; }

    public string Name => Row.Warrior.Name;

    /// <summary>Expérience du groupe, gains de cette Fin de partie compris (le guerrier n'est modifié qu'à Terminer) : c'est elle
    /// que le jet des vétérans limite.</summary>
    public int GroupExperience => Row.Warrior.Experience + Row.ExperienceGained + Row.SeriousInjuryBonusExperience + Row.ExplorationBonusExperience;

    /// <summary>Coût de recrutement du type, sans équipement ni surtaxe.</summary>
    public int ArchetypeCost => _archetypeRow.Cost;

    public int WarriorArchetypeId => _archetypeRow.Archetype.Id;

    /// <summary>Plafond de ce type dans la bande, null sans plafond.</summary>
    public int? MaxCountForType => _archetypeRow.Archetype.MaxCount;

    /// <summary>Effectif de ce type dans la bande sans ces recrues, autres recrues comprises, poussé par l'écran de recrutement.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountDisplay))]
    private int existingCountForType;

    public string CountDisplay => $"{ExistingCountForType + AddCount}/{(MaxCountForType?.ToString() ?? "∞")}";

    /// <summary>Équipement d'une figurine du groupe après les ventes, poussé par l'écran de recrutement : celui que reçoit chaque
    /// recrue.</summary>
    [ObservableProperty]
    private IReadOnlyList<WarriorEquipment> currentEquipment;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAddCount))]
    [NotifyPropertyChangedFor(nameof(CountDisplay))]
    private int addCount;

    public bool HasAddCount => AddCount > 0;

    /// <summary>Détail du coût, poussé par l'écran de recrutement : les groupes se partagent la réserve, dans l'ordre.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StashItemsUsedDisplay))]
    private HenchmanTopUpCostBreakdown breakdown = new(0, Array.Empty<HenchmanEquipmentCostLine>(), 0, 0);

    public string StashItemsUsedDisplay => Breakdown.HasStashSavings
        ? string.Format(_loc["EndOfGameRecruitStashUsedFormat"], Breakdown.StashItemsUsed)
        : string.Empty;

    public ExistingHenchmanTopUp(WarriorOutcomeRow row, WarriorRecruitRow archetypeRow, ILocalizer loc)
    {
        Row = row;
        _archetypeRow = archetypeRow;
        _loc = loc;
        currentEquipment = row.Warrior.Equipment;
    }
}

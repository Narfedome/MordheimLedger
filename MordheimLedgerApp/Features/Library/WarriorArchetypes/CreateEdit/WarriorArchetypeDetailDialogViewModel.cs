using System.Linq;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Features.Library.WarriorArchetypes.CreateEdit;

/// <summary>Read-only recap of WarriorArchetypeEditDialog - single scrollable view rather than the
/// Edit dialog's 3-step wizard (no other Codex detail dialog uses multiple steps).</summary>
public partial class WarriorArchetypeDetailDialogViewModel : ReadOnlyDialogViewModel
{
    public WarriorArchetype Item { get; }
    public string RoleDisplay { get; }
    public string MaxCountDisplay { get; }
    public string MinCountDisplay { get; }
    public string EquipmentListDisplay { get; }
    public string RaceDisplay { get; }

    /// <summary>Section « Mort du chef » (1.6) : seulement si le type a un réglage à montrer.</summary>
    public bool HasLeaderDeathSettings => Item.IsDesignatedSuccessor || Item.CanBeRehiredAfterDeath;

    /// <summary>Already resolved by the caller (WarbandArchetypeDetailDialogViewModel, which already
    /// fetches the warband's EquipmentLists for its own Équipement tab) - avoids a second fetch just to
    /// resolve Item.EquipmentListId here. Id+Name only (NamedRef) - that's all this lookup needs.</summary>
    public WarriorArchetypeDetailDialogViewModel(WarriorArchetype item, IReadOnlyList<NamedRef> warbandEquipmentLists, string? raceName = null)
    {
        Item = item;
        Title = item.Name;
        RoleDisplay = item.IsHero ? Loc["WarriorRoleHeroSingular"] : Loc["WarriorRoleHenchmanSingular"];
        MaxCountDisplay = item.MaxCount?.ToString() ?? "—";
        RaceDisplay = raceName ?? Loc["RaceOfWarband"];
        MinCountDisplay = item.MinCount?.ToString() ?? "—";
        EquipmentListDisplay = item.EquipmentListId is { } listId
            ? warbandEquipmentLists.FirstOrDefault(l => l.Id == listId)?.Name ?? Loc["WarriorArchetypeEquipmentListNone"]
            : Loc["WarriorArchetypeEquipmentListNone"];
    }

    [RelayCommand]
    private Task ShowSpecialRuleDetail(SpecialRule rule) => ShowChipDetailAsync(rule.Name, rule.Description);
}

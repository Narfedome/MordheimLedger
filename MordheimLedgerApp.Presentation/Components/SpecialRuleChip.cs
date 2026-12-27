using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.Components;

/// <summary>Une puce « Règles spéciales » d'un guerrier (Warbands.WarriorRosterBuilder) : ChipView affiche Name, et le toucher
/// ouvre la fiche de la règle du Codex.</summary>
public sealed class SpecialRuleChip
{
    public required SpecialRule Item { get; init; }
    public required string Name { get; init; }
}

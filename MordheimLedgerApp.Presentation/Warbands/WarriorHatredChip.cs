using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Presentation.Warbands;

/// <summary>Une puce « Haine : X » de la fiche d'un guerrier. Deux sources dans la même liste : une Rancune (blessure grave, Item
/// posé), ou une règle spéciale ou une compétence qui désigne sa cible (Item null). Les deux ouvrent la règle de Haine du
/// livre.</summary>
public sealed class WarriorHatredChip
{
    public WarriorHatred? Item { get; init; }
    public required string Name { get; init; }
}

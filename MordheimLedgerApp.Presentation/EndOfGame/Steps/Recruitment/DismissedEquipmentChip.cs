using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

/// <summary>Puce « Équipement récupéré » de l'étape Renvoyer : un objet rendu à la réserve, « Épée (G) x3 ».</summary>
public sealed class DismissedEquipmentChip
{
    public EquipmentItem Item { get; }
    public SpecialRule? MaterialRule { get; }
    public string Name { get; }

    public DismissedEquipmentChip(EquipmentItem item, SpecialRule? materialRule, int quantity)
    {
        Item = item;
        MaterialRule = materialRule;
        var name = materialRule?.Abbreviation is { Length: > 0 } abbr ? $"{item.Name} ({abbr})" : item.Name;
        Name = quantity > 1 ? $"{name} x{quantity}" : name;
    }
}

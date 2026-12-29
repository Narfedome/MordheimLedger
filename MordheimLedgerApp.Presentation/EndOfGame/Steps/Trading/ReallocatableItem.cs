using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Un objet que Réallouer peut déplacer, chez son porteur. Sa source est l'une des trois : la ligne d'un guerrier, une
/// ligne de la réserve finale (par sa clé) ou le choix d'une recrue.</summary>
public sealed class ReallocatableItem
{
    public WarriorEquipment? CarriedLine { get; }
    public ReserveLineKey? ReserveKey { get; }
    public EquipmentPick? RecruitPick { get; }

    public ReallocationCarrier Carrier { get; }
    public EquipmentItem Item { get; }
    public SpecialRule? MaterialRule { get; }
    public SpecialRule? BlessingRule { get; }
    public int? FoundValueOverride { get; }
    public string Name { get; }

    /// <summary>Exemplaires déplaçables ; toujours 1 chez une recrue, par figurine dans un groupe d'Hommes de main.</summary>
    public int Quantity { get; }

    /// <param name="quantity">Exemplaires encore à lui, ventes de cette Fin de partie retranchées.</param>
    public ReallocatableItem(ReallocationCarrier carrier, WarriorEquipment line, int quantity)
    {
        Carrier = carrier;
        CarriedLine = line;
        Item = line.Item;
        MaterialRule = line.MaterialRule;
        BlessingRule = line.BlessingRule;
        FoundValueOverride = line.FoundValueOverride;
        Quantity = quantity;
        Name = CarriedEquipment.NameOf(line, quantity);
    }

    public ReallocatableItem(ReallocationCarrier carrier, ReserveLine line)
    {
        Carrier = carrier;
        ReserveKey = line.Key;
        Item = line.Item;
        MaterialRule = line.MaterialRule;
        FoundValueOverride = line.FoundValueOverride;
        Quantity = line.Quantity;
        Name = line.Quantity > 1 ? $"{line.NameDisplay} x{line.Quantity}" : line.NameDisplay;
    }

    public ReallocatableItem(ReallocationCarrier carrier, EquipmentPick pick)
    {
        Carrier = carrier;
        RecruitPick = pick;
        Item = pick.Item;
        MaterialRule = pick.MaterialRule;
        Quantity = 1;
        Name = pick.Name;
    }
}

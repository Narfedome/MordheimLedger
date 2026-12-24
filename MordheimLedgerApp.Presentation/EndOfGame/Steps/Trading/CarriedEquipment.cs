using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Une partie d'une ligne d'équipement portée.</summary>
public static class CarriedEquipment
{
    /// <summary>Nom affiché de la ligne (WarriorEquipment.NameDisplay) si elle n'avait que <paramref name="quantity"/>
    /// exemplaires.</summary>
    public static string NameOf(WarriorEquipment line, int quantity) => new WarriorEquipment
    {
        Item = line.Item,
        MaterialRule = line.MaterialRule,
        BlessingRule = line.BlessingRule,
        Quantity = quantity,
    }.NameDisplay;
}

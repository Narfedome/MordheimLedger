using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Core.Rules;

/// <summary>Équipement de départ d'un Franc-Tireur engagé : son équipement fixe (HiredSword.StartingEquipmentIds) plus le
/// lot choisi parmi HiredSword.StartingEquipmentChoices (Garde du Corps Ogre, Tueur de Trolls). Les doublons sont gardés :
/// deux Épées dans un lot = deux Épées portées.</summary>
public static class HiredSwordLoadouts
{
    /// <summary>Lot réellement retenu : null s'il n'y a aucun lot, le premier si choiceIndex est null ou hors bornes.</summary>
    public static int? EffectiveChoiceIndex(HiredSword hiredSword, int? choiceIndex)
    {
        if (hiredSword.StartingEquipmentChoices.Count == 0) return null;
        return choiceIndex is { } index && index >= 0 && index < hiredSword.StartingEquipmentChoices.Count ? index : 0;
    }

    /// <summary>Ids de l'équipement fixe puis du lot retenu, dans l'ordre, doublons compris.</summary>
    public static List<int> StartingEquipmentIds(HiredSword hiredSword, int? choiceIndex)
    {
        var ids = new List<int>(hiredSword.StartingEquipmentIds);
        if (EffectiveChoiceIndex(hiredSword, choiceIndex) is { } index)
            ids.AddRange(hiredSword.StartingEquipmentChoices[index]);
        return ids;
    }

    /// <summary>StartingEquipmentIds résolus contre le catalogue, voir Resolve.</summary>
    public static List<EquipmentItem> StartingEquipment(HiredSword hiredSword, int? choiceIndex, IReadOnlyCollection<EquipmentItem> catalogue) =>
        Resolve(StartingEquipmentIds(hiredSword, choiceIndex), catalogue);

    /// <summary>Objets du catalogue désignés par une liste d'ids, dans l'ordre et doublons compris (deux Épées = deux
    /// objets) ; un id absent du catalogue est ignoré. Sert aussi au Codex (équipement fixe et lots en édition).</summary>
    public static List<EquipmentItem> Resolve(IEnumerable<int> ids, IReadOnlyCollection<EquipmentItem> catalogue)
    {
        var byId = catalogue.ToDictionary(e => e.Id);
        return ids.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
    }
}

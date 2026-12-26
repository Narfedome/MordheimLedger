using SQLite;

namespace MordheimLedgerApp.Core.Data.Entities.Library;

/// <summary>One piece of a HiredSword's fixed starting equipment (e.g. Pit Fighter: Morning star,
/// Helmet, Spiked gauntlet) - references a real EquipmentItem catalogue row, same idea as
/// EquipmentListItemEntity.</summary>
public class HiredSwordEquipmentEntity
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    [Indexed]
    public int HiredSwordId { get; set; }

    public int EquipmentItemId { get; set; }

    /// <summary>Null = équipement fixe (HiredSword.StartingEquipmentIds) ; k = membre du lot au choix n° k
    /// (HiredSword.StartingEquipmentChoices[k]). Une ligne par exemplaire : deux Épées = deux lignes.</summary>
    public int? ChoiceIndex { get; set; }
}

using MordheimLedgerApp.Core.Models.Library;
using SQLite;

namespace MordheimLedgerApp.Core.Data.Entities.Library;

public class EquipmentItemEntity
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    public string NameKey { get; set; } = string.Empty;
    public EquipmentCategory Category { get; set; }
    public int Cost { get; set; }
    public int? Rarity { get; set; }
    public int? CostRandomMax { get; set; }
    public string? DescriptionKey { get; set; }
    public ContentSource Source { get; set; }
    public string? Publication { get; set; }
    public PublicationGrade? Grade { get; set; }

    /// <summary>Identifiant stable du contenu officiel (id slug du JSON de seed, ex. "equipment.sword"),
    /// jamais modifié ni réattribué - null pour une entrée créée par l'utilisateur.</summary>
    [Indexed]
    public string? OfficialId { get; set; }
    public string? ImagePath { get; set; }
    public bool IsFreeDagger { get; set; }

    /// <summary>Only populated when Category is Animal - see EquipmentItem's equivalent fields.</summary>
    public int? Movement { get; set; }
    public int? WeaponSkill { get; set; }
    public int? BallisticSkill { get; set; }
    public int? Strength { get; set; }
    public int? Toughness { get; set; }
    public int? Wounds { get; set; }
    public int? Initiative { get; set; }
    public int? Attacks { get; set; }
    public int? Leadership { get; set; }
    public SkillCategory? GrantsSkillCategory { get; set; }
    public string? GrantsSpecificSkillOfficialId { get; set; }
    public int? GrantsRareItemSearchBonus { get; set; }
    public bool IsSellable { get; set; }
    public int? GrantsBonusExplorationDice { get; set; }
    public Rules.CharacteristicField? RaisesCharacteristicMax { get; set; }

    /// <summary>EquipmentItem.SingleUse sérialisé (SingleUseJson), null = objet ordinaire.</summary>
    public string? SingleUseJson { get; set; }

    /// <summary>Ids de Race séparés par des virgules - voir EquipmentItem.NoEffectOnRaceIds.</summary>
    public string? NoEffectOnRaceIds { get; set; }

    public int? LostAfterOutOfActionOn { get; set; }
    public bool LostAfterOutOfActionLeaderOnly { get; set; }

    /// <summary>See Models.Library.EquipmentItem.IsUniqueArtefact.</summary>
    public bool IsUniqueArtefact { get; set; }

    /// <summary>See Models.Library.EquipmentItem.IsExplorationOnly.</summary>
    public bool IsExplorationOnly { get; set; }
}

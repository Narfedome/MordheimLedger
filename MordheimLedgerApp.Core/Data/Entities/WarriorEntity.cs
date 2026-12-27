using MordheimLedgerApp.Core.Models;
using SQLite;

namespace MordheimLedgerApp.Core.Data.Entities;

public class WarriorEntity
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    [Indexed]
    public int WarbandId { get; set; }

    /// <summary>Null when this row was recruited from a HiredSword instead (see HiredSwordId) - exactly
    /// one of the two is ever set. See Models.Warrior's class doc for the invariant.</summary>
    [Indexed]
    public int? WarriorArchetypeId { get; set; }

    /// <summary>Null for an ordinary Hero/Henchman (recruited from a WarriorArchetype instead, see
    /// WarriorArchetypeId). Non-null identifies which HiredSword catalogue entry this row was recruited
    /// from - see Models.Warrior.IsHiredSword.</summary>
    [Indexed]
    public int? HiredSwordId { get; set; }

    /// <summary>Snapshot of HiredSword.BaseRating at recruitment (see Models.Warrior.
    /// HiredSwordBaseRating) - null for an ordinary Hero/Henchman, whose Rating contribution is derived
    /// from IsLargeCreature instead.</summary>
    public int? HiredSwordBaseRating { get; set; }

    /// <summary>See Models.Warrior.HiredSwordUpkeepPrepaid.</summary>
    public bool HiredSwordUpkeepPrepaid { get; set; }

    /// <summary>See Models.Warrior.DramatisPersonaId.</summary>
    [Indexed]
    public int? DramatisPersonaId { get; set; }

    /// <summary>See Models.Warrior.DramatisPersonaRatingBonus.</summary>
    public int? DramatisPersonaRatingBonus { get; set; }

    /// <summary>See Models.Warrior.IsHostileThisBattle.</summary>
    public bool IsHostileThisBattle { get; set; }

    public int EnemiesOutOfAction { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>See Models.Warrior.PhotoPath.</summary>
    public string? PhotoPath { get; set; }

    public bool IsHero { get; set; }
    public int Cost { get; set; }
    public int Experience { get; set; }
    public WarriorStatus Status { get; set; } = WarriorStatus.Active;
    public int SickGamesRemaining { get; set; }

    /// <summary>See Models.Warrior.HeadCount - always 1 for a Hero, living headcount of the Henchman
    /// group this row represents otherwise.</summary>
    public int HeadCount { get; set; } = 1;

    public int Movement { get; set; }
    public string? MovementOverride { get; set; }
    public int WeaponSkill { get; set; }
    public int BallisticSkill { get; set; }
    public int Strength { get; set; }
    public int Toughness { get; set; }
    public int Wounds { get; set; }
    public int Initiative { get; set; }
    public int Attacks { get; set; }
    public int Leadership { get; set; }

    /// <summary>See Models.Warrior.StartingMovement/etc - snapshot at row creation, never updated after.</summary>
    public int StartingMovement { get; set; }
    public int StartingWeaponSkill { get; set; }
    public int StartingBallisticSkill { get; set; }
    public int StartingStrength { get; set; }
    public int StartingToughness { get; set; }
    public int StartingWounds { get; set; }
    public int StartingInitiative { get; set; }
    public int StartingAttacks { get; set; }
    public int StartingLeadership { get; set; }

    /// <summary>Null = no animal assigned. The warrior's stats aren't merged with the animal's - it's
    /// tracked as its own separate profile, resolved from EquipmentItemEntity (Category == Animal) by
    /// WarbandService (see Models.Warrior.Animal).</summary>
    public int? AnimalId { get; set; }

    public int? EquipmentListId { get; set; }
    public bool CanUseEquipment { get; set; } = true;

    /// <summary>Comma-separated SkillCategory member names - see Warrior.AllowedSkillCategories /
    /// WarriorArchetypeEntity.AllowedSkillCategories (same storage convention, copied at recruitment).</summary>
    public string? AllowedSkillCategories { get; set; }

    public bool IsLargeCreature { get; set; }
    public bool GainsExperience { get; set; } = true;
    public bool IsLeader { get; set; }
    public bool CastsAsSuccessor { get; set; }
    public bool HasPendingSuccessorSpell { get; set; }

    public int? AddictedToEquipmentItemId { get; set; }

    /// <summary>Ids de SpecialRule séparés par des virgules - voir Warrior.GainedSpecialRuleIds.</summary>
    public string? GainedSpecialRuleIds { get; set; }

    public OutOfPlayReason OutReason { get; set; }
    public string? EquipmentAtDeparture { get; set; }
    public int? ExtraMagicSchoolId { get; set; }

    /// <summary>See Models.Warrior's racial-maximum snapshot fields (copied from the recruiting
    /// WarriorArchetype's RacialProfile at recruitment).</summary>
    public int? MaxMovement { get; set; }
    public int? MaxWeaponSkill { get; set; }
    public int? MaxBallisticSkill { get; set; }
    public int? MaxStrength { get; set; }
    public int? MaxToughness { get; set; }
    public int? MaxWounds { get; set; }
    public int? MaxInitiative { get; set; }
    public int? MaxAttacks { get; set; }
    public int? MaxLeadership { get; set; }

    /// <summary>Comma-separated CharacteristicField member names - see Models.Warrior.
    /// IncreasedCharacteristics (same storage convention as AllowedSkillCategories).</summary>
    public string? IncreasedCharacteristics { get; set; }
}

using MordheimLedgerApp.Core.Data.Entities;
using MordheimLedgerApp.Core.Data.Entities.Library;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Core.Data;

/// <summary>
/// Entity &lt;-&gt; model conversions, centralized: a field added to a model only needs mapping here
/// (see DmTools' EntityMapping for the rationale — duplicated mapping blocks in data services risk
/// silent omissions on new fields), and the round-trip is covered by unit tests.
/// </summary>
public static class EntityMapping
{
    /// <summary>Resolves a translation key against an already-fetched (Key, LanguageCode) → Value
    /// dictionary for the requested language (see LibraryService.ResolveTranslationsAsync) - falls
    /// back to the raw key itself (visible placeholder rather than blank) if nothing was resolved.</summary>
    internal static string ResolveName(string key, IReadOnlyDictionary<string, string> translations) =>
        translations.GetValueOrDefault(key, key);

    private static string? ResolveDescription(string? key, IReadOnlyDictionary<string, string> translations) =>
        key is null ? null : translations.GetValueOrDefault(key, key);


    public static Warband ToModel(this WarbandEntity e) => new()
    {
        Id = e.Id,
        CampaignId = e.CampaignId,
        WarbandArchetypeId = e.WarbandArchetypeId,
        Name = e.Name,
        Treasury = e.Treasury,
        WyrdstoneShards = e.WyrdstoneShards,
        PendingExplorationBonusDie = e.PendingExplorationBonusDie,
        NextGameNote = e.NextGameNote,
        HasCatacombReroll = e.HasCatacombReroll,
        GameInProgress = e.GameInProgress,
        IsArchived = e.IsArchived,
        ArchivedAt = e.ArchivedAt,
        OpponentRatings = ParseRatings(e.OpponentRatings),
        Notes = e.Notes
    };

    public static WarbandEntity ToEntity(this Warband m) => new()
    {
        Id = m.Id,
        CampaignId = m.CampaignId,
        WarbandArchetypeId = m.WarbandArchetypeId,
        Name = m.Name,
        Treasury = m.Treasury,
        WyrdstoneShards = m.WyrdstoneShards,
        PendingExplorationBonusDie = m.PendingExplorationBonusDie,
        NextGameNote = m.NextGameNote,
        HasCatacombReroll = m.HasCatacombReroll,
        GameInProgress = m.GameInProgress,
        IsArchived = m.IsArchived,
        ArchivedAt = m.ArchivedAt,
        OpponentRatings = m.OpponentRatings.Count == 0 ? null : string.Join(',', m.OpponentRatings),
        Notes = m.Notes
    };

    public static WarbandArchetype ToModel(this WarbandArchetypeEntity e, IReadOnlyDictionary<string, string> translations,
        IReadOnlyDictionary<int, List<SpecialRule>>? specialRulesByWarbandId = null,
        IReadOnlyDictionary<int, List<MagicSchool>>? magicSchoolsByWarbandId = null,
        IReadOnlyDictionary<int, Race>? racesById = null) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Source = e.Source,
        Publication = e.Publication,
        OfficialId = e.OfficialId,
        Grade = e.Grade,
        StartingTreasury = e.StartingTreasury,
        MaxWarriors = e.MaxWarriors,
        MinWarriors = e.MinWarriors,
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        ImagePath = e.ImagePath ?? string.Empty,
        SpecialRules = specialRulesByWarbandId?.GetValueOrDefault(e.Id) ?? new List<SpecialRule>(),
        MagicSchools = magicSchoolsByWarbandId?.GetValueOrDefault(e.Id) ?? new List<MagicSchool>(),
        SuccessorLearnsMagic = e.SuccessorLearnsMagic,
        RaceId = e.RaceId,
        Race = racesById?.GetValueOrDefault(e.RaceId)
    };

    public static WarbandArchetypeEntity ToEntity(this WarbandArchetype m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        Source = m.Source,
        Publication = m.Publication,
        OfficialId = m.OfficialId,
        Grade = m.Grade,
        StartingTreasury = m.StartingTreasury,
        MaxWarriors = m.MaxWarriors,
        MinWarriors = m.MinWarriors,
        DescriptionKey = m.DescriptionKey,
        ImagePath = m.ImagePath,
        SuccessorLearnsMagic = m.SuccessorLearnsMagic,
        RaceId = m.RaceId
    };

    public static WarriorArchetype ToModel(this WarriorArchetypeEntity e, IReadOnlyDictionary<string, string> translations,
        IReadOnlyDictionary<int, List<SpecialRule>>? specialRulesByWarriorArchetypeId = null,
        IReadOnlyDictionary<int, RacialProfile>? racialProfilesById = null) => new()
    {
        Id = e.Id,
        WarbandArchetypeId = e.WarbandArchetypeId,
        Name = ResolveName(e.NameKey, translations),
        IsHero = e.IsHero,
        Cost = e.Cost,
        Source = e.Source,
        Publication = e.Publication,
        Grade = e.Grade,
        OfficialId = e.OfficialId,
        MaxCount = e.MaxCount,
        MinCount = e.MinCount,
        Movement = e.Movement,
        MovementOverride = e.MovementOverride,
        WeaponSkill = e.WeaponSkill,
        BallisticSkill = e.BallisticSkill,
        Strength = e.Strength,
        Toughness = e.Toughness,
        Wounds = e.Wounds,
        Initiative = e.Initiative,
        Attacks = e.Attacks,
        Leadership = e.Leadership,
        StartingExperience = e.StartingExperience,
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        IsSpellcaster = e.IsSpellcaster,
        CanBuyMutations = e.CanBuyMutations,
        MustStartWithMutation = e.MustStartWithMutation,
        ImagePath = e.ImagePath ?? string.Empty,
        SpecialRules = specialRulesByWarriorArchetypeId?.GetValueOrDefault(e.Id) ?? new List<SpecialRule>(),
        EquipmentListId = e.EquipmentListId,
        CanUseEquipment = e.CanUseEquipment,
        AllowedSkillCategories = ParseSkillCategories(e.AllowedSkillCategories),
        IsLargeCreature = e.IsLargeCreature,
        GainsExperience = e.GainsExperience,
        IsLeader = e.IsLeader,
        IsDesignatedSuccessor = e.IsDesignatedSuccessor,
        CanBeRehiredAfterDeath = e.CanBeRehiredAfterDeath,
        RacialProfileId = e.RacialProfileId,
        RacialProfile = racialProfilesById?.GetValueOrDefault(e.RacialProfileId),
        RaceId = e.RaceId
    };

    private static List<int> ParseRatings(string? csv) =>
        string.IsNullOrWhiteSpace(csv) ? new List<int>() : csv.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();

    private static List<SkillCategory> ParseSkillCategories(string? csv) =>
        string.IsNullOrEmpty(csv)
            ? new List<SkillCategory>()
            : csv.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<SkillCategory>).ToList();

    public static WarriorArchetypeEntity ToEntity(this WarriorArchetype m) => new()
    {
        Id = m.Id,
        WarbandArchetypeId = m.WarbandArchetypeId,
        NameKey = m.NameKey ?? string.Empty,
        IsHero = m.IsHero,
        Cost = m.Cost,
        Source = m.Source,
        Publication = m.Publication,
        Grade = m.Grade,
        OfficialId = m.OfficialId,
        MaxCount = m.MaxCount,
        MinCount = m.MinCount,
        Movement = m.Movement,
        MovementOverride = m.MovementOverride,
        WeaponSkill = m.WeaponSkill,
        BallisticSkill = m.BallisticSkill,
        Strength = m.Strength,
        Toughness = m.Toughness,
        Wounds = m.Wounds,
        Initiative = m.Initiative,
        Attacks = m.Attacks,
        Leadership = m.Leadership,
        StartingExperience = m.StartingExperience,
        DescriptionKey = m.DescriptionKey,
        IsSpellcaster = m.IsSpellcaster,
        CanBuyMutations = m.CanBuyMutations,
        MustStartWithMutation = m.MustStartWithMutation,
        ImagePath = m.ImagePath,
        EquipmentListId = m.EquipmentListId,
        CanUseEquipment = m.CanUseEquipment,
        AllowedSkillCategories = m.AllowedSkillCategories.Count == 0 ? null : string.Join(',', m.AllowedSkillCategories),
        IsLargeCreature = m.IsLargeCreature,
        GainsExperience = m.GainsExperience,
        IsLeader = m.IsLeader,
        IsDesignatedSuccessor = m.IsDesignatedSuccessor,
        CanBeRehiredAfterDeath = m.CanBeRehiredAfterDeath,
        RacialProfileId = m.RacialProfileId,
        RaceId = m.RaceId
    };

    /// <summary>Seeds a newly recruited Warrior's copyable fields from its archetype (name, cost, stat line, starting XP).</summary>
    public static Warrior ToWarrior(this WarriorArchetype archetype, string name) => new()
    {
        WarriorArchetypeId = archetype.Id,
        Name = name,
        IsHero = archetype.IsHero,
        Cost = archetype.Cost,
        Experience = archetype.StartingExperience,
        Movement = archetype.Movement,
        MovementOverride = archetype.MovementOverride,
        WeaponSkill = archetype.WeaponSkill,
        BallisticSkill = archetype.BallisticSkill,
        Strength = archetype.Strength,
        Toughness = archetype.Toughness,
        Wounds = archetype.Wounds,
        Initiative = archetype.Initiative,
        Attacks = archetype.Attacks,
        Leadership = archetype.Leadership,
        // Snapshot for the "has this stat changed since recruitment" delta indicator (WarriorRow) - see
        // Warrior.StartingMovement's doc.
        StartingMovement = archetype.Movement,
        StartingWeaponSkill = archetype.WeaponSkill,
        StartingBallisticSkill = archetype.BallisticSkill,
        StartingStrength = archetype.Strength,
        StartingToughness = archetype.Toughness,
        StartingWounds = archetype.Wounds,
        StartingInitiative = archetype.Initiative,
        StartingAttacks = archetype.Attacks,
        StartingLeadership = archetype.Leadership,
        EquipmentListId = archetype.EquipmentListId,
        CanUseEquipment = archetype.CanUseEquipment,
        AllowedSkillCategories = new List<Models.Library.SkillCategory>(archetype.AllowedSkillCategories),
        IsLargeCreature = archetype.IsLargeCreature,
        GainsExperience = archetype.GainsExperience,
        IsLeader = archetype.IsLeader,
        // Snapshot at recruitment, same convention as the rest of the stat line above - editing the
        // RacialProfile catalog later doesn't retroactively change an already-recruited Warrior. Falls
        // back to 0/null (never blocks an Advance) if the archetype's RacialProfile wasn't resolved by
        // the caller (see LibraryService.GetWarriorArchetypesAsync) rather than throwing.
        // Null (pas 0) quand RacialProfile n'est pas résolu - voir CharacteristicMaxes/Warrior.
        // MaxWeaponSkill etc. : "aucun plafond connu", jamais "plafonné à 0".
        MaxMovement = archetype.RacialProfile?.MovementOverride is null ? archetype.RacialProfile?.Movement : null,
        MaxWeaponSkill = archetype.RacialProfile?.WeaponSkill,
        MaxBallisticSkill = archetype.RacialProfile?.BallisticSkill,
        MaxStrength = archetype.RacialProfile?.Strength,
        MaxToughness = archetype.RacialProfile?.Toughness,
        MaxWounds = archetype.RacialProfile?.Wounds,
        MaxInitiative = archetype.RacialProfile?.Initiative,
        MaxAttacks = archetype.RacialProfile?.Attacks,
        MaxLeadership = archetype.RacialProfile?.Leadership
    };

    /// <summary>Recruits a Hired Sword (see Models.Library.HiredSword) as a Warrior row - mirrors
    /// WarriorArchetype.ToWarrior above, but IsHero stays false (a Hired Sword is "written into the
    /// roster in a Henchman group slot", Henchman D6 Injury table + Henchman XP-milestone spacing) while
    /// HiredSwordId makes IsHiredSword true, which independently routes Advances to the Hero table
    /// instead (see Warrior.IsHiredSword's doc - the one place these two concerns need decoupling).
    /// CanUseEquipment false enforces "cannot buy extra weapons/equipment for them" - his fixed starting
    /// gear is inserted separately by the caller (WarbandService.RecruitHiredSwordAsync) via the normal
    /// AddWarriorEquipmentAsync. No RacialProfile concept exists for a HiredSword, so every Max* stays
    /// null - an accepted gap, a Hired Sword's Advances never hit a racial ceiling.</summary>
    public static Warrior ToWarrior(this HiredSword hiredSword, string name) => new()
    {
        HiredSwordId = hiredSword.Id,
        HiredSwordBaseRating = hiredSword.BaseRating,
        Name = name,
        IsHero = false,
        Cost = hiredSword.HireCost,
        Experience = 0,
        HeadCount = 1,
        Movement = hiredSword.Movement,
        WeaponSkill = hiredSword.WeaponSkill,
        BallisticSkill = hiredSword.BallisticSkill,
        Strength = hiredSword.Strength,
        Toughness = hiredSword.Toughness,
        Wounds = hiredSword.Wounds,
        Initiative = hiredSword.Initiative,
        Attacks = hiredSword.Attacks,
        Leadership = hiredSword.Leadership,
        StartingMovement = hiredSword.Movement,
        StartingWeaponSkill = hiredSword.WeaponSkill,
        StartingBallisticSkill = hiredSword.BallisticSkill,
        StartingStrength = hiredSword.Strength,
        StartingToughness = hiredSword.Toughness,
        StartingWounds = hiredSword.Wounds,
        StartingInitiative = hiredSword.Initiative,
        StartingAttacks = hiredSword.Attacks,
        StartingLeadership = hiredSword.Leadership,
        EquipmentListId = null,
        CanUseEquipment = false,
        AllowedSkillCategories = new List<Models.Library.SkillCategory>(hiredSword.AllowedSkillCategories),
        IsLargeCreature = false,
        GainsExperience = true,
        IsLeader = false
    };

    /// <summary>Recruits a Dramatis Persona (see Models.Library.DramatisPersona) as a Warrior row -
    /// UNLIKE ToWarrior(this HiredSword, ...) above, IsHero is TRUE here (corrected 2026-09-01 against
    /// the rulebook's own "Experience, Injuries and Equipment" section for special characters: "Special
    /// characters do not earn Experience points, although they suffer serious injuries, just like
    /// Heroes, if they are taken out of action" - the D66 Hero Serious Injury table, Captured/Sold to the
    /// Pits sub-flows etc. in WarriorOutcomeRow are ALL gated on the plain Warrior.IsHero flag, not a
    /// combined IsHero||IsHiredSword check like Advance-routing is - setting IsHero=true here gets that
    /// entire Hero-shaped post-battle flow for free, matching the rulebook, instead of rerouting ~15
    /// individual checks throughout that file to also recognize IsDramatisPersona). GainsExperience is
    /// FALSE (same rulebook line: "do not earn Experience points") - this alone already keeps them out of
    /// the Experience/Advance step entirely (see WarriorOutcomeRow.HasMilestone), so IsHero=true never
    /// reintroduces XP/Advances for them. Roster grouping still keeps them out of the Heroes block (see
    /// WarbandDetailViewModel.LoadAsync's Heroes filter, which excludes IsDramatisPersona explicitly) -
    /// IsHero here only drives END-OF-GAME mechanics, not which visual roster group they land in.
    /// CanUseEquipment false: "Only they may use this equipment; it can't be given to other warriors...
    /// you cannot buy extra weapons or equipment for a special character" (same rulebook section) - their
    /// fixed gear (DramatisPersona.StartingEquipmentIds) is inserted separately by the caller
    /// (WarbandService.RecruitDramatisPersonaAsync), same as HiredSword.</summary>
    public static Warrior ToWarrior(this DramatisPersona persona, string name) => new()
    {
        DramatisPersonaId = persona.Id,
        DramatisPersonaRatingBonus = persona.RatingBonus,
        Name = name,
        IsHero = true,
        Cost = persona.HireCost ?? 0,
        Experience = 0,
        HeadCount = 1,
        Movement = persona.Movement,
        WeaponSkill = persona.WeaponSkill,
        BallisticSkill = persona.BallisticSkill,
        Strength = persona.Strength,
        Toughness = persona.Toughness,
        Wounds = persona.Wounds,
        Initiative = persona.Initiative,
        Attacks = persona.Attacks,
        Leadership = persona.Leadership,
        StartingMovement = persona.Movement,
        StartingWeaponSkill = persona.WeaponSkill,
        StartingBallisticSkill = persona.BallisticSkill,
        StartingStrength = persona.Strength,
        StartingToughness = persona.Toughness,
        StartingWounds = persona.Wounds,
        StartingInitiative = persona.Initiative,
        StartingAttacks = persona.Attacks,
        StartingLeadership = persona.Leadership,
        EquipmentListId = null,
        CanUseEquipment = false,
        AllowedSkillCategories = new List<Models.Library.SkillCategory>(),
        IsLargeCreature = false,
        GainsExperience = false,
        IsLeader = false
    };

    /// <summary>Henchman-to-Hero promotion (Advance roll 10-12, see HenchmanAdvanceTable.IsPromotion) -
    /// clones the group's LIVE stats/XP onto a brand-new Warrior rather than reseeding from
    /// WarriorArchetype.ToWarrior(), since the rulebook requires the promoted model to keep every
    /// characteristic increase already earned by the group. WarriorArchetypeId stays pointed at the
    /// Henchman archetype (e.g. "Ghoul") - IsHero is already a mutable per-row copy field (see
    /// Models.Warrior), so flipping it true on this one new row is a legitimate, narrow exception to
    /// "IsHero mirrors archetype." AllowedSkillCategories is NOT copied from the Henchman archetype -
    /// the rulebook has the player pick two Hero skill tables available to the warband instead, left
    /// empty here for the caller to set explicitly. Existing carried equipment/skills/injuries stay
    /// with the source group's row (no join-table migration) - out of scope for this pass.</summary>
    public static Warrior CloneAsPromotedHero(this Warrior henchmanGroup, string name) => new()
    {
        WarbandId = henchmanGroup.WarbandId,
        WarriorArchetypeId = henchmanGroup.WarriorArchetypeId,
        Name = name,
        IsHero = true,
        Cost = henchmanGroup.Cost,
        Experience = henchmanGroup.Experience,
        HeadCount = 1,
        Movement = henchmanGroup.Movement,
        MovementOverride = henchmanGroup.MovementOverride,
        WeaponSkill = henchmanGroup.WeaponSkill,
        BallisticSkill = henchmanGroup.BallisticSkill,
        Strength = henchmanGroup.Strength,
        Toughness = henchmanGroup.Toughness,
        Wounds = henchmanGroup.Wounds,
        Initiative = henchmanGroup.Initiative,
        Attacks = henchmanGroup.Attacks,
        Leadership = henchmanGroup.Leadership,
        // Baseline resets to what the group had actually earned by the moment of promotion, not the
        // original Henchman archetype's template - this new Hero row's own "since recruitment" starts
        // now (see Warrior.StartingMovement's doc).
        StartingMovement = henchmanGroup.Movement,
        StartingWeaponSkill = henchmanGroup.WeaponSkill,
        StartingBallisticSkill = henchmanGroup.BallisticSkill,
        StartingStrength = henchmanGroup.Strength,
        StartingToughness = henchmanGroup.Toughness,
        StartingWounds = henchmanGroup.Wounds,
        StartingInitiative = henchmanGroup.Initiative,
        StartingAttacks = henchmanGroup.Attacks,
        StartingLeadership = henchmanGroup.Leadership,
        EquipmentListId = henchmanGroup.EquipmentListId,
        CanUseEquipment = henchmanGroup.CanUseEquipment,
        AllowedSkillCategories = new List<Models.Library.SkillCategory>(),
        IsLargeCreature = henchmanGroup.IsLargeCreature,
        GainsExperience = henchmanGroup.GainsExperience,
        IsLeader = false,
        MaxMovement = henchmanGroup.MaxMovement,
        MaxWeaponSkill = henchmanGroup.MaxWeaponSkill,
        MaxBallisticSkill = henchmanGroup.MaxBallisticSkill,
        MaxStrength = henchmanGroup.MaxStrength,
        MaxToughness = henchmanGroup.MaxToughness,
        MaxWounds = henchmanGroup.MaxWounds,
        MaxInitiative = henchmanGroup.MaxInitiative,
        MaxAttacks = henchmanGroup.MaxAttacks,
        MaxLeadership = henchmanGroup.MaxLeadership,
        IncreasedCharacteristics = new List<CharacteristicField>()
    };

    public static Campaign ToModel(this CampaignEntity e) => new()
    {
        Id = e.Id,
        Name = e.Name,
        Notes = e.Notes
    };

    public static CampaignEntity ToEntity(this Campaign m) => new()
    {
        Id = m.Id,
        Name = m.Name,
        Notes = m.Notes
    };

    public static Skill ToModel(this SkillEntity e, IReadOnlyDictionary<string, string> translations,
        IReadOnlyDictionary<int, List<int>>? restrictions = null,
        IReadOnlyDictionary<int, List<int>>? warriorRestrictions = null) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Category = e.Category,
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        Source = e.Source,
        Publication = e.Publication,
        Grade = e.Grade,
        OfficialId = e.OfficialId,
        ImagePath = e.ImagePath ?? string.Empty,
        RestrictedToWarbandArchetypeIds = restrictions?.GetValueOrDefault(e.Id) ?? new List<int>(),
        RestrictedToWarriorArchetypeIds = warriorRestrictions?.GetValueOrDefault(e.Id) ?? new List<int>(),
        HatredTargetWarbandArchetypeIds = string.IsNullOrEmpty(e.HatredTargetWarbandArchetypeIds)
            ? new List<int>()
            : e.HatredTargetWarbandArchetypeIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList(),
        Effects = SkillEffectJson.Deserialize(e.EffectsJson)
    };

    public static SkillEntity ToEntity(this Skill m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        Category = m.Category,
        DescriptionKey = m.DescriptionKey,
        Source = m.Source,
        Publication = m.Publication,
        Grade = m.Grade,
        OfficialId = m.OfficialId,
        ImagePath = m.ImagePath,
        HatredTargetWarbandArchetypeIds = m.HatredTargetWarbandArchetypeIds.Count == 0 ? null : string.Join(',', m.HatredTargetWarbandArchetypeIds),
        EffectsJson = SkillEffectJson.Serialize(m.Effects)
    };

    public static HiredSword ToModel(this HiredSwordEntity e, IReadOnlyDictionary<string, string> translations,
        IReadOnlyDictionary<int, List<int>>? restrictions = null,
        IReadOnlyDictionary<int, List<int>>? startingEquipmentByHiredSwordId = null,
        IReadOnlyDictionary<int, List<SpecialRule>>? specialRulesByHiredSwordId = null,
        IReadOnlyDictionary<int, MagicSchool>? magicSchoolsById = null,
        IReadOnlyDictionary<int, List<List<int>>>? startingEquipmentChoicesByHiredSwordId = null) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        HireCost = e.HireCost,
        Upkeep = e.Upkeep,
        BaseRating = e.BaseRating,
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        Source = e.Source,
        Publication = e.Publication,
        Grade = e.Grade,
        OfficialId = e.OfficialId,
        ImagePath = e.ImagePath ?? string.Empty,
        Movement = e.Movement,
        WeaponSkill = e.WeaponSkill,
        BallisticSkill = e.BallisticSkill,
        Strength = e.Strength,
        Toughness = e.Toughness,
        Wounds = e.Wounds,
        Initiative = e.Initiative,
        Attacks = e.Attacks,
        Leadership = e.Leadership,
        AllowedSkillCategories = ParseSkillCategories(e.AllowedSkillCategories),
        StartingEquipmentIds = startingEquipmentByHiredSwordId?.GetValueOrDefault(e.Id) ?? new List<int>(),
        StartingEquipmentChoices = startingEquipmentChoicesByHiredSwordId?.GetValueOrDefault(e.Id) ?? new List<List<int>>(),
        RestrictedToWarbandArchetypeIds = restrictions?.GetValueOrDefault(e.Id) ?? new List<int>(),
        SpecialRules = specialRulesByHiredSwordId?.GetValueOrDefault(e.Id) ?? new List<SpecialRule>(),
        MagicSchoolId = e.MagicSchoolId,
        RaceId = e.RaceId,
        MagicSchool = e.MagicSchoolId is { } magicSchoolId ? magicSchoolsById?.GetValueOrDefault(magicSchoolId) : null
    };

    public static HiredSwordEntity ToEntity(this HiredSword m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        HireCost = m.HireCost,
        Upkeep = m.Upkeep,
        BaseRating = m.BaseRating,
        DescriptionKey = m.DescriptionKey,
        Source = m.Source,
        Publication = m.Publication,
        Grade = m.Grade,
        OfficialId = m.OfficialId,
        ImagePath = m.ImagePath,
        Movement = m.Movement,
        WeaponSkill = m.WeaponSkill,
        BallisticSkill = m.BallisticSkill,
        Strength = m.Strength,
        Toughness = m.Toughness,
        Wounds = m.Wounds,
        Initiative = m.Initiative,
        Attacks = m.Attacks,
        Leadership = m.Leadership,
        MagicSchoolId = m.MagicSchoolId,
        RaceId = m.RaceId,
        AllowedSkillCategories = m.AllowedSkillCategories.Count == 0 ? null : string.Join(',', m.AllowedSkillCategories)
    };

    public static DramatisPersona ToModel(this DramatisPersonaEntity e, IReadOnlyDictionary<string, string> translations,
        IReadOnlyDictionary<int, List<int>>? restrictions = null,
        IReadOnlyDictionary<int, List<SpecialRule>>? specialRulesByDramatisPersonaId = null,
        IReadOnlyDictionary<int, List<int>>? startingEquipmentByDramatisPersonaId = null,
        IReadOnlyDictionary<int, List<Skill>>? skillsByDramatisPersonaId = null,
        IReadOnlyDictionary<int, MagicSchool>? magicSchoolsById = null,
        IReadOnlyDictionary<int, EquipmentItem>? equipmentById = null) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Description = ResolveDescription(e.DescriptionKey, translations),
        PairDescription = ResolveDescription(e.PairDescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        PairDescriptionKey = e.PairDescriptionKey,
        Source = e.Source,
        Publication = e.Publication,
        Grade = e.Grade,
        OfficialId = e.OfficialId,
        ImagePath = e.ImagePath ?? string.Empty,
        Movement = e.Movement,
        WeaponSkill = e.WeaponSkill,
        BallisticSkill = e.BallisticSkill,
        Strength = e.Strength,
        Toughness = e.Toughness,
        Wounds = e.Wounds,
        Initiative = e.Initiative,
        Attacks = e.Attacks,
        Leadership = e.Leadership,
        FeeKind = e.FeeKind,
        HireCost = e.HireCost,
        Upkeep = e.Upkeep,
        RatingBonus = e.RatingBonus,
        IsWanderer = e.IsWanderer,
        RequiresRatingDisadvantage = e.RequiresRatingDisadvantage,
        RequiresCooldownBeforeResearch = e.RequiresCooldownBeforeResearch,
        PairedWithDramatisPersonaId = e.PairedWithDramatisPersonaId,
        IsHiddenFromSearchPicker = e.IsHiddenFromSearchPicker,
        RestrictedToWarbandArchetypeIds = restrictions?.GetValueOrDefault(e.Id) ?? new List<int>(),
        SpecialRules = specialRulesByDramatisPersonaId?.GetValueOrDefault(e.Id) ?? new List<SpecialRule>(),
        StartingEquipmentIds = startingEquipmentByDramatisPersonaId?.GetValueOrDefault(e.Id) ?? new List<int>(),
        Skills = skillsByDramatisPersonaId?.GetValueOrDefault(e.Id) ?? new List<Skill>(),
        MagicSchoolId = e.MagicSchoolId,
        RaceId = e.RaceId,
        MagicSchool = e.MagicSchoolId is { } magicSchoolId ? magicSchoolsById?.GetValueOrDefault(magicSchoolId) : null,
        AlternativePaymentItemId = e.AlternativePaymentItemId,
        AlternativePaymentItem = e.AlternativePaymentItemId is { } altItemId ? equipmentById?.GetValueOrDefault(altItemId) : null
    };

    public static DramatisPersonaEntity ToEntity(this DramatisPersona m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        DescriptionKey = m.DescriptionKey,
        PairDescriptionKey = m.PairDescriptionKey,
        Source = m.Source,
        Publication = m.Publication,
        Grade = m.Grade,
        OfficialId = m.OfficialId,
        ImagePath = m.ImagePath,
        Movement = m.Movement,
        WeaponSkill = m.WeaponSkill,
        BallisticSkill = m.BallisticSkill,
        Strength = m.Strength,
        Toughness = m.Toughness,
        Wounds = m.Wounds,
        Initiative = m.Initiative,
        Attacks = m.Attacks,
        Leadership = m.Leadership,
        FeeKind = m.FeeKind,
        HireCost = m.HireCost,
        Upkeep = m.Upkeep,
        RatingBonus = m.RatingBonus,
        IsWanderer = m.IsWanderer,
        RequiresRatingDisadvantage = m.RequiresRatingDisadvantage,
        RequiresCooldownBeforeResearch = m.RequiresCooldownBeforeResearch,
        PairedWithDramatisPersonaId = m.PairedWithDramatisPersonaId,
        IsHiddenFromSearchPicker = m.IsHiddenFromSearchPicker,
        MagicSchoolId = m.MagicSchoolId,
        RaceId = m.RaceId,
        AlternativePaymentItemId = m.AlternativePaymentItemId
    };

    public static Injury ToModel(this InjuryEntity e, IReadOnlyDictionary<string, string> translations,
        IReadOnlyDictionary<int, List<SpecialRule>>? specialRulesByInjuryId = null) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        Source = e.Source,
        Publication = e.Publication,
        Grade = e.Grade,
        OfficialId = e.OfficialId,
        ImagePath = e.ImagePath ?? string.Empty,
        Category = e.Category,
        RollRange = e.RollRange,
        BranchRange = e.BranchRange,
        SpecialRules = specialRulesByInjuryId?.GetValueOrDefault(e.Id) ?? new List<SpecialRule>()
    };

    public static InjuryEntity ToEntity(this Injury m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        DescriptionKey = m.DescriptionKey,
        Source = m.Source,
        Publication = m.Publication,
        Grade = m.Grade,
        OfficialId = m.OfficialId,
        ImagePath = m.ImagePath,
        Category = m.Category,
        RollRange = m.RollRange,
        BranchRange = m.BranchRange
    };

    public static ExplorationResult ToModel(this ExplorationResultEntity e, IReadOnlyDictionary<string, string> translations,
        IEnumerable<ExplorationOutcome>? outcomes = null) => new()
    {
        Id = e.Id,
        DiceCount = e.DiceCount,
        Value = e.Value,
        Name = ResolveName(e.NameKey, translations),
        Description = ResolveDescription(e.DescriptionKey, translations) ?? string.Empty,
        ShortDescription = ResolveDescription(e.ShortDescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        ShortDescriptionKey = e.ShortDescriptionKey,
        Source = e.Source,
        OfficialId = e.OfficialId,
        RollsIndependently = e.RollsIndependently,
        StatTestField = e.StatTestField,
        StatTestTargetsLeader = e.StatTestTargetsLeader,
        AutoPassStatTestWarbandArchetypeOfficialIds = string.IsNullOrEmpty(e.AutoPassStatTestWarbandArchetypeOfficialIdsCsv)
            ? new() : e.AutoPassStatTestWarbandArchetypeOfficialIdsCsv.Split(',').ToList(),
        RequiresDoubleRoll = e.RequiresDoubleRoll,
        BonusStatTestField = e.BonusStatTestField,
        RequiresSentHero = e.RequiresSentHero,
        Outcomes = outcomes?.ToList() ?? new List<ExplorationOutcome>()
    };

    public static ExplorationResultEntity ToEntity(this ExplorationResult m) => new()
    {
        Id = m.Id,
        DiceCount = m.DiceCount,
        Value = m.Value,
        NameKey = m.NameKey ?? string.Empty,
        DescriptionKey = m.DescriptionKey ?? string.Empty,
        ShortDescriptionKey = m.ShortDescriptionKey,
        Source = m.Source,
        OfficialId = m.OfficialId,
        RollsIndependently = m.RollsIndependently,
        StatTestField = m.StatTestField,
        StatTestTargetsLeader = m.StatTestTargetsLeader,
        AutoPassStatTestWarbandArchetypeOfficialIdsCsv = m.AutoPassStatTestWarbandArchetypeOfficialIds.Count > 0
            ? string.Join(",", m.AutoPassStatTestWarbandArchetypeOfficialIds) : null,
        RequiresDoubleRoll = m.RequiresDoubleRoll,
        BonusStatTestField = m.BonusStatTestField,
        RequiresSentHero = m.RequiresSentHero
    };

    public static ExplorationOutcome ToModel(this ExplorationOutcomeEntity e, IReadOnlyDictionary<string, string> translations) => new()
    {
        Id = e.Id,
        ExplorationResultId = e.ExplorationResultId,
        SubRollMin = e.SubRollMin,
        SubRollMax = e.SubRollMax,
        Kind = e.Kind,
        GoldFormula = e.GoldFormula,
        EquipmentItemOfficialId = e.EquipmentItemOfficialId,
        ItemQuantityFormula = e.ItemQuantityFormula,
        FoundValueFormula = e.FoundValueFormula,
        MaterialRuleOfficialId = e.MaterialRuleOfficialId,
        SecondaryEquipmentItemOfficialId = e.SecondaryEquipmentItemOfficialId,
        AlternativeEquipmentItemOfficialId = e.AlternativeEquipmentItemOfficialId,
        Note = e.Note,
        BranchText = ResolveDescription(e.BranchTextKey, translations),
        BranchTextKey = e.BranchTextKey,
        StatTestPass = e.StatTestPass,
        CausesSickness = e.CausesSickness,
        RequiresDoubleRoll = e.RequiresDoubleRoll,
        CausesDeath = e.CausesDeath,
        TriggersArtefactRoll = e.TriggersArtefactRoll,
        RestrictedToWarbandArchetypeOfficialIds = string.IsNullOrEmpty(e.RestrictedToWarbandArchetypeOfficialIdsCsv)
            ? new() : e.RestrictedToWarbandArchetypeOfficialIdsCsv.Split(',').ToList(),
        GrantsNextExplorationBonusDie = e.GrantsNextExplorationBonusDie,
        GrantsLeaderExperience = e.GrantsLeaderExperience,
        GrantsDistributedHeroExperienceFormula = e.GrantsDistributedHeroExperienceFormula,
        GrantsFreeHenchmanArchetypeOfficialId = e.GrantsFreeHenchmanArchetypeOfficialId,
        GrantsOptionalEquippedHenchman = e.GrantsOptionalEquippedHenchman,
        NextGameNoteText = ResolveDescription(e.NextGameNoteTextKey, translations),
        NextGameNoteTextKey = e.NextGameNoteTextKey,
        GrantsWeaponBlessing = e.GrantsWeaponBlessing,
        GrantsCatacombReroll = e.GrantsCatacombReroll,
        GrantsFreeHiredSword = e.GrantsFreeHiredSword
    };

    public static ExplorationOutcomeEntity ToEntity(this ExplorationOutcome m) => new()
    {
        Id = m.Id,
        ExplorationResultId = m.ExplorationResultId,
        SubRollMin = m.SubRollMin,
        SubRollMax = m.SubRollMax,
        Kind = m.Kind,
        GoldFormula = m.GoldFormula,
        EquipmentItemOfficialId = m.EquipmentItemOfficialId,
        ItemQuantityFormula = m.ItemQuantityFormula,
        FoundValueFormula = m.FoundValueFormula,
        MaterialRuleOfficialId = m.MaterialRuleOfficialId,
        SecondaryEquipmentItemOfficialId = m.SecondaryEquipmentItemOfficialId,
        AlternativeEquipmentItemOfficialId = m.AlternativeEquipmentItemOfficialId,
        Note = m.Note,
        BranchTextKey = m.BranchTextKey,
        StatTestPass = m.StatTestPass,
        CausesSickness = m.CausesSickness,
        RequiresDoubleRoll = m.RequiresDoubleRoll,
        CausesDeath = m.CausesDeath,
        TriggersArtefactRoll = m.TriggersArtefactRoll,
        RestrictedToWarbandArchetypeOfficialIdsCsv = m.RestrictedToWarbandArchetypeOfficialIds.Count > 0
            ? string.Join(",", m.RestrictedToWarbandArchetypeOfficialIds) : null,
        GrantsNextExplorationBonusDie = m.GrantsNextExplorationBonusDie,
        GrantsLeaderExperience = m.GrantsLeaderExperience,
        GrantsDistributedHeroExperienceFormula = m.GrantsDistributedHeroExperienceFormula,
        GrantsFreeHenchmanArchetypeOfficialId = m.GrantsFreeHenchmanArchetypeOfficialId,
        GrantsOptionalEquippedHenchman = m.GrantsOptionalEquippedHenchman,
        NextGameNoteTextKey = m.NextGameNoteTextKey,
        GrantsWeaponBlessing = m.GrantsWeaponBlessing,
        GrantsCatacombReroll = m.GrantsCatacombReroll,
        GrantsFreeHiredSword = m.GrantsFreeHiredSword
    };

    public static SpecialRule ToModel(this SpecialRuleEntity e, IReadOnlyDictionary<string, string> translations) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        Source = e.Source,
        Publication = e.Publication,
        Grade = e.Grade,
        OfficialId = e.OfficialId,
        ImagePath = e.ImagePath ?? string.Empty,
        CostMultiplier = e.CostMultiplier,
        Abbreviation = e.Abbreviation,
        Rarity = e.Rarity,
        IsResaleUpgrade = e.IsResaleUpgrade,
        HatredTargetWarbandArchetypeIds = string.IsNullOrEmpty(e.HatredTargetWarbandArchetypeIds)
            ? new List<int>()
            : e.HatredTargetWarbandArchetypeIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList(),
        HatredTargetsSpellcasters = e.HatredTargetsSpellcasters
    };

    public static SpecialRuleEntity ToEntity(this SpecialRule m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        DescriptionKey = m.DescriptionKey,
        Source = m.Source,
        Publication = m.Publication,
        Grade = m.Grade,
        OfficialId = m.OfficialId,
        ImagePath = m.ImagePath,
        CostMultiplier = m.CostMultiplier,
        Abbreviation = m.Abbreviation,
        Rarity = m.Rarity,
        IsResaleUpgrade = m.IsResaleUpgrade,
        HatredTargetWarbandArchetypeIds = m.HatredTargetWarbandArchetypeIds.Count == 0 ? null : string.Join(',', m.HatredTargetWarbandArchetypeIds),
        HatredTargetsSpellcasters = m.HatredTargetsSpellcasters
    };

    public static EquipmentItem ToModel(this EquipmentItemEntity e, IReadOnlyDictionary<string, string> translations,
        IReadOnlyDictionary<int, List<int>>? restrictions = null,
        IReadOnlyDictionary<int, List<int>>? warriorRestrictions = null,
        IReadOnlyDictionary<int, List<SpecialRule>>? specialRulesByItemId = null) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Category = e.Category,
        Cost = e.Cost,
        Rarity = e.Rarity,
        CostRandomMax = e.CostRandomMax,
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        Source = e.Source,
        Publication = e.Publication,
        Grade = e.Grade,
        OfficialId = e.OfficialId,
        ImagePath = e.ImagePath ?? string.Empty,
        RestrictedToWarbandArchetypeIds = restrictions?.GetValueOrDefault(e.Id) ?? new List<int>(),
        RestrictedToWarriorArchetypeIds = warriorRestrictions?.GetValueOrDefault(e.Id) ?? new List<int>(),
        SpecialRules = specialRulesByItemId?.GetValueOrDefault(e.Id) ?? new List<SpecialRule>(),
        IsFreeDagger = e.IsFreeDagger,
        Movement = e.Movement,
        WeaponSkill = e.WeaponSkill,
        BallisticSkill = e.BallisticSkill,
        Strength = e.Strength,
        Toughness = e.Toughness,
        Wounds = e.Wounds,
        Initiative = e.Initiative,
        Attacks = e.Attacks,
        Leadership = e.Leadership,
        GrantsSkillCategory = e.GrantsSkillCategory,
        GrantsSpecificSkillOfficialId = e.GrantsSpecificSkillOfficialId,
        GrantsRareItemSearchBonus = e.GrantsRareItemSearchBonus,
        IsSellable = e.IsSellable,
        GrantsBonusExplorationDice = e.GrantsBonusExplorationDice,
        RaisesCharacteristicMax = e.RaisesCharacteristicMax,
        SingleUse = SingleUseJson.Deserialize(e.SingleUseJson),
        LostAfterOutOfActionOn = e.LostAfterOutOfActionOn,
        LostAfterOutOfActionLeaderOnly = e.LostAfterOutOfActionLeaderOnly,
        NoEffectOnRaceIds = string.IsNullOrEmpty(e.NoEffectOnRaceIds)
            ? new List<int>()
            : e.NoEffectOnRaceIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList(),
        IsUniqueArtefact = e.IsUniqueArtefact,
        IsExplorationOnly = e.IsExplorationOnly
    };

    public static EquipmentList ToModel(this EquipmentListEntity e, IReadOnlyDictionary<string, string> translations,
        IReadOnlyDictionary<int, List<int>>? itemsByListId = null) => new()
    {
        Id = e.Id,
        WarbandArchetypeId = e.WarbandArchetypeId,
        Name = ResolveName(e.NameKey, translations),
        NameKey = e.NameKey,
        Source = e.Source,
        OfficialId = e.OfficialId,
        ItemIds = itemsByListId?.GetValueOrDefault(e.Id) ?? new List<int>()
    };

    public static EquipmentListEntity ToEntity(this EquipmentList m) => new()
    {
        Id = m.Id,
        WarbandArchetypeId = m.WarbandArchetypeId,
        NameKey = m.NameKey ?? string.Empty,
        Source = m.Source,
        OfficialId = m.OfficialId
    };

    public static Spell ToModel(this SpellEntity e, IReadOnlyDictionary<string, string> translations,
        IReadOnlyDictionary<int, MagicSchool>? magicSchoolsById = null) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        MagicSchoolId = e.MagicSchoolId,
        MagicSchool = magicSchoolsById?.GetValueOrDefault(e.MagicSchoolId),
        RollValue = e.RollValue,
        Difficulty = e.Difficulty,
        Source = e.Source,
        Publication = e.Publication,
        Grade = e.Grade,
        OfficialId = e.OfficialId,
        ImagePath = e.ImagePath ?? string.Empty
    };

    public static SpellEntity ToEntity(this Spell m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        DescriptionKey = m.DescriptionKey,
        MagicSchoolId = m.MagicSchoolId,
        RollValue = m.RollValue,
        Difficulty = m.Difficulty,
        Source = m.Source,
        Publication = m.Publication,
        Grade = m.Grade,
        OfficialId = m.OfficialId,
        ImagePath = m.ImagePath
    };

    public static MagicSchool ToModel(this MagicSchoolEntity e, IReadOnlyDictionary<string, string> translations) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        Source = e.Source,
        Publication = e.Publication,
        Grade = e.Grade,
        OfficialId = e.OfficialId,
        ImagePath = e.ImagePath ?? string.Empty
    };

    public static MagicSchoolEntity ToEntity(this MagicSchool m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        DescriptionKey = m.DescriptionKey,
        Source = m.Source,
        Publication = m.Publication,
        Grade = m.Grade,
        OfficialId = m.OfficialId,
        ImagePath = m.ImagePath
    };

    public static Race ToModel(this RaceEntity e, IReadOnlyDictionary<string, string> translations) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        Source = e.Source,
        OfficialId = e.OfficialId
    };

    public static RaceEntity ToEntity(this Race m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        DescriptionKey = m.DescriptionKey,
        Source = m.Source,
        OfficialId = m.OfficialId
    };

    public static RacialProfile ToModel(this RacialProfileEntity e, IReadOnlyDictionary<string, string> translations) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        Source = e.Source,
        OfficialId = e.OfficialId,
        Movement = e.Movement,
        MovementOverride = e.MovementOverride,
        WeaponSkill = e.WeaponSkill,
        BallisticSkill = e.BallisticSkill,
        Strength = e.Strength,
        Toughness = e.Toughness,
        Wounds = e.Wounds,
        Initiative = e.Initiative,
        Attacks = e.Attacks,
        Leadership = e.Leadership
    };

    public static RacialProfileEntity ToEntity(this RacialProfile m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        DescriptionKey = m.DescriptionKey,
        Source = m.Source,
        OfficialId = m.OfficialId,
        Movement = m.Movement,
        MovementOverride = m.MovementOverride,
        WeaponSkill = m.WeaponSkill,
        BallisticSkill = m.BallisticSkill,
        Strength = m.Strength,
        Toughness = m.Toughness,
        Wounds = m.Wounds,
        Initiative = m.Initiative,
        Attacks = m.Attacks,
        Leadership = m.Leadership
    };

    public static EquipmentItemEntity ToEntity(this EquipmentItem m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        Category = m.Category,
        Cost = m.Cost,
        Rarity = m.Rarity,
        CostRandomMax = m.CostRandomMax,
        DescriptionKey = m.DescriptionKey,
        Source = m.Source,
        Publication = m.Publication,
        Grade = m.Grade,
        OfficialId = m.OfficialId,
        ImagePath = m.ImagePath,
        IsFreeDagger = m.IsFreeDagger,
        Movement = m.Movement,
        WeaponSkill = m.WeaponSkill,
        BallisticSkill = m.BallisticSkill,
        Strength = m.Strength,
        Toughness = m.Toughness,
        Wounds = m.Wounds,
        Initiative = m.Initiative,
        Attacks = m.Attacks,
        Leadership = m.Leadership,
        GrantsSkillCategory = m.GrantsSkillCategory,
        GrantsSpecificSkillOfficialId = m.GrantsSpecificSkillOfficialId,
        GrantsRareItemSearchBonus = m.GrantsRareItemSearchBonus,
        IsSellable = m.IsSellable,
        GrantsBonusExplorationDice = m.GrantsBonusExplorationDice,
        RaisesCharacteristicMax = m.RaisesCharacteristicMax,
        SingleUseJson = SingleUseJson.Serialize(m.SingleUse),
        LostAfterOutOfActionOn = m.LostAfterOutOfActionOn,
        LostAfterOutOfActionLeaderOnly = m.LostAfterOutOfActionLeaderOnly,
        NoEffectOnRaceIds = m.NoEffectOnRaceIds.Count == 0 ? null : string.Join(',', m.NoEffectOnRaceIds),
        IsUniqueArtefact = m.IsUniqueArtefact,
        IsExplorationOnly = m.IsExplorationOnly
    };

    /// <param name="equipment">Carried items, loaded separately via the join table (sqlite-net does no joins).</param>
    /// <param name="skills">Learned skills, loaded separately via the join table.</param>
    /// <param name="injuries">Tracked injuries, loaded separately via the join table.</param>
    /// <param name="spells">Learned spells, loaded separately via the join table.</param>
    /// <param name="mutations">Bought mutations, loaded separately via the join table.</param>
    /// <param name="animal">Ridden mount (an EquipmentItem, Category == Animal), resolved separately -
    /// not a join, see WarriorEntity.AnimalId.</param>
    public static Warrior ToModel(this WarriorEntity e, IEnumerable<WarriorEquipment>? equipment = null, IEnumerable<WarriorSkill>? skills = null,
        IEnumerable<WarriorInjury>? injuries = null, IEnumerable<WarriorSpell>? spells = null, IEnumerable<WarriorMutation>? mutations = null,
        EquipmentItem? animal = null, IEnumerable<WarriorHatred>? hatreds = null) => new()
    {
        Id = e.Id,
        WarbandId = e.WarbandId,
        WarriorArchetypeId = e.WarriorArchetypeId,
        HiredSwordId = e.HiredSwordId,
        HiredSwordBaseRating = e.HiredSwordBaseRating,
        HiredSwordUpkeepPrepaid = e.HiredSwordUpkeepPrepaid,
        DramatisPersonaId = e.DramatisPersonaId,
        DramatisPersonaRatingBonus = e.DramatisPersonaRatingBonus,
        IsHostileThisBattle = e.IsHostileThisBattle,
        EnemiesOutOfAction = e.EnemiesOutOfAction,
        Name = e.Name,
        PhotoPath = e.PhotoPath,
        IsHero = e.IsHero,
        Cost = e.Cost,
        Experience = e.Experience,
        Status = e.Status,
        SickGamesRemaining = e.SickGamesRemaining,
        HeadCount = e.HeadCount,
        Movement = e.Movement,
        MovementOverride = e.MovementOverride,
        WeaponSkill = e.WeaponSkill,
        BallisticSkill = e.BallisticSkill,
        Strength = e.Strength,
        Toughness = e.Toughness,
        Wounds = e.Wounds,
        Initiative = e.Initiative,
        Attacks = e.Attacks,
        Leadership = e.Leadership,
        StartingMovement = e.StartingMovement,
        StartingWeaponSkill = e.StartingWeaponSkill,
        StartingBallisticSkill = e.StartingBallisticSkill,
        StartingStrength = e.StartingStrength,
        StartingToughness = e.StartingToughness,
        StartingWounds = e.StartingWounds,
        StartingInitiative = e.StartingInitiative,
        StartingAttacks = e.StartingAttacks,
        StartingLeadership = e.StartingLeadership,
        EquipmentListId = e.EquipmentListId,
        CanUseEquipment = e.CanUseEquipment,
        AllowedSkillCategories = ParseSkillCategories(e.AllowedSkillCategories),
        Equipment = equipment?.ToList() ?? new List<WarriorEquipment>(),
        Skills = skills?.ToList() ?? new List<WarriorSkill>(),
        Injuries = injuries?.ToList() ?? new List<WarriorInjury>(),
        Spells = spells?.ToList() ?? new List<WarriorSpell>(),
        Mutations = mutations?.ToList() ?? new List<WarriorMutation>(),
        Hatreds = hatreds?.ToList() ?? new List<WarriorHatred>(),
        Animal = animal,
        IsLargeCreature = e.IsLargeCreature,
        GainsExperience = e.GainsExperience,
        IsLeader = e.IsLeader,
        CastsAsSuccessor = e.CastsAsSuccessor,
        HasPendingSuccessorSpell = e.HasPendingSuccessorSpell,
        AddictedToEquipmentItemId = e.AddictedToEquipmentItemId,
        GainedSpecialRuleIds = Rules.RaceRules.ParseIds(e.GainedSpecialRuleIds),
        OutReason = e.OutReason,
        EquipmentAtDeparture = e.EquipmentAtDeparture,
        ExtraMagicSchoolId = e.ExtraMagicSchoolId,
        MaxMovement = e.MaxMovement,
        MaxWeaponSkill = e.MaxWeaponSkill,
        MaxBallisticSkill = e.MaxBallisticSkill,
        MaxStrength = e.MaxStrength,
        MaxToughness = e.MaxToughness,
        MaxWounds = e.MaxWounds,
        MaxInitiative = e.MaxInitiative,
        MaxAttacks = e.MaxAttacks,
        MaxLeadership = e.MaxLeadership,
        IncreasedCharacteristics = string.IsNullOrEmpty(e.IncreasedCharacteristics)
            ? new List<CharacteristicField>()
            : e.IncreasedCharacteristics.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<CharacteristicField>).ToList()
    };

    public static WarriorEntity ToEntity(this Warrior m) => new()
    {
        Id = m.Id,
        WarbandId = m.WarbandId,
        WarriorArchetypeId = m.WarriorArchetypeId,
        HiredSwordId = m.HiredSwordId,
        HiredSwordBaseRating = m.HiredSwordBaseRating,
        HiredSwordUpkeepPrepaid = m.HiredSwordUpkeepPrepaid,
        DramatisPersonaId = m.DramatisPersonaId,
        DramatisPersonaRatingBonus = m.DramatisPersonaRatingBonus,
        IsHostileThisBattle = m.IsHostileThisBattle,
        EnemiesOutOfAction = m.EnemiesOutOfAction,
        Name = m.Name,
        PhotoPath = m.PhotoPath,
        IsHero = m.IsHero,
        Cost = m.Cost,
        Experience = m.Experience,
        Status = m.Status,
        SickGamesRemaining = m.SickGamesRemaining,
        HeadCount = m.HeadCount,
        Movement = m.Movement,
        MovementOverride = m.MovementOverride,
        WeaponSkill = m.WeaponSkill,
        BallisticSkill = m.BallisticSkill,
        Strength = m.Strength,
        Toughness = m.Toughness,
        Wounds = m.Wounds,
        Initiative = m.Initiative,
        Attacks = m.Attacks,
        Leadership = m.Leadership,
        StartingMovement = m.StartingMovement,
        StartingWeaponSkill = m.StartingWeaponSkill,
        StartingBallisticSkill = m.StartingBallisticSkill,
        StartingStrength = m.StartingStrength,
        StartingToughness = m.StartingToughness,
        StartingWounds = m.StartingWounds,
        StartingInitiative = m.StartingInitiative,
        StartingAttacks = m.StartingAttacks,
        StartingLeadership = m.StartingLeadership,
        AnimalId = m.Animal?.Id,
        EquipmentListId = m.EquipmentListId,
        CanUseEquipment = m.CanUseEquipment,
        AllowedSkillCategories = m.AllowedSkillCategories.Count == 0 ? null : string.Join(',', m.AllowedSkillCategories),
        IsLargeCreature = m.IsLargeCreature,
        GainsExperience = m.GainsExperience,
        IsLeader = m.IsLeader,
        CastsAsSuccessor = m.CastsAsSuccessor,
        HasPendingSuccessorSpell = m.HasPendingSuccessorSpell,
        AddictedToEquipmentItemId = m.AddictedToEquipmentItemId,
        GainedSpecialRuleIds = m.GainedSpecialRuleIds.Count == 0 ? null : string.Join(',', m.GainedSpecialRuleIds),
        OutReason = m.OutReason,
        EquipmentAtDeparture = m.EquipmentAtDeparture,
        ExtraMagicSchoolId = m.ExtraMagicSchoolId,
        MaxMovement = m.MaxMovement,
        MaxWeaponSkill = m.MaxWeaponSkill,
        MaxBallisticSkill = m.MaxBallisticSkill,
        MaxStrength = m.MaxStrength,
        MaxToughness = m.MaxToughness,
        MaxWounds = m.MaxWounds,
        MaxInitiative = m.MaxInitiative,
        MaxAttacks = m.MaxAttacks,
        MaxLeadership = m.MaxLeadership,
        IncreasedCharacteristics = m.IncreasedCharacteristics.Count == 0 ? null : string.Join(',', m.IncreasedCharacteristics)
    };

    /// <param name="item">The catalog item this row references, loaded separately.</param>
    /// <param name="materialRule">The chosen material rule, loaded separately - see
    /// WarriorEquipment.MaterialRule.</param>
    /// <param name="blessingRule">The attached blessing rule, loaded separately - see
    /// WarriorEquipment.BlessingRule. Independent of materialRule - both can be set at once.</param>
    public static WarriorEquipment ToModel(this WarriorEquipmentEntity e, EquipmentItem item, SpecialRule? materialRule = null, SpecialRule? blessingRule = null) => new()
    {
        Id = e.Id,
        WarriorId = e.WarriorId,
        Item = item,
        Quantity = e.Quantity,
        MaterialRule = materialRule,
        BlessingRule = blessingRule,
        FoundValueOverride = e.FoundValueOverride
    };

    public static WarbandEquipmentEntity ToEntity(this WarbandEquipment m) => new()
    {
        Id = m.Id,
        WarbandId = m.WarbandId,
        EquipmentItemId = m.Item.Id,
        Quantity = m.Quantity,
        MaterialSpecialRuleId = m.MaterialRule?.Id,
        FoundValueOverride = m.FoundValueOverride
    };

    public static WarbandEquipment ToModel(this WarbandEquipmentEntity e, EquipmentItem item, SpecialRule? materialRule = null) => new()
    {
        Id = e.Id,
        WarbandId = e.WarbandId,
        Item = item,
        Quantity = e.Quantity,
        MaterialRule = materialRule,
        FoundValueOverride = e.FoundValueOverride
    };

    public static WarriorEquipmentEntity ToEntity(this WarriorEquipment m) => new()
    {
        Id = m.Id,
        WarriorId = m.WarriorId,
        EquipmentItemId = m.Item.Id,
        Quantity = m.Quantity,
        MaterialSpecialRuleId = m.MaterialRule?.Id,
        BlessingSpecialRuleId = m.BlessingRule?.Id,
        FoundValueOverride = m.FoundValueOverride
    };

    /// <param name="item">The catalog skill this row references, loaded separately.</param>
    public static WarriorSkill ToModel(this WarriorSkillEntity e, Skill item) => new()
    {
        Id = e.Id,
        WarriorId = e.WarriorId,
        Item = item
    };

    public static WarriorSkillEntity ToEntity(this WarriorSkill m) => new()
    {
        Id = m.Id,
        WarriorId = m.WarriorId,
        SkillId = m.Item.Id
    };

    /// <param name="item">The catalog injury this row references, loaded separately.</param>
    public static WarriorInjury ToModel(this WarriorInjuryEntity e, Injury item) => new()
    {
        Id = e.Id,
        WarriorId = e.WarriorId,
        Item = item,
        IsTemporary = e.IsTemporary
    };

    public static WarriorInjuryEntity ToEntity(this WarriorInjury m) => new()
    {
        Id = m.Id,
        WarriorId = m.WarriorId,
        InjuryId = m.Item.Id,
        IsTemporary = m.IsTemporary
    };

    /// <param name="resolvedName">The display name of whichever Target* is set, resolved by the caller
    /// (WarbandService.GetWarriorsAsync) - see WarriorHatred.Name.</param>
    public static WarriorHatred ToModel(this WarriorHatredEntity e, string resolvedName) => new()
    {
        Id = e.Id,
        WarriorId = e.WarriorId,
        TargetWarbandArchetypeId = e.TargetWarbandArchetypeId,
        TargetFreeText = e.TargetFreeText,
        Name = resolvedName
    };

    public static WarriorHatredEntity ToEntity(this WarriorHatred m) => new()
    {
        Id = m.Id,
        WarriorId = m.WarriorId,
        TargetWarbandArchetypeId = m.TargetWarbandArchetypeId,
        TargetFreeText = m.TargetFreeText
    };

    /// <param name="item">The catalog spell this row references, loaded separately.</param>
    public static WarriorSpell ToModel(this WarriorSpellEntity e, Spell item) => new()
    {
        Id = e.Id,
        WarriorId = e.WarriorId,
        Item = item,
        DifficultyReduction = e.DifficultyReduction
    };

    public static WarriorSpellEntity ToEntity(this WarriorSpell m) => new()
    {
        Id = m.Id,
        WarriorId = m.WarriorId,
        SpellId = m.Item.Id,
        DifficultyReduction = m.DifficultyReduction
    };

    public static Mutation ToModel(this MutationEntity e, IReadOnlyDictionary<string, string> translations,
        IReadOnlyDictionary<int, List<int>>? restrictions = null) => new()
    {
        Id = e.Id,
        Name = ResolveName(e.NameKey, translations),
        Cost = e.Cost,
        Description = ResolveDescription(e.DescriptionKey, translations),
        NameKey = e.NameKey,
        DescriptionKey = e.DescriptionKey,
        Source = e.Source,
        Publication = e.Publication,
        Grade = e.Grade,
        OfficialId = e.OfficialId,
        ImagePath = e.ImagePath ?? string.Empty,
        RestrictedToWarbandArchetypeIds = restrictions?.GetValueOrDefault(e.Id) ?? new List<int>()
    };

    public static MutationEntity ToEntity(this Mutation m) => new()
    {
        Id = m.Id,
        NameKey = m.NameKey ?? string.Empty,
        Cost = m.Cost,
        DescriptionKey = m.DescriptionKey,
        Source = m.Source,
        Publication = m.Publication,
        Grade = m.Grade,
        OfficialId = m.OfficialId,
        ImagePath = m.ImagePath
    };

    /// <param name="item">The catalog mutation this row references, loaded separately.</param>
    public static WarriorMutation ToModel(this WarriorMutationEntity e, Mutation item) => new()
    {
        Id = e.Id,
        WarriorId = e.WarriorId,
        Item = item
    };

    public static WarriorMutationEntity ToEntity(this WarriorMutation m) => new()
    {
        Id = m.Id,
        WarriorId = m.WarriorId,
        MutationId = m.Item.Id
    };

    public static HistoryEntry ToModel(this HistoryEntryEntity e) => new()
    {
        Id = e.Id,
        WarbandId = e.WarbandId,
        Date = e.Date,
        Text = e.Text
    };

    public static HistoryEntryEntity ToEntity(this HistoryEntry m) => new()
    {
        Id = m.Id,
        WarbandId = m.WarbandId,
        Date = m.Date,
        Text = m.Text
    };

    public static GameItemUse ToModel(this GameItemUseEntity e) => new()
    {
        Id = e.Id,
        WarbandId = e.WarbandId,
        WarriorId = e.WarriorId,
        EquipmentItemId = e.EquipmentItemId,
        WarriorEquipmentId = e.WarriorEquipmentId,
        WarbandEquipmentId = e.WarbandEquipmentId,
        WeaponName = e.WeaponName,
        StatModifiers = string.IsNullOrEmpty(e.StatModifiers)
            ? new List<Rules.RolledStatModifier>()
            : e.StatModifiers.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Split(':'))
                .Where(kv => kv.Length == 2 && Enum.TryParse<Rules.CharacteristicField>(kv[0], out _) && int.TryParse(kv[1], out _))
                .Select(kv => new Rules.RolledStatModifier(Enum.Parse<Rules.CharacteristicField>(kv[0]), int.Parse(kv[1])))
                .ToList(),
        WithoutEffect = e.WithoutEffect
    };

    public static GameItemUseEntity ToEntity(this GameItemUse m) => new()
    {
        Id = m.Id,
        WarbandId = m.WarbandId,
        WarriorId = m.WarriorId,
        EquipmentItemId = m.EquipmentItemId,
        WarriorEquipmentId = m.WarriorEquipmentId,
        WarbandEquipmentId = m.WarbandEquipmentId,
        WeaponName = m.WeaponName,
        StatModifiers = m.StatModifiers.Count == 0 ? null : string.Join(';', m.StatModifiers.Select(x => $"{x.Field}:{x.Value}")),
        WithoutEffect = m.WithoutEffect
    };
}

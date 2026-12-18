namespace MordheimLedgerApp.Core.Data;

/// <summary>Publication d'origine d'une entrée de seed ("publication" + "grade" dans le JSON, grade = nom d'un
/// membre de PublicationGrade, ex. "Grade1c"). Absente, l'entrée hérite de celle de son propriétaire : la bande
/// pour ce que déclare un fichier de bande, l'école pour ses sorts, le Franc-Tireur ou le Dramatis Persona pour
/// les règles qu'il crée. Les catalogues communs la déclarent entrée par entrée.</summary>
public abstract class PublishedSeedData
{
    public string? Publication { get; set; }
    public string? Grade { get; set; }

    internal PublicationRef ResolvePublication(PublicationRef inherited) => new(
        Publication ?? inherited.Publication,
        Grade is { } grade ? Enum.Parse<Models.Library.PublicationGrade>(grade) : inherited.Grade);
}

/// <summary>Publication et grade résolus d'une entrée de seed (voir PublishedSeedData).</summary>
internal readonly record struct PublicationRef(string? Publication, Models.Library.PublicationGrade? Grade);

/// <summary>
/// JSON shape for a warband's seed data (Data/SeedData/*.json, embedded resources). Genuinely common
/// data (universal SpecialRules, the generic Equipment/Skill/Mutation pools, MagicSchools + their
/// Spells) lives once in its own file (SpecialRules.json/Equipment.json/Mutations.json/Skills.json/
/// MagicSchools.json), seeded before any warband file - see AppDatabase.SeedOfficialContentAsync().
/// Warband files only declare what's specific to them, referencing the shared catalogs by id
/// where relevant (SpecialRules/Mutations/MagicSchools). Each translatable field gets a key via the same
/// SeedTranslationAsync helper.
/// </summary>
public class LocalizedText
{
    public string En { get; set; } = string.Empty;
    public string? Fr { get; set; }
}

public class WarbandSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public LocalizedText? Description { get; set; }

    /// <summary>Official quality/provenance tier (mordheimer.net's Core/1a/1b/1c/2a classification,
    /// the sole reference source retained for this - see CLAUDE.md). Matches
    /// MordheimLedgerApp.Core.Models.Library.PublicationGrade member names exactly (e.g. "Grade1a").</summary>
    public string Grade { get; set; } = nameof(Models.Library.PublicationGrade.Core);

    /// <summary>Publication de la bande (ex. "Mordheim Rulebook", "Town Cryer 6") - héritée, avec Grade, par
    /// tout ce que ce fichier déclare sans source propre (voir PublishedSeedData).</summary>
    public string? Publication { get; set; }

    /// <summary>Id reference into Data/SeedData/Races.json (e.g. "Human", "Skaven") - resolved
    /// once at seed time (see AppDatabase.SeedRacesAsync, seeded before any
    /// warband file, same idiom as MagicSchools above). Every band declares exactly one - see
    /// Models.Library.WarbandArchetype.RaceId.</summary>
    public string RaceId { get; set; } = string.Empty;

    /// <summary>Rules SPECIFIC to this warband (e.g. "Ancient Enemies" for Kislevites) - genuinely
    /// common rules (Leader, Wizard, Causes Fear, ...) now live once in Data/SeedData/SpecialRules.json,
    /// seeded before any warband file, so they're never redeclared here anymore. Still find-or-created by
    /// English Name (see AppDatabase.FindOrCreateSpecialRuleAsync) for the rare case two warbands
    /// independently need the exact same band-specific rule.</summary>
    public List<SpecialRuleSeedData> SpecialRules { get; set; } = new();

    /// <summary>Magic school(s) this band grants access to (empty = no spellcasting) - name-only
    /// reference into Data/SeedData/MagicSchools.json, which is the sole owner of each school's
    /// Description and Spells (seeded before any warband file). Multiple warbands may reference the same
    /// school name (e.g. Cult of the Possessed and Beastmen Raiders both use "Chaos Rituals") without
    /// either redeclaring its spell table.</summary>
    public List<MagicSchoolSeedData> MagicSchools { get; set; } = new();

    /// <summary>« Le successeur apprend la magie » - voir WarbandArchetype.SuccessorLearnsMagic.</summary>
    public bool SuccessorLearnsMagic { get; set; }

    public int StartingTreasury { get; set; }
    public int? MaxWarriors { get; set; }
    public int? MinWarriors { get; set; }

    /// <summary>Filename of a MauiImage under Resources/Images/Warbands/ (e.g. "orc_mob.jpg") - resolved
    /// by MAUI's flat resource lookup, no folder prefix needed. Null/empty = tile falls back to a glyph
    /// (see LibraryItemImageView).</summary>
    public string? ImagePath { get; set; }

    public List<WarriorSeedData> Warriors { get; set; } = new();

    /// <summary>Equipment SPECIFIC to this warband (typically rare/restricted items) - the generic common
    /// pool (Dagger, Sword, Mace, ...) now lives once in Data/SeedData/Equipment.json, seeded before any
    /// warband file. See EquipmentSeedData.RestrictedToThisWarband.</summary>
    public List<EquipmentSeedData> Equipment { get; set; } = new();

    /// <summary>Always empty now - every warband's spell table lives in Data/SeedData/MagicSchools.json
    /// instead (see MagicSchools above). Kept for JSON-schema stability rather than removed.</summary>
    public List<SpellSeedData> Spells { get; set; } = new();

    /// <summary>Mutations SPECIFIC to this warband (e.g. Kermesse du Chaos's Nurgle-themed Bénédictions)
    /// - the generic rulebook-wide pool (p.76) now lives once in Data/SeedData/Mutations.json, seeded
    /// before any warband file. Still find-or-created by id for the rare case two warbands
    /// independently need the exact same band-specific mutation.</summary>
    public List<MutationSeedData> Mutations { get; set; } = new();

    /// <summary>Skills SPECIFIC to this warband (its unique "special skill" table, e.g. Orc Mob's
    /// Waaagh!/'Ard 'Ead/...) - the generic common pool (Combat Master, Step Aside, ...) still lives
    /// once in Data/SeedData/Skills.json, seeded before any warband file. See
    /// SkillSeedData.RestrictedToThisWarband/RestrictedToWarriorIds.</summary>
    public List<SkillSeedData> Skills { get; set; } = new();

    /// <summary>This warband's named starting-equipment lists (e.g. "Skaven Heroes Equipment list",
    /// "Marksman Equipment list") - see EquipmentListSeedData. Each WarriorSeedData references one by
    /// name via EquipmentListId. Distinct from Equipment above, which is the Rare/Trading-Post
    /// channel (RestrictedToThisWarband), not tied to any list.</summary>
    public List<EquipmentListSeedData> EquipmentLists { get; set; } = new();
}

public class WarriorSeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public bool IsHero { get; set; }
    public int Cost { get; set; }
    public int? MaxCount { get; set; }
    public int? MinCount { get; set; }
    public int StartingExperience { get; set; }
    public int Movement { get; set; }

    /// <summary>Non-null overrides the displayed Movement value with free text (e.g. "2D6" for Cave
    /// Squigs) - see WarriorArchetype.MovementOverride. Movement itself stays a plain int fallback.</summary>
    public string? MovementOverride { get; set; }

    public int WeaponSkill { get; set; }
    public int BallisticSkill { get; set; }
    public int Strength { get; set; }
    public int Toughness { get; set; }
    public int Wounds { get; set; }
    public int Initiative { get; set; }
    public int Attacks { get; set; }
    public int Leadership { get; set; }
    public LocalizedText? Description { get; set; }

    /// <summary>Rules specific to this one warrior type (e.g. "Chef", "Provoque la Peur") - distinct from
    /// the parent WarbandSeedData.SpecialRules, which apply band-wide regardless of warrior type. Same
    /// find-or-create-by-English-Name reuse as WarbandSeedData.SpecialRules.</summary>
    public List<SpecialRuleSeedData> SpecialRules { get; set; } = new();

    /// <summary>True = this archetype may learn spells - which magic school(s) it can pick from comes
    /// from the parent WarbandSeedData.MagicSchools, not from here (see WarriorArchetype.IsSpellcaster).</summary>
    public bool IsSpellcaster { get; set; }

    /// <summary>True for Mutant/Possessed-type archetypes that may buy Mutations at recruitment.</summary>
    public bool CanBuyMutations { get; set; }

    /// <summary>See WarriorArchetype.MustStartWithMutation.</summary>
    public bool MustStartWithMutation { get; set; }

    /// <summary>Id of one of the parent WarbandSeedData's EquipmentLists entries that this
    /// archetype's Weapons/Armour line draws from - null/omitted = no curated list assigned, falls back
    /// to the full common+band equipment pool in the picker (NOT "never uses equipment" - see
    /// CanUseEquipment for that).</summary>
    public string? EquipmentListId { get; set; }

    /// <summary>False for archetypes the rulebook explicitly forbids from carrying weapons/armour
    /// (Ghouls, Zombies, Trolls, Rat Ogre, Giant Rats... - see their "No Equipment" special rule) -
    /// omitted/true for every ordinary archetype. See WarriorArchetype.CanUseEquipment.</summary>
    public bool CanUseEquipment { get; set; } = true;

    /// <summary>This archetype's row of the warband's "skill table" (e.g. ["Combat","Strength","Speed"])
    /// - matches MordheimLedgerApp.Core.Models.Library.SkillCategory member names. Empty/omitted = not
    /// sourced yet, not "may pick nothing" - see WarriorArchetype.AllowedSkillCategories.</summary>
    public List<string> SkillCategories { get; set; } = new();

    /// <summary>True for "large creature" archetypes (Rat Ogre, Ogre, Troll...) - see
    /// WarriorArchetype.IsLargeCreature.</summary>
    public bool IsLargeCreature { get; set; }

    /// <summary>False for archetypes carrying the "Never Gains Experience" special rule (Zombie...) -
    /// omitted/true for every ordinary archetype. See WarriorArchetype.GainsExperience.</summary>
    public bool GainsExperience { get; set; } = true;

    /// <summary>True for the one archetype that represents this warband's leader (e.g. the Mercenary
    /// Captain) - exactly one per warband file. See WarriorArchetype.IsLeader.</summary>
    public bool IsLeader { get; set; }

    /// <summary>« Successeur imposé » - voir WarriorArchetype.IsDesignatedSuccessor (ex. le Nécromancien).</summary>
    public bool IsDesignatedSuccessor { get; set; }

    /// <summary>« Rachetable après sa mort » (chef seulement) - voir WarriorArchetype.CanBeRehiredAfterDeath (ex. le Vampire).</summary>
    public bool CanBeRehiredAfterDeath { get; set; }

    /// <summary>Id reference into Data/SeedData/RacialProfiles.json (e.g. "Human", "Vampire")
    /// - which creature body type's characteristic maximums govern this archetype's Advance rolls, see
    /// WarriorArchetype.RacialProfileId/RacialProfile. Null/omitted for an archetype whose
    /// GainsExperience is false (Zombie, Dire Wolf...) - the Advance step never triggers for it, so it
    /// never needs one. Declared per-band (here) rather than in a shared lookup table: each band file
    /// already owns everything else specific to its own archetypes, and this keeps a wrong/missing
    /// assignment a one-line fix in the file that actually needs it.</summary>
    public string? RacialProfileId { get; set; }

    /// <summary>Race propre au type (id de Races.json), absent = race de la bande.</summary>
    public string? RaceId { get; set; }
}

public class EquipmentSeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();

    /// <summary>Matches an MordheimLedgerApp.Core.Models.Library.EquipmentCategory member name.</summary>
    public string Category { get; set; } = string.Empty;

    public int Cost { get; set; }
    public int? Rarity { get; set; }

    /// <summary>Null = Cost is fixed. Otherwise the maximum value of a random supplement rolled on top of
    /// Cost at purchase time (e.g. "30 + 3D6 gc" -> Cost 30, CostRandomMax 18) - see
    /// EquipmentItem.CostRandomMax.</summary>
    public int? CostRandomMax { get; set; }

    public LocalizedText? Description { get; set; }

    /// <summary>True = only this warband can buy/carry it (see WarbandArchetypeEquipmentEntity) - the
    /// Rare/Trading-Post channel, bought any time and not tied to a starting EquipmentList. Meant for an
    /// entry declared directly inside a per-band file (e.g. Orc Mob's own "Sanglier de guerre"). For a
    /// COMMON catalog entry (Equipment.json) restricted to several named bands at once, use
    /// RestrictedToWarbandIds instead - the two are mutually exclusive in practice, never both set.</summary>
    public bool RestrictedToThisWarband { get; set; }

    /// <summary>File-name stems (e.g. "Reiklanders", "Marienburgers" - the SeedWarbandFromJsonAsync
    /// argument minus ".json") of every warband allowed to buy this COMMON catalog entry (Equipment.json
    /// only - a per-band file's own entries use RestrictedToThisWarband instead, they only ever concern
    /// the one band that declares them). Resolved in a deferred pass once every warband has been seeded
    /// (see AppDatabase.SeedOfficialContentAsync) since no WarbandArchetype exists yet when Equipment.json
    /// itself is seeded. Null/empty = no multi-band restriction (still common to everyone, matching the
    /// default RestrictedToWarbandArchetypeIds = empty on the runtime model).</summary>
    public List<string>? RestrictedToWarbandIds { get; set; }

    /// <summary>Id(s) of WarriorSeedData entries declared in the SAME warband file that
    /// alone may have this item (e.g. Averlanders' "Long bow" in the shared Scout list - Bergjaeger
    /// only) - null/empty = every warrior of the restricted warband(s)/list members can have it.</summary>
    public List<string>? RestrictedToWarriorIds { get; set; }

    /// <summary>Weapon/armour-specific rules (e.g. "Parry", "Cutting Edge") - find-or-created by
    /// English Name. Only applied when this item is newly created (see AppDatabase) - a band file
    /// re-declaring an already-seeded item by name doesn't re-attach rules, same precedent as
    /// Description there.</summary>
    public List<SpecialRuleSeedData> SpecialRules { get; set; } = new();

    /// <summary>True only for the common pool's Dagger entry - see EquipmentItem.IsFreeDagger.</summary>
    public bool IsFreeDagger { get; set; }

    /// <summary>Profile stats, only meaningful when Category is "Animal" (a mount, e.g. Warhorse/War
    /// Boar - considered equipment by the rulebook, folded into this same catalog rather than a separate
    /// Animal content type) - null for every other category. See EquipmentItem's equivalent fields.</summary>
    public int? Movement { get; set; }
    public int? WeaponSkill { get; set; }
    public int? BallisticSkill { get; set; }
    public int? Strength { get; set; }
    public int? Toughness { get; set; }
    public int? Wounds { get; set; }
    public int? Initiative { get; set; }
    public int? Attacks { get; set; }
    public int? Leadership { get; set; }

    /// <summary>Matches a MordheimLedgerApp.Core.Models.Library.SkillCategory member name - see
    /// EquipmentItem.GrantsSkillCategory. Null for almost every item.</summary>
    public string? GrantsSkillCategory { get; set; }

    /// <summary>See EquipmentItem.GrantsSpecificSkillId. Null for almost every item.</summary>
    public string? GrantsSpecificSkillId { get; set; }

    /// <summary>See EquipmentItem.GrantsRareItemSearchBonus. Null for almost every item.</summary>
    public int? GrantsRareItemSearchBonus { get; set; }

    /// <summary>See EquipmentItem.IsSellable. False/absent for almost every item.</summary>
    public bool IsSellable { get; set; }

    /// <summary>See EquipmentItem.GrantsBonusExplorationDice. Null for almost every item.</summary>
    public int? GrantsBonusExplorationDice { get; set; }

    /// <summary>See EquipmentItem.RaisesCharacteristicMax (a CharacteristicField name, e.g. "WeaponSkill").
    /// Null for almost every item.</summary>
    public string? RaisesCharacteristicMax { get; set; }

    /// <summary>See EquipmentItem.SingleUse - copied as is.</summary>
    public Models.Library.SingleUseProfile? SingleUse { get; set; }

    /// <summary>Race official ids (e.g. "race.undead") - see EquipmentItem.NoEffectOnRaceIds.</summary>
    public List<string>? NoEffectOnRaceIds { get; set; }

    /// <summary>See EquipmentItem.LostAfterOutOfActionOn/LeaderOnly.</summary>
    public int? LostAfterOutOfActionOn { get; set; }
    public bool LostAfterOutOfActionLeaderOnly { get; set; }

    /// <summary>See EquipmentItem.IsUniqueArtefact. False/absent for almost every item - true only for a
    /// one-of-a-kind item permanently tied to a single owner (e.g. a Dramatis Persona's unique gear).</summary>
    public bool IsUniqueArtefact { get; set; }

    /// <summary>See EquipmentItem.IsExplorationOnly. False/absent for almost every item - true only for a
    /// find never sold by a merchant (e.g. the Jewelsmith's gems, the Training Manual).</summary>
    public bool IsExplorationOnly { get; set; }
}

/// <summary>One named starting-equipment list (see WarbandSeedData.EquipmentLists) - ItemIds
/// resolved against either the common Data/SeedData/Equipment.json pool or this same band's own
/// Equipment declarations at seed time.</summary>
public class EquipmentListSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public List<string> ItemIds { get; set; } = new();
}

public class SpellSeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Must match the Id of one of the parent WarbandSeedData's MagicSchools entries.</summary>
    public string MagicSchoolId { get; set; } = string.Empty;
    public int RollValue { get; set; }
    public int? Difficulty { get; set; }
    public LocalizedText Name { get; set; } = new();
    public LocalizedText? Description { get; set; }
}

/// <summary>One magic school entry (see WarbandSeedData.MagicSchools) - find-or-created by id
/// at seed time, same shape/rationale as SpecialRuleSeedData.</summary>
public class MagicSchoolSeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public LocalizedText? Description { get; set; }
}

/// <summary>One race/species entry (Data/SeedData/Races.json, common - not declared per-band) - see
/// Models.Library.Race. find-or-created by id at seed time, same shape as
/// MagicSchoolSeedData.</summary>
public class RaceSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public LocalizedText? Description { get; set; }
}

/// <summary>One creature body type's characteristic maximums (Data/SeedData/RacialProfiles.json,
/// common - not declared per-band) - see Models.Library.RacialProfile. find-or-created by id
/// at seed time, same shape as RaceSeedData; resolved onto each WarriorArchetype via
/// AppDatabase._racialProfileNameByWarriorArchetypeEnglishName (not a per-warrior JSON field - a
/// creature type like "Human" or "Skaven" is shared by dozens of archetypes across the 15 warband
/// files, so a single name-keyed lookup table is simpler to keep correct than repeating the same string
/// on every WarriorSeedData entry).</summary>
public class RacialProfileSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public LocalizedText? Description { get; set; }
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
}

/// <summary>One named, reusable SpecialRule entry (see WarbandSeedData.SpecialRules/WarriorSeedData.
/// SpecialRules) - find-or-created by id at seed time so the same rule attached across
/// multiple warbands/warrior types resolves to a single shared catalog row instead of duplicate text.</summary>
public class SpecialRuleSeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public LocalizedText? Description { get; set; }

    /// <summary>Null = not a purchasable material. Non-null marks this rule as a weapon-material option
    /// (e.g. "Gromril" -&gt; 4) - see SpecialRule.CostMultiplier.</summary>
    public int? CostMultiplier { get; set; }

    /// <summary>Only meaningful alongside CostMultiplier - see SpecialRule.Abbreviation.</summary>
    public string? Abbreviation { get; set; }

    /// <summary>Only meaningful alongside CostMultiplier - see SpecialRule.Rarity.</summary>
    public int? Rarity { get; set; }

    /// <summary>Only meaningful alongside CostMultiplier - see SpecialRule.IsResaleUpgrade. False/absent
    /// for every material except "Ornate Weapon".</summary>
    public bool IsResaleUpgrade { get; set; }

    /// <summary>Warband file stems (e.g. "OrcMob") this Hatred-granting rule targets - see
    /// SpecialRule.HatredTargetWarbandArchetypeIds. Resolved the same deferred way as EquipmentSeedData/
    /// SkillSeedData's RestrictedToWarbandIds (the target WarbandArchetype may not exist yet at seed
    /// time), see AppDatabase's _pendingSharedRestrictions. Null/empty = not a Hatred rule, or one with
    /// no mechanized target yet.</summary>
    public List<string>? HatredTargetWarbandIds { get; set; }

    /// <summary>See SpecialRule.HatredTargetsSpellcasters. False/absent for every rule but "Burn the
    /// Witch!".</summary>
    public bool HatredTargetsSpellcasters { get; set; }
}

/// <summary>One entry of the Mutation catalog - find-or-created by id at seed time, see
/// WarbandSeedData.Mutations. Most entries are shared verbatim across Chaos-adjacent warbands
/// (RestrictedToThisWarband false); some warbands add their own exclusive entries instead (e.g.
/// Kermesse du Chaos's Nurgle-themed Bénédictions).</summary>
public class MutationSeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public LocalizedText? Description { get; set; }
    public int Cost { get; set; }

    /// <summary>True = only this warband may buy it (see WarbandArchetypeMutationEntity) - meant for an
    /// entry declared directly inside a per-band file. For a COMMON catalog entry (Mutations.json)
    /// restricted to several named bands at once, use RestrictedToWarbandIds instead.</summary>
    public bool RestrictedToThisWarband { get; set; }

    /// <summary>Same mechanism as EquipmentSeedData.RestrictedToWarbandIds - only meaningful for an
    /// entry declared in the common Mutations.json catalog.</summary>
    public List<string>? RestrictedToWarbandIds { get; set; }
}

/// <summary>One Skill catalog entry - either from the common pool (Data/SeedData/Skills.json, always
/// unrestricted) or a warband's own special-skill table (WarbandSeedData.Skills).</summary>
public class SkillSeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();

    /// <summary>Matches an MordheimLedgerApp.Core.Models.Library.SkillCategory member name.</summary>
    public string Category { get; set; } = string.Empty;

    public LocalizedText? Description { get; set; }

    /// <summary>True = only the declaring warband may pick it (see WarbandArchetypeSkillEntity) - meant
    /// for an entry declared directly inside a per-band file. For a COMMON catalog entry (Skills.json)
    /// restricted to several named bands at once, use RestrictedToWarbandIds instead.</summary>
    public bool RestrictedToThisWarband { get; set; }

    /// <summary>Same mechanism as EquipmentSeedData.RestrictedToWarbandIds - only meaningful for an
    /// entry declared in the common Skills.json catalog.</summary>
    public List<string>? RestrictedToWarbandIds { get; set; }

    /// <summary>Id(s) of WarriorSeedData entries declared in the SAME warband file that alone
    /// may pick this skill (e.g. "Da Cunnin' Plan" -&gt; ["Orc Boss"]) - null/empty = every warrior of the
    /// restricted warband(s) can pick it. Only meaningful alongside RestrictedToThisWarband.</summary>
    public List<string>? RestrictedToWarriorIds { get; set; }

    /// <summary>Effets de règle (voir Models.Library.SkillEffect) - recopiés tels quels dans Skill.Effects.
    /// Null/absent = compétence purement descriptive.</summary>
    public List<Models.Library.SkillEffect>? Effects { get; set; }

    /// <summary>Warband file stems this skill grants Hatred against (e.g. Sisters of Sigmar's "Righteous
    /// Fury" -&gt; Skaven of Clan Eshin/Undead/Cult of the Possessed/Beastmen Raiders) - see
    /// Skill.HatredTargetWarbandArchetypeIds, same deferred-resolution mechanism as
    /// SpecialRuleSeedData.HatredTargetWarbandIds (added 2026-09-01, so a target band doesn't need to
    /// have seeded yet).</summary>
    public List<string>? HatredTargetWarbandIds { get; set; }
}

/// <summary>One Hired Sword catalog entry (Data/SeedData/HiredSwords.json, always common - no per-band
/// file declares its own, unlike Skill/Mutation). See Models.Library.HiredSword.</summary>
public class HiredSwordSeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public int HireCost { get; set; }
    public int Upkeep { get; set; }
    public int BaseRating { get; set; }
    public LocalizedText? Description { get; set; }

    public int Movement { get; set; }
    public int WeaponSkill { get; set; }
    public int BallisticSkill { get; set; }
    public int Strength { get; set; }
    public int Toughness { get; set; }
    public int Wounds { get; set; }
    public int Initiative { get; set; }
    public int Attacks { get; set; }
    public int Leadership { get; set; }

    /// <summary>Matches MordheimLedgerApp.Core.Models.Library.SkillCategory member names.</summary>
    public List<string> AllowedSkillCategories { get; set; } = new();

    /// <summary>Id(s) of EquipmentSeedData entries already seeded from Equipment.json (this
    /// runs after SeedEquipmentAsync) - resolved against _equipmentIdsByOfficialId, throws on an
    /// unknown id (same fail-fast precedent as the other XxxIdsByOfficialId lookups).</summary>
    public List<string> StartingEquipmentIds { get; set; } = new();

    /// <summary>Lots d'équipement au choix (Models.Library.HiredSword.StartingEquipmentChoices), ids d'Equipment.json
    /// résolus comme StartingEquipmentIds - un id répété dans un lot = deux exemplaires.</summary>
    public List<List<string>> StartingEquipmentChoices { get; set; } = new();

    /// <summary>Same mechanism as EquipmentSeedData.RestrictedToWarbandIds - null/empty = hireable by
    /// every warband.</summary>
    public List<string>? RestrictedToWarbandIds { get; set; }

    /// <summary>Named special rules unique to this Hired Sword (e.g. Troll Slayer's "Deathwish") - found-
    /// or-created the same way as EquipmentSeedData.SpecialRules (inline, not a shared-catalog stub).
    /// Only the clean single-effect rules go here - a Hired Sword's more elaborate systems (unique skill
    /// lists, a companion profile, a market sub-table) stay free text in Description instead.</summary>
    public List<SpecialRuleSeedData> SpecialRules { get; set; } = new();

    /// <summary>See Models.Library.HiredSword.MagicSchoolId. Null for almost every Hired Sword - so far
    /// only the Warlock ("Lesser Magic"). Name-only stub (no Description) - same idiom as a per-band
    /// file's SpecialRules/Mutations stubs (see CLAUDE.md's "données communes centralisées" note):
    /// resolved via the same FindOrCreateMagicSchoolAsync cache SeedMagicSchoolsAsync already populates
    /// from MagicSchools.json, whichever of the two seeds first.</summary>
    public string? MagicSchoolId { get; set; }

    /// <summary>Race (id de Races.json), absent = inconnue.</summary>
    public string? RaceId { get; set; }
}

/// <summary>One named "Dramatis Persona"/special character (Data/SeedData/DramatisPersonae.json, a
/// single shared catalog seeded like HiredSwords.json - not declared per-band) - see
/// Models.Library.DramatisPersona for why this is a separate, deliberately smaller shape than
/// HiredSwordSeedData (no AllowedSkillCategories/StartingEquipmentIds: these characters don't advance
/// or shop, their gear/skills stay part of Description).</summary>
public class DramatisPersonaSeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public LocalizedText? Description { get; set; }

    /// <summary>See Models.Library.DramatisPersona.PairDescription - the shared "duo" lore text, only set
    /// on Marquand's entry. Null for every other persona (Ulli included - hers is null, only Marquand
    /// carries it, see IsHiddenFromSearchPicker for why he's the "primary" of the pair).</summary>
    public LocalizedText? PairDescription { get; set; }

    public int Movement { get; set; }
    public int WeaponSkill { get; set; }
    public int BallisticSkill { get; set; }
    public int Strength { get; set; }
    public int Toughness { get; set; }
    public int Wounds { get; set; }
    public int Initiative { get; set; }
    public int Attacks { get; set; }
    public int Leadership { get; set; }

    /// <summary>Matches MordheimLedgerApp.Core.Models.Library.DramatisPersonaHireFeeKind member names
    /// ("Gold"/"None"/"Wyrdstone"/"Pair") - see that enum's doc.</summary>
    public string FeeKind { get; set; } = nameof(MordheimLedgerApp.Core.Models.Library.DramatisPersonaHireFeeKind.Gold);

    public int? HireCost { get; set; }
    public int? Upkeep { get; set; }
    public int RatingBonus { get; set; }
    public bool IsWanderer { get; set; }

    /// <summary>See Models.Library.DramatisPersona.RequiresRatingDisadvantage - false for almost every
    /// character.</summary>
    public bool RequiresRatingDisadvantage { get; set; }

    /// <summary>See Models.Library.DramatisPersona.RequiresCooldownBeforeResearch - true for Aenur and
    /// Ulli &amp; Marquand only.</summary>
    public bool RequiresCooldownBeforeResearch { get; set; }

    /// <summary>Id of another DramatisPersonaSeedData entry in the SAME file - see
    /// Models.Library.DramatisPersona.PairedWithDramatisPersonaId. Resolved AFTER the whole file is seeded
    /// (deferred, see AppDatabase.SeedDramatisPersonaeAsync's pendingPairings) since the referenced entry
    /// may appear later in the array. Null for every persona except Ulli/Marquand.</summary>
    public string? PairedWithPersonaId { get; set; }

    /// <summary>See Models.Library.DramatisPersona.IsHiddenFromSearchPicker - true for Ulli only.</summary>
    public bool HiddenFromSearchPicker { get; set; }

    /// <summary>Same mechanism as HiredSwordSeedData.RestrictedToWarbandIds - null/empty = hireable by
    /// every warband.</summary>
    public List<string>? RestrictedToWarbandIds { get; set; }

    /// <summary>Every clean, single-effect rule (reused or genuinely unique to this character) - found-
    /// or-created the same way as HiredSwordSeedData.SpecialRules. Only real branching/multi-step systems
    /// stay free text in Description instead (see DramatisPersona's own doc).</summary>
    public List<SpecialRuleSeedData> SpecialRules { get; set; } = new();

    /// <summary>Id(s) of EquipmentSeedData entries - same resolution as
    /// HiredSwordSeedData.StartingEquipmentIds (runs after SeedEquipmentAsync, resolved against
    /// _equipmentIdsByOfficialId, throws on an unknown id).</summary>
    public List<string> StartingEquipmentIds { get; set; } = new();

    /// <summary>Id(s) of SkillSeedData entries this character already knows (e.g. Aenur:
    /// "Strike to Injure") - resolved against _skillIdsByOfficialId (runs after SeedSkillsAsync, throws
    /// on an unknown id, same fail-fast precedent as StartingEquipmentIds).</summary>
    public List<string> SkillIds { get; set; } = new();

    /// <summary>See Models.Library.DramatisPersona.MagicSchoolId - same name-only stub idiom as
    /// HiredSwordSeedData.MagicSchoolName.</summary>
    public string? MagicSchoolId { get; set; }

    /// <summary>Race (id de Races.json), absent = inconnue.</summary>
    public string? RaceId { get; set; }

    /// <summary>Id of an EquipmentSeedData/Equipment.json entry - see Models.Library.
    /// DramatisPersona.AlternativePaymentItemId. Same resolution as StartingEquipmentIds (runs after
    /// SeedEquipmentAsync, resolved against _equipmentIdsByOfficialId, throws on an unknown id). Null
    /// for almost every character - only meaningful when FeeKind is Gold.</summary>
    public string? AlternativePaymentItemId { get; set; }
}

/// <summary>One row of the rulebook's Serious Injuries charts (Data/SeedData/Injuries.json, common to
/// every warband - not declared per-band). See Injury.Category/RollRange.</summary>
public class InjurySeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();

    /// <summary>Matches an MordheimLedgerApp.Core.Models.Library.InjuryCategory member name.</summary>
    public string Category { get; set; } = string.Empty;

    public string? RollRange { get; set; }

    /// <summary>See Models.Library.Injury.BranchRange - only set for the Arm Wound (23)/Smashed Leg (25)
    /// rows, which are split into two entries (light "2-6" / severe "1") sharing the same RollRange.</summary>
    public string? BranchRange { get; set; }

    public LocalizedText? Description { get; set; }

    /// <summary>Rules permanently granted to whoever carries this Injury (e.g. Stupidity/Frenzy from
    /// Madness, 24) - find-or-created by id, same convention/shared cache as
    /// EquipmentSeedData.SpecialRules. Resolved into a real WarriorRow SpecialRules chip via
    /// Injury.SpecialRules once attached (see WarbandDetailViewModel.ToRow), not a separate mechanized
    /// effect - the chip/rule reminder IS the effect for this kind of result.</summary>
    public List<SpecialRuleSeedData> SpecialRules { get; set; } = new();
}

/// <summary>One entry of the rulebook's Exploration chart (Data/SeedData/ExplorationResults.json,
/// common - not declared per-band). See Models.Library.ExplorationResult.</summary>
public class ExplorationResultSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public int DiceCount { get; set; }
    public int Value { get; set; }
    public LocalizedText Name { get; set; } = new();
    public LocalizedText Description { get; set; } = new();

    /// <summary>See Models.Library.ExplorationResult.ShortDescription. Null (almost every entry) = the
    /// wizard shows Description as-is.</summary>
    public LocalizedText? ShortDescription { get; set; }

    public bool RollsIndependently { get; set; }

    /// <summary>Matches an MordheimLedgerApp.Core.Models.Library.ExplorationStatField member name (e.g.
    /// "Toughness") - null (the vast majority) for entries with no stat test. See
    /// Models.Library.ExplorationResult.StatTestField.</summary>
    public string? StatTestField { get; set; }

    /// <summary>See Models.Library.ExplorationResult.StatTestTargetsLeader. False/absent for almost every
    /// entry - so far only Tavern (Taverne).</summary>
    public bool StatTestTargetsLeader { get; set; }

    /// <summary>See Models.Library.ExplorationResult.AutoPassStatTestWarbandArchetypeIds. Null/absent
    /// for almost every entry - so far only Tavern (Taverne).</summary>
    public List<string>? AutoPassStatTestWarbandArchetypeIds { get; set; }

    /// <summary>See Models.Library.ExplorationResult.RequiresDoubleRoll. False/absent for almost every
    /// entry - so far only Merchant's House (Maison du Marchand).</summary>
    public bool RequiresDoubleRoll { get; set; }

    /// <summary>Matches an MordheimLedgerApp.Core.Models.Library.ExplorationStatField member name - see
    /// Models.Library.ExplorationResult.BonusStatTestField. Null for almost every entry - so far only
    /// Shattered Building (Bâtiment Éventré).</summary>
    public string? BonusStatTestField { get; set; }

    /// <summary>See Models.Library.ExplorationResult.RequiresSentHero. False/absent for almost every
    /// entry - so far only the Pit (La Fosse).</summary>
    public bool RequiresSentHero { get; set; }

    public List<ExplorationOutcomeSeedData> Outcomes { get; set; } = new();
}

/// <summary>One mechanized branch of an ExplorationResultSeedData - see
/// Models.Library.ExplorationOutcome for the field-by-field meaning.</summary>
public class ExplorationOutcomeSeedData
{
    public int? SubRollMin { get; set; }
    public int? SubRollMax { get; set; }

    /// <summary>Matches an MordheimLedgerApp.Core.Models.Library.ExplorationOutcomeKind member name.</summary>
    public string Kind { get; set; } = "None";

    public string? GoldFormula { get; set; }
    public string? EquipmentItemId { get; set; }
    public string? ItemQuantityFormula { get; set; }
    public string? FoundValueFormula { get; set; }
    public string? MaterialRuleId { get; set; }
    public string? SecondaryEquipmentItemId { get; set; }
    public string? AlternativeEquipmentItemId { get; set; }
    public string? Note { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.BranchText. Null for almost every outcome - so far
    /// only "conditioned by warband identity" branches (Straggler).</summary>
    public LocalizedText? BranchText { get; set; }

    public bool? StatTestPass { get; set; }
    public bool CausesSickness { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.RequiresDoubleRoll. False/absent for almost every
    /// outcome.</summary>
    public bool RequiresDoubleRoll { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.CausesDeath. False/absent for almost every
    /// outcome - so far only the Pit's (La Fosse) "devoured" branch.</summary>
    public bool CausesDeath { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.TriggersArtefactRoll. False/absent for almost
    /// every outcome - so far only Noble's Villa (Villa d'un Noble) and Hidden Treasure (Trésor Caché).</summary>
    public bool TriggersArtefactRoll { get; set; }

    /// <summary>English WarbandArchetype.Name(s) - see Models.Library.ExplorationOutcome.
    /// RestrictedToWarbandArchetypeIds. Null/absent (almost every outcome) = no restriction.</summary>
    public List<string>? RestrictedToWarbandArchetypeIds { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.GrantsNextExplorationBonusDie. False/absent for
    /// almost every outcome - so far only Straggler's (Traînard) "any other warband" branch.</summary>
    public bool GrantsNextExplorationBonusDie { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.GrantsLeaderExperience. Null/absent for almost
    /// every outcome - so far only Straggler's (Traînard) Possessed branch.</summary>
    public int? GrantsLeaderExperience { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.GrantsFreeHenchmanArchetypeId. Null/absent for
    /// almost every outcome - so far only Straggler's (Traînard) Undead branch ("Zombie").</summary>
    public string? GrantsFreeHenchmanArchetypeId { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.GrantsDistributedHeroExperienceFormula. Null for
    /// almost every outcome - so far only Prisoners' Possessed branch ("D3").</summary>
    public string? GrantsDistributedHeroExperienceFormula { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.GrantsOptionalEquippedHenchman. False/absent for
    /// almost every outcome - so far only Prisoners' "other warbands" catch-all branch.</summary>
    public bool GrantsOptionalEquippedHenchman { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.NextGameNoteText. Null for almost every outcome -
    /// so far only Graveyard's catch-all branch.</summary>
    public LocalizedText? NextGameNoteText { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.GrantsWeaponBlessing. False/absent for almost
    /// every outcome - so far only Shrine's Sisters of Sigmar/Witch Hunters branch.</summary>
    public bool GrantsWeaponBlessing { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.GrantsCatacombReroll. False/absent for almost
    /// every outcome - so far only Entrance to the Catacombs' single branch.</summary>
    public bool GrantsCatacombReroll { get; set; }

    /// <summary>See Models.Library.ExplorationOutcome.GrantsFreeHiredSword. False/absent for almost
    /// every outcome - so far only Returning a Favour's ((3,6)) single branch.</summary>
    public bool GrantsFreeHiredSword { get; set; }
}

/// <summary>One magic school plus its full spell table (Data/SeedData/MagicSchools.json only) - the
/// explicit owner of a school's spells, referenced by warband files via WarbandSeedData.MagicSchools
/// (name-only, no Description, no Spells) to link a spellcaster without redeclaring the table.</summary>
public class MagicSchoolWithSpellsSeedData : PublishedSeedData
{
    /// <summary>Identifiant stable (slug, ex. "equipment.sword") - jamais modifié une fois publié, même si
    /// l'entrée est renommée. Toute référence entre fichiers de seed passe par lui, jamais par un nom.</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Name { get; set; } = new();
    public LocalizedText? Description { get; set; }
    public List<SpellSeedData> Spells { get; set; } = new();
}

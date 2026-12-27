namespace MordheimLedgerApp.Core.Models.Library;

/// <summary>
/// A Trading Post catalog entry. Seeded from the rulebook but fully editable/creatable by the
/// player (see roadmap: no closed content system) — IsCustom just flags the badge shown in the UI.
/// </summary>
public class EquipmentItem : IPublished
{
    public int Id { get; set; }

    /// <summary>Resolved display text in the requested language - see LibraryService's
    /// ResolveTranslationsAsync/SetTranslationAsync.</summary>
    public string Name { get; set; } = string.Empty;
    public EquipmentCategory Category { get; set; }
    public int Cost { get; set; }

    /// <summary>Null = Common (always available). Otherwise the rarity value (2D6 roll needed to find it).</summary>
    public int? Rarity { get; set; }

    /// <summary>Null = Cost is fixed. Otherwise the maximum possible value of a random supplement rolled
    /// on top of Cost at purchase time (e.g. "30 + 3D6 gc" -> Cost 30, CostRandomMax 18) - lets the
    /// catalog/UI surface the worst-case total for budgeting without actually simulating the dice roll
    /// (same "no rules engine V1" stance as the rest of the Library: the player rolls and adjusts the
    /// warband's treasury manually).</summary>
    public int? CostRandomMax { get; set; }

    public string? Description { get; set; }

    /// <summary>Translation slot backing Name/Description - persistence-only, not for display.</summary>
    public string? NameKey { get; set; }
    public string? DescriptionKey { get; set; }

    public ContentSource Source { get; set; }
    /// <summary>Publication d'origine (titre officiel anglais, non traduit, ex. "Mordheim Rulebook",
    /// "Town Cryer #22") - null pour une entrée personnelle. Affichée avec son grade dans le récap du Codex.</summary>
    public string? Publication { get; set; }
    /// <summary>Grade de la publication (null = inconnu, entrée personnelle) - la bande garde le sien dans
    /// WarbandArchetype.Grade.</summary>
    public PublicationGrade? Grade { get; set; }

    /// <summary>Identifiant stable du contenu officiel (id slug du JSON de seed, ex. "equipment.sword"),
    /// jamais modifié ni réattribué - null pour une entrée créée par l'utilisateur.</summary>
    public string? OfficialId { get; set; }

    /// <summary>Empty = no art yet, tile falls back to a glyph (see LibraryItemImageView).</summary>
    public string ImagePath { get; set; } = string.Empty;

    /// <summary>Empty = common to every warband. Non-empty = canon-restricted to these WarbandArchetype
    /// ids (e.g. "Hache Naine" - Dwarf warbands only). This is the Rare/Trading-Post acquisition
    /// channel (bought any time, not tied to a starting EquipmentList) - see EquipmentList for the
    /// other, starting-list channel. Editable via EquipmentItemEditDialog.</summary>
    public List<int> RestrictedToWarbandArchetypeIds { get; set; } = new();

    /// <summary>Empty = every warrior of the restricted warband(s) (or every member of whichever
    /// EquipmentList(s) this item belongs to) can pick it. Non-empty = further restricted to specific
    /// WarriorArchetype ids (e.g. Averlanders' "Long bow" - Bergjaeger only, despite being in the
    /// shared Scout list; Middenheim's "Wolfcloak" - Middenheim Heroes only). Seed-only for now, same
    /// precedent as Skill.RestrictedToWarriorArchetypeIds - no EquipmentItemEditDialog UI.</summary>
    public List<int> RestrictedToWarriorArchetypeIds { get; set; } = new();

    /// <summary>Weapon/armour-specific rules (e.g. "Parry", "Cutting Edge") - same shared SpecialRule
    /// catalog as WarbandArchetype/WarriorArchetype/Animal, editable via EquipmentItemEditDialog.</summary>
    public List<SpecialRule> SpecialRules { get; set; } = new();

    /// <summary>True only for the catalog's Dagger entry - the rulebook assumes every warrior already
    /// carries one for free ("up to two close combat weapons... in addition to his free dagger"), so the
    /// first one added to a warrior's gear costs nothing and doesn't count against the 2-melee-weapon
    /// cap (see WeaponLimits); any further Dagger purchase (e.g. dual-wielding) costs the normal Cost and
    /// counts normally. See EquipmentPick.IsFree/WarbandEditDialogViewModel.AddEquipment for where the
    /// "already has one" check happens.</summary>
    public bool IsFreeDagger { get; set; }

    /// <summary>Profile stats, only meaningful when Category is Animal (a mount, e.g. Warhorse/War
    /// Boar) - null for every other category. The rulebook treats mounts as equipment, so they live in
    /// this same catalog rather than a separate content type; these fields are simply unused outside
    /// EquipmentCategory.Animal. See StatRowView for the shared display/edit grid.</summary>
    public int? Movement { get; set; }
    public int? WeaponSkill { get; set; }
    public int? BallisticSkill { get; set; }
    public int? Strength { get; set; }
    public int? Toughness { get; set; }
    public int? Wounds { get; set; }
    public int? Initiative { get; set; }
    public int? Attacks { get; set; }
    public int? Leadership { get; set; }

    /// <summary>Null for almost every item. Non-null marks an item that permanently expands its
    /// carrier's Advance-roll skill choices - e.g. the Alchemist's Notebook grants Academic on top of
    /// whatever skill lists the Warrior already has. Computed live from whichever items the Warrior
    /// currently carries (see Core.Rules.SkillEligibility.EffectiveAllowedCategories) rather than baked
    /// into Warrior.AllowedSkillCategories at find time - same "no rules engine V1" stance as the rest
    /// of the Library, just enough logic to resolve which skill lists are on offer, nothing else.</summary>
    public SkillCategory? GrantsSkillCategory { get; set; }

    /// <summary>OfficialId of an existing Skill (e.g. "skill.academic.haggle"). Null for almost every item. Non-null marks an item
    /// that unlocks this ONE specific skill for its carrier's Advance pick regardless of the Warrior's
    /// normal AllowedSkillCategories (e.g. Merchant's House's Order of Freetraders symbol - Maison du
    /// Marchand - unlocks Haggle specifically, not the whole Academic category it belongs to). Narrower
    /// than GrantsSkillCategory (a whole list) - computed live the same way, see Core.Rules.
    /// SkillEligibility.EffectiveExtraSkillOfficialIds.</summary>
    public string? GrantsSpecificSkillOfficialId { get; set; }

    /// <summary>Null for almost every item. Non-null marks an item that grants this bonus to a future
    /// Rare Item search roll while carried by a Hero (e.g. the Jewelsmith's gems - Bijoutier - +1 if
    /// kept instead of sold). The Rare Item search feature itself isn't built yet (Trading Post) - this
    /// field and Core.Rules.RareItemSearchBonus exist so the bonus is ready to apply automatically the
    /// moment that feature lands, same "resolve the numbers now, no rules engine V1 beyond that" stance
    /// as GrantsSkillCategory.</summary>
    public int? GrantsRareItemSearchBonus { get; set; }

    /// <summary>True marks this catalog item as itself a sellable find (e.g. the Jewelsmith's gems -
    /// Bijoutier) - the item IS the valuable thing, not a weapon carrying an optional resale-upgrade
    /// material (contrast SpecialRule.IsResaleUpgrade, e.g. "Ornate Weapon"). False/default for
    /// everything else - see Models.WarbandEquipment.IsSellable, which checks both.</summary>
    public bool IsSellable { get; set; }

    /// <summary>True for a one-of-a-kind item permanently tied to a single owner (e.g. Aenur's sword
    /// Ienh-Khain, a Dramatis Persona's unique starting gear - see DramatisPersona.StartingEquipmentIds)
    /// - never purchasable at the Trading Post or addable to a starting EquipmentList regardless of
    /// Category, unlike EquipmentCategory.MagicalArtefact which is reserved specifically for the
    /// rulebook's 6 canonical Magical Artefacts (Core.Rules.MagicalArtefactTable) and shouldn't be
    /// repurposed for this. Same exclusion point as MagicalArtefact (see
    /// EquipmentItemViewModel.ApplyFilter's AllowedWarbandArchetypeId branch) - Codex/CRUD browsing and
    /// any detail/recap dialog still show it normally, only purchase/recruitment pickers hide it.
    /// Seed-only for now (no EquipmentItemEditDialog UI), same precedent as GrantsSkillCategory/
    /// RestrictedToWarriorArchetypeIds.</summary>
    public bool IsUniqueArtefact { get; set; }

    /// <summary>True for an item found ONLY via the Exploration table (Jewelsmith's gems - Quartz
    /// Stones/Amethyst/Necklace, or the Training Manual) - never sold by a Trading Post merchant, only
    /// ever gained as loot and then optionally resold. Distinct field from IsSellable (a true fact about
    /// the item - these ARE sellable - but a SEPARATE concern from whether it can be bought in the first
    /// place; conflating the two by reusing IsSellable alone for both was flagged as unclear, 2026-09-05
    /// retour utilisateur - "dans le json c'est pas explicite... je veux mettre un objet non achetable
    /// comme je fais ?"). Same exclusion point as MagicalArtefact/IsUniqueArtefact (see
    /// EquipmentItemViewModel.ApplyFilter's AllowedWarbandArchetypeId branch) - Codex/CRUD browsing and
    /// any detail/recap dialog still show it normally, only purchase/recruitment pickers hide it.
    /// Seed-only for now (no EquipmentItemEditDialog UI), same precedent as IsUniqueArtefact.</summary>
    public bool IsExplorationOnly { get; set; }

    /// <summary>Null for almost every item. Non-null marks an item that grants this many EXTRA dice to
    /// the warband's post-battle Exploration roll while carried by a warrior (e.g. the All-seeing Eye
    /// of Numas - Œil Omniscient de Numas: "roll two dice instead of one for the bearer"). Computed live
    /// from currently-carried equipment, same idiom as GrantsSkillCategory - see Core.Rules.
    /// ExplorationDiceBonus, fed into Core.Rules.ExplorationChart.ComputeDiceCount's bonusDice
    /// parameter.</summary>
    public int? GrantsBonusExplorationDice { get; set; }

    /// <summary>Characteristic whose racial maximum rises by one while a warrior carries this item - e.g.
    /// the Training Manual (Manuel d'Entraînement, Fighting Arena find): "his Weapon Skill may advance one
    /// point beyond the normal maximum". Null for almost every item. Computed live from carried equipment,
    /// same idiom as GrantsSkillCategory - see Core.Rules.CharacteristicIncreaseRules.
    /// WithEquipmentBonuses.</summary>
    public Rules.CharacteristicField? RaisesCharacteristicMax { get; set; }

    /// <summary>Objet à usage unique (drogue, poison, Ail…) : quand il sert et ce qu'il fait - null = objet ordinaire.
    /// Voir Core.Rules.SingleUseRules.</summary>
    public SingleUseProfile? SingleUse { get; set; }

    /// <summary>« Sans effet sur » ces races (Ombre Cramoisie : Morts-Vivants, Possédés). Informatif : le début de partie
    /// affiche un message ambre, sans bloquer. Voir Core.Rules.RaceRules.IsWithoutEffect.</summary>
    public List<int> NoEffectOnRaceIds { get; set; } = new();

    /// <summary>Perdu après une bataille où son porteur a été mis hors de combat : sur 1D6 inférieur ou égal à cette valeur
    /// (Habits de soie de Cathay : 1-3), null = jamais. Voir Core.Rules.SingleUseRules.IsAtRiskAfterOutOfAction.</summary>
    public int? LostAfterOutOfActionOn { get; set; }

    /// <summary>Le risque ne vaut que si le porteur est le chef (Habits de soie : « whose leader is wearing »).</summary>
    public bool LostAfterOutOfActionLeaderOnly { get; set; }
}

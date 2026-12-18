namespace MordheimLedgerApp.Core.Models.Library;

/// <summary>
/// A named, reusable rule (e.g. "Chef"/"Leader", "Provoque la Peur"/"Causes Fear") shared across
/// warbands and warrior types via WarbandArchetypeSpecialRuleEntity/WarriorArchetypeSpecialRuleEntity
/// join tables, instead of being duplicated as free text on every archetype that has it. Description
/// text stays generic/mechanical (no per-archetype flavor) so the same entry reads correctly wherever
/// it's attached - archetype-specific flavor belongs on the archetype's own Description instead.
/// Descriptive text only, same "no rules engine V1" boundary as the rest of the Library.
/// </summary>
public class SpecialRule : IPublished
{
    public int Id { get; set; }

    /// <summary>Resolved display text in the requested language - see LibraryService's
    /// ResolveTranslationsAsync.</summary>
    public string Name { get; set; } = string.Empty;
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

    /// <summary>Null = this rule has no purchase-cost effect (the vast majority). Non-null marks it as a
    /// selectable "material" a player can apply to a hand-to-hand weapon when buying it for a warrior
    /// (e.g. "Gromril" -&gt; 4, "Ithilmar" -&gt; 3): the actual gc paid is the weapon's Cost times this
    /// multiplier - see WarriorEquipment.MaterialRule. Editable like any other SpecialRule field, so
    /// correcting the multiplier (or the rule text) here applies everywhere it's used - no rules engine
    /// beyond this one multiplication, same "no rules engine V1" stance as the rest of the Library.</summary>
    public int? CostMultiplier { get; set; }

    /// <summary>Only meaningful alongside CostMultiplier (material rules, e.g. "Gromril" -&gt; "G",
    /// "Ithilmar" -&gt; "I") - short suffix shown on a purchased weapon's chip ("Sword (G)") so the chip
    /// stays compact instead of appending the full material name. Null/empty = no suffix shown (see
    /// EquipmentPick.Name/WarriorEquipment.NameDisplay).</summary>
    public string? Abbreviation { get; set; }

    /// <summary>Only meaningful alongside CostMultiplier (material rules) - the Trading Post "Rare X"
    /// rating for finding this material (e.g. Gromril -&gt; 11, Ithilmar -&gt; 9), same field/meaning as
    /// EquipmentItem.Rarity. Informational only, no rules engine consumes it - same "no rules engine V1"
    /// stance as the rest of the Library.</summary>
    public int? Rarity { get; set; }

    /// <summary>Only meaningful alongside CostMultiplier - false for every purchase-time material
    /// (Gromril/Ithilmar: a normal upgrade a warrior buys and keeps, never resold) except one so far,
    /// "Ornate Weapon" (Overturned Cart's "worth twice the normal value if sold"): true marks a material
    /// whose CostMultiplier ALSO represents a resale value, letting Models.WarbandEquipment.IsSellable
    /// derive straight from it instead of a separate ad-hoc field - see IWarbandService.
    /// SellWarbandItemAsync, which reuses Core.Rules.EquipmentPricing.CalculateCost (the same formula as
    /// a purchase) rather than a bespoke sell-price calculation.</summary>
    public bool IsResaleUpgrade { get; set; }

    /// <summary>Empty = not a Hatred-granting rule (or a Hatred rule with no mechanized target yet -
    /// e.g. a target warband not covered by any imported WarbandArchetype). Non-empty = this rule
    /// grants Hatred against these specific WarbandArchetypes (never a Race - confirmed with the user,
    /// Hatred always targets a warband type, not a broader faction). Fixed per rule, never chosen at
    /// play - see WarriorHatred/HatredTargetTable for the separate per-Warrior "Rancune" injury result,
    /// whose target IS chosen at play and isn't stored here. A rule with several targets (e.g. "Hammer
    /// of Witches") renders as one chip per target on the warrior card rather than one combined chip -
    /// see WarbandDetailViewModel.ToRow.</summary>
    public List<int> HatredTargetWarbandArchetypeIds { get; set; } = new();

    /// <summary>A distinct, narrower kind of mechanized Hatred target than HatredTargetWarbandArchetypeIds
    /// above - that field targets a whole warband TYPE ("Skavens"), this one targets a MODEL TRAIT that
    /// cuts across every band ("Burn the Witch!"/"Au Bûcher !": Witch Hunters hate every spellcaster,
    /// whatever band that spellcaster belongs to - not expressible as a list of WarbandArchetype ids).
    /// False for every rule but this one so far - added 2026-08-28 rather than generalizing into a full
    /// "target kind" concept, since only one rule needs it. Renders as its own "Haine : {0}" chip, same
    /// as a WarbandArchetype target - see WarbandDetailViewModel.BuildSpecialRuleChips/BuildRuleHatredChips.</summary>
    public bool HatredTargetsSpellcasters { get; set; }
}

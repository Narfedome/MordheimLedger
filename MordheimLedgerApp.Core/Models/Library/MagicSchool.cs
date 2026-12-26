namespace MordheimLedgerApp.Core.Models.Library;

/// <summary>
/// A spell/prayer/ritual tradition (e.g. "Nécromancie", "Prières de Taal", "Magie Waaagh") - the
/// entity Spell.MagicSchoolId points to and WarbandArchetype.MagicSchools grants access to. Splitting
/// this out of the free-text SpellListName it used to be lets a band's granted school(s) drive both
/// which spells are selectable for its casters (see WarriorEditDialogViewModel.AddSpell) and which
/// other bands could be granted the same school (e.g. adding Necromancy to a non-Undead band), instead
/// of relying on matching strings typed identically in several places.
/// </summary>
public class MagicSchool : IPublished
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
}

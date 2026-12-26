using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;

namespace MordheimLedgerApp.Presentation.Warbands;

/// <summary>Un guerrier de la bande et ce que le Codex dit de lui (<see cref="WarriorRosterBuilder"/>).</summary>
/// <param name="RoleName">Nom de son type ou du Franc-Tireur, « ? » s'il a été supprimé du Codex ; vide pour un Dramatis Persona,
/// dont le nom est déjà celui du personnage.</param>
/// <param name="SpecialRules">Règles de la bande, puis de son type.</param>
/// <param name="MagicSchools">Écoles où il pioche ses sorts, vide s'il n'est pas lanceur.</param>
/// <param name="HatredChips">Ses haines, toutes sources réunies.</param>
/// <param name="Persona">Son profil du Codex s'il est un Dramatis Persona.</param>
public sealed record RosterWarrior(
    Warrior Warrior,
    string RoleName,
    IReadOnlyList<SpecialRuleChip> SpecialRules,
    IReadOnlyList<MagicSchool> MagicSchools,
    IReadOnlyList<WarriorHatredChip> HatredChips,
    DramatisPersona? Persona = null);

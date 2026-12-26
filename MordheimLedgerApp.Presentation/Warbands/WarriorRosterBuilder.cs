using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.Warbands;

/// <summary>Résout les guerriers enregistrés d'une bande avec le Codex : nom du rôle, règles spéciales, écoles de magie, haines.
/// Commun à la fiche de bande et à la Fin de partie. Les catalogues sont lus une fois par l'appelant.</summary>
/// <param name="warriorArchetypes">Types de guerrier de la bande.</param>
/// <param name="hiredSwords">Tous les Francs-Tireurs, sans filtre : un guerrier déjà engagé garde son nom si son entrée a depuis été
/// restreinte à d'autres bandes.</param>
/// <param name="dramatisPersonae">Tous les Dramatis Personae, sans filtre.</param>
/// <param name="bandSpecialRules">Règles de la bande, portées par tous ses guerriers.</param>
/// <param name="bandMagicSchools">Écoles de la bande, où piochent ses lanceurs.</param>
/// <param name="warbandArchetypeNames">Nom de tous les types de bande : une haine peut viser n'importe lequel.</param>
/// <param name="allMagicSchools">Toutes les écoles, pour celle qu'un guerrier a apprise en propre (Warrior.ExtraMagicSchoolId).</param>
/// <param name="leaderRule">La règle « Chef » du Codex ; sans elle, celle d'un type de la bande qui la porte (aucun, pour une bande
/// dont le chef a une règle à la place : Reiklander, Discipline Militaire).</param>
public sealed class WarriorRosterBuilder(ILocalizer loc, IReadOnlyList<WarriorArchetype> warriorArchetypes, IReadOnlyList<HiredSword> hiredSwords,
    IReadOnlyList<DramatisPersona> dramatisPersonae, IReadOnlyList<SpecialRule> bandSpecialRules, IReadOnlyList<MagicSchool> bandMagicSchools,
    IReadOnlyDictionary<int, string> warbandArchetypeNames, IReadOnlyList<MagicSchool>? allMagicSchools = null, SpecialRule? leaderRule = null)
{
    private readonly IReadOnlyList<MagicSchool> _allMagicSchools = allMagicSchools ?? [];

    private readonly SpecialRule? _leaderRule = leaderRule
        ?? warriorArchetypes.SelectMany(a => a.SpecialRules).FirstOrDefault(r => r.OfficialId == OfficialIds.LeaderRule);

    /// <summary>Un successeur (chef dont le type n'est pas un type de chef) : il faut la règle Chef du Codex.</summary>
    public static bool HasSuccessor(IEnumerable<Warrior> warriors, IEnumerable<WarriorArchetype> archetypes) =>
        warriors.Any(w => w.IsLeader && archetypes.FirstOrDefault(a => a.Id == w.WarriorArchetypeId)?.IsLeader != true);

    public List<RosterWarrior> Build(IEnumerable<Warrior> warriors) => warriors.Select(Build).ToList();

    public RosterWarrior Build(Warrior warrior)
    {
        // Un Franc-Tireur ou un Dramatis Persona a son école, pas celle de la bande qui l'engage.
        if (warrior.HiredSwordId is { } hiredSwordId)
        {
            var hiredSword = hiredSwords.FirstOrDefault(h => h.Id == hiredSwordId);
            return Create(warrior, hiredSword?.Name ?? "?", RulesWith(hiredSword?.SpecialRules), OwnSchool(hiredSword?.MagicSchool));
        }

        if (warrior.DramatisPersonaId is { } dramatisPersonaId)
        {
            var persona = dramatisPersonae.FirstOrDefault(p => p.Id == dramatisPersonaId);
            return Create(warrior, string.Empty, RulesWith(persona?.SpecialRules), OwnSchool(persona?.MagicSchool)) with { Persona = persona };
        }

        var archetype = warriorArchetypes.FirstOrDefault(a => a.Id == warrior.WarriorArchetypeId);
        var rules = RulesWith(archetype?.SpecialRules);
        // Successeur du chef : il porte la règle Chef même si son type ne l'a pas (Nécromancien). Pas pour un type de chef, dont la
        // règle peut remplacer Chef (Capitaine Reiklander : Discipline Militaire).
        if (warrior.IsLeader && archetype?.IsLeader != true && _leaderRule is not null && rules.All(r => r.Id != _leaderRule.Id))
            rules.Add(_leaderRule);
        var bandSchools = archetype?.IsSpellcaster == true || warrior.CastsAsSuccessor ? bandMagicSchools : [];
        var schools = bandSchools.Concat(_allMagicSchools.Where(s => s.Id == warrior.ExtraMagicSchoolId)).DistinctBy(s => s.Id).ToList();
        return Create(warrior, archetype?.Name ?? "?", rules, schools);
    }

    private List<SpecialRule> RulesWith(IEnumerable<SpecialRule>? ownRules) => bandSpecialRules.Concat(ownRules ?? []).DistinctBy(r => r.Id).ToList();

    private static IReadOnlyList<MagicSchool> OwnSchool(MagicSchool? school) => school is null ? [] : [school];

    /// <summary>La règle d'un objet porté ou d'une blessure (Folie : Stupidité, Frénésie) ne s'ajoute pas aux règles spéciales : elle
    /// se lit derrière la puce de l'objet ou de la blessure.</summary>
    private RosterWarrior Create(Warrior warrior, string roleName, List<SpecialRule> rules, IReadOnlyList<MagicSchool> schools) =>
        new(warrior, roleName, rules.Select(r => new SpecialRuleChip { Item = r, Name = r.Name }).ToList(), schools, HatredsOf(warrior, rules));

    /// <summary>Les Rancunes, puis une puce par cible des règles qui donnent la Haine (objets portés compris), puis des
    /// compétences.</summary>
    private List<WarriorHatredChip> HatredsOf(Warrior warrior, List<SpecialRule> rules)
    {
        var chips = warrior.Hatreds.Select(h => HatredChip(h.Name, h)).ToList();
        foreach (var rule in rules.Concat(warrior.Equipment.SelectMany(e => e.Item.SpecialRules)).DistinctBy(r => r.Id))
        {
            chips.AddRange(rule.HatredTargetWarbandArchetypeIds.Select(WarbandHatredChip));
            if (rule.HatredTargetsSpellcasters) chips.Add(HatredChip(loc["HatredTargetSpellcasters"]));
        }
        chips.AddRange(warrior.Skills.SelectMany(s => s.Item.HatredTargetWarbandArchetypeIds).Select(WarbandHatredChip));
        return chips;
    }

    private WarriorHatredChip WarbandHatredChip(int warbandArchetypeId) => HatredChip(warbandArchetypeNames.GetValueOrDefault(warbandArchetypeId, "?"));

    private WarriorHatredChip HatredChip(string target, WarriorHatred? grudge = null) =>
        new() { Item = grudge, Name = string.Format(loc["WarriorsHatredChipFormat"], target) };
}

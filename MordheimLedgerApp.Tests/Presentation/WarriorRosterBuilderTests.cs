using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Un guerrier enregistré, avec ce que le Codex dit de lui : nom du rôle, règles spéciales, écoles de magie, haines. La
/// bande a une règle et une école à elle ; son Capitaine mène, son Nécromancien lance des sorts.</summary>
[Collection(AppTextCollection.Name)]
public sealed class WarriorRosterBuilderTests : IDisposable
{
    private static readonly SpecialRule BandRule = new() { Id = 1, Name = "Crainte" };
    private static readonly SpecialRule Leader = new() { Id = 2, Name = "Chef", OfficialId = "rule.leader" };
    private static readonly SpecialRule Discipline = new() { Id = 3, Name = "Discipline militaire" };
    private static readonly SpecialRule BurnThem = new() { Id = 4, Name = "Au bûcher !", HatredTargetWarbandArchetypeIds = [51], HatredTargetsSpellcasters = true };
    private static readonly SpecialRule Parry = new() { Id = 5, Name = "Parade" };

    private static readonly MagicSchool Necromancy = new() { Id = 11, Name = "Nécromancie" };
    private static readonly MagicSchool LesserMagic = new() { Id = 12, Name = "Magie mineure" };

    private static readonly WarriorArchetype Captain = new() { Id = 21, Name = "Capitaine", IsHero = true, IsLeader = true, SpecialRules = [Discipline] };
    private static readonly WarriorArchetype Necromancer = new() { Id = 22, Name = "Nécromancien", IsHero = true, IsSpellcaster = true, SpecialRules = [BandRule, Parry] };
    private static readonly WarriorArchetype Youngblood = new() { Id = 23, Name = "Jeune loup", IsHero = true };

    private static readonly HiredSword Warlock = new() { Id = 31, Name = "Sorcier", SpecialRules = [BurnThem], MagicSchool = LesserMagic };
    private static readonly HiredSword Ogre = new() { Id = 32, Name = "Ogre" };
    private static readonly DramatisPersona Marianna = new() { Id = 41, Name = "Marianna", SpecialRules = [Parry], MagicSchool = Necromancy };

    private static readonly Dictionary<int, string> WarbandNames = new() { [51] = "Skavens", [52] = "Possédés" };

    private readonly string _previousLanguage = AppText.Instance.Language;

    public WarriorRosterBuilderTests() => AppText.Instance.Language = "fr";

    public void Dispose() => AppText.Instance.Language = _previousLanguage;

    private static RosterWarrior Build(Warrior warrior, SpecialRule? leaderRule = null, params WarriorArchetype[] archetypes) =>
        new WarriorRosterBuilder(AppText.Instance, archetypes.Length > 0 ? archetypes : [Captain, Necromancer, Youngblood], [Warlock, Ogre], [Marianna],
            [BandRule], [Necromancy], WarbandNames, [Necromancy, LesserMagic], leaderRule).Build(warrior);

    private static List<string> Rules(RosterWarrior warrior) => warrior.SpecialRules.Select(r => r.Name).ToList();

    private static List<string> Schools(RosterWarrior warrior) => warrior.MagicSchools.Select(s => s.Name).ToList();

    private static List<string> Hatreds(RosterWarrior warrior) => warrior.HatredChips.Select(h => h.Name).ToList();

    /// <summary>Une règle portée à la fois par la bande et par le type n'apparaît qu'une fois.</summary>
    [Fact]
    public void Build_WarbandWarrior_HasTheRulesOfTheBandAndOfItsType()
    {
        var warrior = new Warrior { Id = 7, WarriorArchetypeId = Necromancer.Id, IsHero = true };

        var built = Build(warrior);

        Assert.Same(warrior, built.Warrior);
        Assert.Equal("Nécromancien", built.RoleName);
        Assert.Equal(["Crainte", "Parade"], Rules(built));
        Assert.Equal(["Nécromancie"], Schools(built));
        Assert.Empty(built.HatredChips);
        Assert.Null(built.Persona);
    }

    [Fact]
    public void Build_DeletedType_IsAQuestionMark()
    {
        var built = Build(new Warrior { WarriorArchetypeId = 99 });

        Assert.Equal("?", built.RoleName);
        Assert.Equal(["Crainte"], Rules(built));
        Assert.Empty(built.MagicSchools);
    }

    // --- Règle Chef ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Build_Successor_CarriesTheLeaderRule() =>
        Assert.Equal(["Crainte", "Chef"], Rules(Build(new Warrior { WarriorArchetypeId = Youngblood.Id, IsLeader = true }, Leader)));

    /// <summary>La règle de son type (Discipline militaire) remplace celle du chef.</summary>
    [Fact]
    public void Build_LeaderByType_KeepsTheRuleOfItsType() =>
        Assert.Equal(["Crainte", "Discipline militaire"], Rules(Build(new Warrior { WarriorArchetypeId = Captain.Id, IsLeader = true }, Leader)));

    /// <summary>Sans règle Chef donnée par l'appelant, celle d'un type de la bande sert.</summary>
    [Fact]
    public void Build_Successor_TakesTheLeaderRuleFromATypeOfTheBand()
    {
        var matriarch = new WarriorArchetype { Id = 24, Name = "Matriarche", IsLeader = true, SpecialRules = [Leader] };

        Assert.Equal(["Crainte", "Chef"], Rules(Build(new Warrior { WarriorArchetypeId = Youngblood.Id, IsLeader = true }, null, matriarch, Youngblood)));
    }

    [Fact]
    public void Build_SuccessorWhoseTypeHasTheLeaderRule_CarriesItOnce()
    {
        var sister = new WarriorArchetype { Id = 25, Name = "Supérieure", SpecialRules = [Leader] };

        Assert.Equal(["Crainte", "Chef"], Rules(Build(new Warrior { WarriorArchetypeId = sister.Id, IsLeader = true }, Leader, sister)));
    }

    [Fact]
    public void HasSuccessor_OnlyForALeaderWhoseTypeDoesNotLead()
    {
        WarriorArchetype[] types = [Captain, Youngblood];

        Assert.True(WarriorRosterBuilder.HasSuccessor([new Warrior { WarriorArchetypeId = Youngblood.Id, IsLeader = true }], types));
        Assert.False(WarriorRosterBuilder.HasSuccessor([new Warrior { WarriorArchetypeId = Captain.Id, IsLeader = true }, new Warrior { WarriorArchetypeId = Youngblood.Id }], types));
    }

    // --- Écoles de magie -----------------------------------------------------------------------------------------------

    /// <summary>Le Grimoire apprend la Magie mineure à un guerrier qui n'est pas lanceur ; un lanceur l'ajoute à celle de la bande.</summary>
    [Fact]
    public void Build_SchoolLearntByTheWarrior_IsItsOwn()
    {
        Assert.Equal(["Magie mineure"], Schools(Build(new Warrior { WarriorArchetypeId = Youngblood.Id, ExtraMagicSchoolId = LesserMagic.Id })));
        Assert.Equal(["Nécromancie", "Magie mineure"], Schools(Build(new Warrior { WarriorArchetypeId = Necromancer.Id, ExtraMagicSchoolId = LesserMagic.Id })));
        Assert.Equal(["Nécromancie"], Schools(Build(new Warrior { WarriorArchetypeId = Necromancer.Id, ExtraMagicSchoolId = Necromancy.Id })));
    }

    [Fact]
    public void Build_SuccessorWhoCasts_HasTheSchoolsOfTheBand()
    {
        Assert.Equal(["Nécromancie"], Schools(Build(new Warrior { WarriorArchetypeId = Youngblood.Id, IsLeader = true, CastsAsSuccessor = true })));
        Assert.Empty(Schools(Build(new Warrior { WarriorArchetypeId = Youngblood.Id, IsLeader = true })));
    }

    // --- Francs-Tireurs et Dramatis Personae ---------------------------------------------------------------------------

    /// <summary>Un Franc-Tireur a son école, jamais celle de la bande qui l'engage.</summary>
    [Fact]
    public void Build_HiredSword_HasItsOwnRulesAndSchool()
    {
        var warlock = Build(new Warrior { HiredSwordId = Warlock.Id });

        Assert.Equal("Sorcier", warlock.RoleName);
        Assert.Equal(["Crainte", "Au bûcher !"], Rules(warlock));
        Assert.Equal(["Magie mineure"], Schools(warlock));
        Assert.Equal(["Haine : Skavens", "Haine : Jeteurs de sorts"], Hatreds(warlock));
        Assert.Null(warlock.Persona);
        Assert.Empty(Schools(Build(new Warrior { HiredSwordId = Ogre.Id })));
        Assert.Equal("?", Build(new Warrior { HiredSwordId = 99 }).RoleName);
    }

    /// <summary>Son nom est déjà celui du personnage : le rôle reste vide.</summary>
    [Fact]
    public void Build_DramatisPersona_HasNoRoleName()
    {
        var built = Build(new Warrior { Name = "Marianna", DramatisPersonaId = Marianna.Id });

        Assert.Equal(string.Empty, built.RoleName);
        Assert.Same(Marianna, built.Persona);
        Assert.Equal(["Crainte", "Parade"], Rules(built));
        Assert.Equal(["Nécromancie"], Schools(built));

        var deleted = Build(new Warrior { DramatisPersonaId = 99 });
        Assert.Equal((string.Empty, null), (deleted.RoleName, deleted.Persona));
        Assert.Empty(deleted.MagicSchools);
    }

    // --- Haines --------------------------------------------------------------------------------------------------------

    /// <summary>Rancunes, règles du type ou de l'équipement, puis compétences ; la règle d'un objet ne s'ajoute pas aux règles
    /// spéciales.</summary>
    [Fact]
    public void Build_HatredsOfEverySource_InOrder()
    {
        var grudge = new WarriorHatred { Id = 1, Name = "Régiment de von Kessler" };
        var hammer = new EquipmentItem { Id = 61, Name = "Marteau des sorcières", SpecialRules = [BurnThem] };
        var fury = new Skill { Id = 71, Name = "Juste fureur", HatredTargetWarbandArchetypeIds = [52, 98] };
        var warrior = new Warrior
        {
            WarriorArchetypeId = Youngblood.Id,
            Hatreds = [grudge],
            Equipment = [new WarriorEquipment { Id = 1, Item = hammer }],
            Skills = [new WarriorSkill { Id = 1, Item = fury }],
        };

        var built = Build(warrior);

        Assert.Equal(["Haine : Régiment de von Kessler", "Haine : Skavens", "Haine : Jeteurs de sorts", "Haine : Possédés", "Haine : ?"], Hatreds(built));
        Assert.Equal(["Crainte"], Rules(built));
    }

    [Fact]
    public void Build_Warriors_KeepsTheirOrder() =>
        Assert.Equal(["Jeune loup", "Capitaine"], new WarriorRosterBuilder(AppText.Instance, [Captain, Youngblood], [], [], [], [], WarbandNames)
            .Build([new Warrior { WarriorArchetypeId = Youngblood.Id }, new Warrior { WarriorArchetypeId = Captain.Id }]).Select(w => w.RoleName));
}

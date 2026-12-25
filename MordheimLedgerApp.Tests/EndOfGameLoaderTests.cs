using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Tests.Presentation;

namespace MordheimLedgerApp.Tests;

/// <summary>Chargement de la Fin de partie sur une base temporaire : la bande enregistrée, et le Codex réparti par groupe
/// d'étapes.</summary>
[Collection(AppTextCollection.Name)]
public class EndOfGameLoaderTests(SeededDatabaseFixture fixture) : IClassFixture<SeededDatabaseFixture>
{
    private const string Language = "en";

    private readonly EndOfGameLoader _loader = new(fixture.Warbands, fixture.Library, AppText.Instance);

    private async Task<Warband> CreateSampleAsync() =>
        (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors", "Marksmen"]))!;

    private async Task<Warband> CreateAsync(string warbandOfficialId)
    {
        var archetype = (await fixture.Library.GetWarbandArchetypesAsync(Language)).Single(a => a.OfficialId == warbandOfficialId);
        return await fixture.Warbands.CreateWarbandAsync("Test", archetype);
    }

    private async Task<EndOfGameData> LoadAsync(Warband warband) => (await _loader.LoadAsync(warband.Id, Language))!;

    [Fact]
    public async Task Load_DeletedWarband_IsNull() => Assert.Null(await _loader.LoadAsync(987654, Language));

    [Fact]
    public async Task Load_SampleWarband_ResolvesItsWarriorsAndOpening()
    {
        var warband = await CreateSampleAsync();
        await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, (await fixture.Library.GetEquipmentItemsAsync(Language)).Single(i => i.OfficialId == "equipment.axe"), quantity: 2);

        var data = await LoadAsync(warband);

        Assert.Equal((warband.Id, "The Bleeding Roses"), (data.Warband.Id, data.Warband.Name));
        Assert.Equal([("Gunther Hassel", "Mercenary Captain"), ("Klaus", "Youngblood"), ("Marksmen", "Marksman"), ("Ulrike Brandt", "Champion"), ("Warriors", "Warrior")],
            data.Warriors.Select(w => (w.Warrior.Name, w.RoleName)).Order());
        Assert.Equal((warband.Id, warband.Treasury, 5), (data.Opening.WarbandId, data.Opening.Treasury, data.Opening.Warriors.Count));
        Assert.Equal(("Axe", 2), (data.Opening.Reserve.Single().Item.Name, data.Opening.Reserve.Single().Quantity));
    }

    [Fact]
    public async Task Load_SampleWarband_GivesEachGroupItsCatalog()
    {
        var warband = await CreateSampleAsync();

        var data = await LoadAsync(warband);

        Assert.Equal("warband.reiklanders", data.Exploration.WarbandArchetypeOfficialId);
        Assert.Equal("Sword", data.Exploration.EquipmentItemsByOfficialId["equipment.sword"].Name);
        Assert.Equal("Leader", data.Exploration.SpecialRulesByOfficialId["rule.leader"].Name);
        Assert.Equal("Champion", data.Exploration.WarriorArchetypesByOfficialId["warrior.reiklanders.champion"].Name);
        Assert.DoesNotContain("warrior.undead.zombie", data.Exploration.WarriorArchetypesByOfficialId.Keys);
        Assert.Equal("Skaven of Clan Eshin", data.Exploration.WarbandArchetypeNamesByOfficialId["warband.skaven-of-clan-eshin"]);
        Assert.NotEmpty(data.Exploration.Results);

        Assert.Equal("warband.reiklanders", data.Recruitment.WarbandArchetype.OfficialId);
        Assert.Equal(["Champion", "Marksman", "Mercenary Captain", "Swordsman", "Warrior", "Youngblood"], data.Recruitment.WarriorArchetypes.Select(a => a.Name).Order());

        Assert.Equal((false, false, null), (data.Injuries.IsUndeadWarband, data.Injuries.IsPossessedWarband, data.Injuries.ZombieArchetype));
        Assert.NotEmpty(data.Injuries.Injuries);
        Assert.Contains("Reiklander Mercenaries", (await data.Injuries.WarbandArchetypesIn("en")).Select(a => a.Name));

        var fistful = (await fixture.Library.GetSpecialRulesAsync(Language)).Single(r => r.Name == "A Fistful of Crowns");
        Assert.Equal(fistful.Id, data.Mercenaries.FistfulOfCrownsRuleId);
        Assert.Contains("Ogre Bodyguard", data.Mercenaries.HiredSwords.Select(h => h.Name));
        Assert.Contains("Johann the Knife", data.Mercenaries.DramatisPersonae.Select(p => p.Name));

        Assert.Equal((warband.WarbandArchetypeId, 0), (data.Trading.WarbandArchetypeId, data.Trading.CooldownPersonaIds.Count));
        Assert.Empty(data.Result.GameItemUses);
        var haggle = (await fixture.Library.GetSkillsAsync(Language)).Single(s => s.OfficialId == "skill.academic.haggle");
        Assert.Equal(haggle.Id, data.SkillIdsByOfficialId["skill.academic.haggle"]);
    }

    /// <summary>L'Ombre cramoisie que Klaus a prise au début de la partie ; hors partie, les objets notés ne se consomment pas.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Load_ItemsTakenForTheGame_OnlyWhileItIsPlayed(bool gameInProgress)
    {
        var warband = await CreateSampleAsync();
        warband.GameInProgress = gameInProgress;
        await fixture.Warbands.SaveWarbandAsync(warband);
        var klaus = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.Name == "Klaus");
        var shade = (await fixture.Library.GetEquipmentItemsAsync(Language)).Single(i => i.OfficialId == "equipment.crimson-shade");
        await fixture.Warbands.ReplaceGameItemUsesAsync(warband.Id, [new GameItemUse { WarbandId = warband.Id, WarriorId = klaus.Id, EquipmentItemId = shade.Id }]);

        var data = await LoadAsync(warband);

        (int?, int)[] expected = gameInProgress ? [(klaus.Id, shade.Id)] : [];
        Assert.Equal(expected, data.Result.GameItemUses.Select(u => ((int?)u.WarriorId, u.EquipmentItemId)));
    }

    /// <summary>Aenur vient de repartir : la bande ne peut pas le rechercher tout de suite.</summary>
    [Fact]
    public async Task Load_PersonaOnCooldown_IsGivenToTheRareItemSearch()
    {
        var warband = await CreateSampleAsync();
        var aenur = (await fixture.Library.GetDramatisPersonaeAsync(Language)).Single(p => p.OfficialId == "persona.aenur-the-sword-of-twilight");
        await fixture.Warbands.AddDramatisPersonaCooldownAsync(warband.Id, aenur.Id);

        var data = await LoadAsync(warband);

        Assert.Equal([aenur.Id], data.Trading.CooldownPersonaIds);
    }

    /// <summary>L'adversaire de Vendu aux Fosses et son équipement de départ.</summary>
    [Fact]
    public async Task Load_PitFighter_WithHisStartingEquipment()
    {
        var data = await LoadAsync(await CreateSampleAsync());

        Assert.Equal("Pit Fighter", data.PitFighterProfile!.Name);
        Assert.Equal(["Helmet", "Morning star", "Spiked gauntlet"], data.PitFighterEquipment.Select(e => e.Name).Order());
    }

    /// <summary>Un personnage qui porte deux fois le même objet a une seule puce, « x2 ».</summary>
    [Fact]
    public async Task Load_PersonaStartingEquipment_GroupsDuplicates()
    {
        var data = await LoadAsync(await CreateSampleAsync());

        var bertha = data.Mercenaries.DramatisPersonae.Single(p => p.OfficialId == "persona.bertha-bestraufrung-high-matriarch-of-the-sisterhood");
        Assert.Contains("Sigmarite Warhammer x2", data.Mercenaries.DramatisPersonaStartingEquipment[bertha.Id].Select(c => c.Name));
    }

    [Fact]
    public async Task Load_Undead_KnowTheZombie()
    {
        var data = await LoadAsync(await CreateAsync("warband.undead"));

        Assert.Equal((true, false, "warrior.undead.zombie"), (data.Injuries.IsUndeadWarband, data.Injuries.IsPossessedWarband, data.Injuries.ZombieArchetype!.OfficialId));
    }

    [Fact]
    public async Task Load_CultOfThePossessed_MaySacrifice()
    {
        var data = await LoadAsync(await CreateAsync("warband.cult-of-the-possessed"));

        Assert.Equal((false, true), (data.Injuries.IsUndeadWarband, data.Injuries.IsPossessedWarband));
    }

    /// <summary>Le Zombie offert à une bande qui n'est pas Morts-Vivants se cherche dans tout le Codex.</summary>
    [Fact]
    public async Task FindWarriorArchetype_OfAnotherWarband()
    {
        var data = await LoadAsync(await CreateSampleAsync());

        Assert.Equal("Zombie", (await data.Exploration.FindWarriorArchetypeAsync("warrior.undead.zombie", "en"))!.Name);
        Assert.Null(await data.Exploration.FindWarriorArchetypeAsync("warrior.unknown", "en"));
    }

    /// <summary>Le Grimoire lit ses sorts dans la langue du moment, pas dans celle de l'ouverture.</summary>
    [Fact]
    public async Task Load_SpellsAndSchools_AreReadInTheCurrentLanguage()
    {
        var data = await LoadAsync(await CreateSampleAsync());

        var previousLanguage = AppText.Instance.Language;
        try
        {
            AppText.Instance.Language = "fr";
            Assert.Contains("Magie Mineure", (await data.Trading.GetMagicSchoolsAsync()).Select(s => s.Name));
            Assert.Contains("Feux d'U'Zhul", (await data.Trading.GetSpellsAsync()).Select(s => s.Name));
        }
        finally
        {
            AppText.Instance.Language = previousLanguage;
        }
    }

    // --- Entrées personnalisées, sans id officiel --------------------------------------------------------------------

    private async Task<Warband> CreateCustomAsync()
    {
        var library = fixture.Library;
        var archetype = new WarbandArchetype { Name = "Corsairs", StartingTreasury = 500 };
        await library.SaveWarbandArchetypeAsync(archetype, Language);
        var list = new EquipmentList { WarbandArchetypeId = archetype.Id, Name = "Corsair list" };
        await library.SaveEquipmentListAsync(list, Language);
        await library.SaveWarriorArchetypeAsync(new WarriorArchetype { WarbandArchetypeId = archetype.Id, Name = "Bosun", IsHero = true, EquipmentListId = list.Id }, Language);
        var bosun = (await library.GetWarriorArchetypesAsync(archetype.Id, Language)).Single();
        var warband = await fixture.Warbands.CreateWarbandAsync("The Black Tide", archetype);
        await fixture.Warbands.RecruitWarriorAsync(warband.Id, bosun, "Rolf");
        return warband;
    }

    /// <summary>Une bande personnalisée n'a ni id officiel, ni type désigné par les tables du livre ; ses guerriers se jouent
    /// quand même.</summary>
    [Fact]
    public async Task Load_CustomWarband_HasNoOfficialIds()
    {
        var data = await LoadAsync(await CreateCustomAsync());

        Assert.Equal([("Rolf", "Bosun")], data.Warriors.Select(w => (w.Warrior.Name, w.RoleName)));
        Assert.Equal((string.Empty, 0), (data.Exploration.WarbandArchetypeOfficialId, data.Exploration.WarriorArchetypesByOfficialId.Count));
        Assert.DoesNotContain("Corsairs", data.Exploration.WarbandArchetypeNamesByOfficialId.Values);
        Assert.Equal(["Bosun"], data.Recruitment.WarriorArchetypes.Select(a => a.Name));
        Assert.Equal((false, false), (data.Injuries.IsUndeadWarband, data.Injuries.IsPossessedWarband));
    }

    /// <summary>La liste d'équipement d'un type personnalisé compte comme celle d'un type officiel.</summary>
    [Fact]
    public async Task Load_CustomWarriorType_KeepsItsEquipmentList()
    {
        var warband = await CreateCustomAsync();
        var data = await LoadAsync(warband);

        var list = (await fixture.Library.GetEquipmentListsAsync(warband.WarbandArchetypeId, Language)).Single();
        Assert.Equal([(int?)list.Id], data.Trading.EquipmentListIdsByArchetypeId.Values);
    }
}

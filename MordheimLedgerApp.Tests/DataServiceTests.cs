using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;

namespace MordheimLedgerApp.Tests;

/// <summary>Exercises LibraryService against a real (temp-file) SQLite database - read-only, so every
/// test shares one seeded database via SeededDatabaseFixture instead of re-seeding per test. Tests that
/// mutate warband/catalog state live in WarbandMutationTests, each with its own fresh database.</summary>
public class DataServiceTests : IClassFixture<SeededDatabaseFixture>
{
    private readonly ILibraryService _library;
    private readonly AppDatabase _db;

    public DataServiceTests(SeededDatabaseFixture fixture)
    {
        _library = fixture.Library;
        _db = fixture.Db;
    }

    /// <summary>Le seed note l'empreinte du contenu embarqué - c'est ce que la synchro au lancement compare.</summary>
    [Fact]
    public async Task Seed_RecordsContentFingerprint()
    {
        var fingerprint = await _db.GetContentFingerprintAsync();
        Assert.Equal(SeedContent.Fingerprint, fingerprint);
        Assert.True(await _db.IsOfficialContentUpToDateAsync());
        Assert.Equal(64, fingerprint!.Length);
    }

    /// <summary>The seed covers several warbands (see AppDatabase.SeedWarbandFromJsonAsync) - tests
    /// needing "the" seeded archetype specifically target Reiklander by name rather than assuming
    /// there's only one.</summary>
    private async Task<WarbandArchetype> GetReiklandersAsync(string languageCode = "en") =>
        (await _library.GetWarbandArchetypesAsync(languageCode)).Single(a => a.Name is "Reiklander Mercenaries" or "Mercenaires Reiklander");

    [Fact]
    public async Task Database_SeedsReiklanderMercenariesOnFirstLaunch()
    {
        var reiklanders = await GetReiklandersAsync();
        Assert.Equal("Reiklander Mercenaries", reiklanders.Name);
        Assert.Equal(ContentSource.Official, reiklanders.Source);

        // Captain/Champion/Youngblood/Warrior/Marksman/Swordsman - see Reiklanders.json.
        var warriorArchetypes = await _library.GetWarriorArchetypesAsync(reiklanders.Id, "en");
        Assert.Equal(6, warriorArchetypes.Count);

        var equipment = await _library.GetEquipmentItemsAsync("en");
        Assert.NotEmpty(equipment);
    }

    [Fact]
    public async Task Database_SeedsReiklanderMercenaries_InFrenchToo()
    {
        var reiklanders = await GetReiklandersAsync("fr");
        Assert.Equal("Mercenaires Reiklander", reiklanders.Name);
    }

    /// <summary>WarriorArchetype.MustStartWithMutation : seul le Mutant "must start the game with one or more
    /// mutations" - le Possédé, lui aussi acheteur de mutations, n'y est pas tenu.</summary>
    [Fact]
    public async Task CultOfThePossessed_OnlyMutantMustStartWithMutation()
    {
        var cult = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Cult of the Possessed");
        var warriors = await _library.GetWarriorArchetypesAsync(cult.Id, "en");

        var mandatory = warriors.Where(w => w.MustStartWithMutation).Select(w => w.Name).ToList();
        Assert.Equal(["Mutant"], mandatory);
        Assert.Contains(warriors, w => w.CanBuyMutations && !w.MustStartWithMutation);
    }

    [Fact]
    public async Task Database_SeedsFifteenWarbandsTotal()
    {
        var archetypes = await _library.GetWarbandArchetypesAsync("en");
        Assert.Equal(15, archetypes.Count);
        Assert.Contains(archetypes, a => a.Name == "Undead");
        Assert.Contains(archetypes, a => a.Name == "Dwarf Treasure Hunters");
        Assert.Contains(archetypes, a => a.Name == "Averlander Mercenaries");
        Assert.Contains(archetypes, a => a.Name == "Ostlander Mercenaries");
        Assert.Contains(archetypes, a => a.Name == "Reiklander Mercenaries");
        Assert.Contains(archetypes, a => a.Name == "Middenheim Mercenaries");
        Assert.Contains(archetypes, a => a.Name == "Marienburg Mercenaries");
        Assert.Contains(archetypes, a => a.Name == "Carnival of Chaos");
        Assert.Contains(archetypes, a => a.Name == "Cult of the Possessed");
        Assert.Contains(archetypes, a => a.Name == "Orc Mob");
        Assert.Contains(archetypes, a => a.Name == "Beastmen Raiders");
        Assert.Contains(archetypes, a => a.Name == "Witch Hunters");
        Assert.Contains(archetypes, a => a.Name == "Skaven of Clan Eshin");
        Assert.Contains(archetypes, a => a.Name == "The Sisters of Sigmar");
        Assert.Contains(archetypes, a => a.Name == "Kislevites");

        var spells = await _library.GetSpellsAsync("en");
        Assert.Equal(48, spells.Count);
        Assert.Equal(6, spells.Count(s => s.MagicSchool?.Name == "Necromancy"));
        Assert.Equal(6, spells.Count(s => s.MagicSchool?.Name == "Prayers of Taal"));
        Assert.Equal(6, spells.Count(s => s.MagicSchool?.Name == "Nurgle Rituals"));
        Assert.Equal(6, spells.Count(s => s.MagicSchool?.Name == "Chaos Rituals"));
        Assert.Equal(6, spells.Count(s => s.MagicSchool?.Name == "Waaagh! Magic"));
        Assert.Equal(6, spells.Count(s => s.MagicSchool?.Name == "Prayers of Sigmar"));
        Assert.Equal(6, spells.Count(s => s.MagicSchool?.Name == "Magic of the Horned Rat"));
        Assert.Equal(6, spells.Count(s => s.MagicSchool?.Name == "Lesser Magic"));

        var necromancer = (await _library.GetWarriorArchetypesAsync(
            archetypes.Single(a => a.Name == "Undead").Id, "en")).Single(w => w.Name == "Necromancer");
        Assert.True(necromancer.IsSpellcaster);

        var undead = archetypes.Single(a => a.Name == "Undead");
        Assert.Contains(undead.MagicSchools, s => s.Name == "Necromancy");

        var dwarfAxe = (await _library.GetEquipmentItemsAsync("en")).Single(e => e.Name == "Dwarf axe");
        Assert.Single(dwarfAxe.RestrictedToWarbandArchetypeIds);
    }

    /// <summary>The 5 common seed files (SpecialRules/Equipment/Mutations/Skills/MagicSchools.json,
    /// seeded first in AppDatabase.SeedOfficialContentAsync) replace what used to be duplicated across
    /// warband files. This locks in the 3 real name/cost collisions that consolidation fixed (Short Bow,
    /// Flail, Holy Tome each existed 2-3× at different prices before) and the Skills catalog, which
    /// wasn't seeded at all before this.</summary>
    [Fact]
    public async Task CommonCatalogs_DedupCollisions_AndSeedSkills()
    {
        var equipment = await _library.GetEquipmentItemsAsync("en");
        Assert.Equal(5, Assert.Single(equipment, e => e.Name == "Short Bow").Cost);
        Assert.Equal(15, Assert.Single(equipment, e => e.Name == "Flail").Cost);
        Assert.Equal(100, Assert.Single(equipment, e => e.Name == "Holy Tome").Cost);

        var mutations = await _library.GetMutationsAsync("en");
        Assert.Contains(mutations, m => m.Name == "Hideous" && m.Description!.Contains("causes Fear"));

        var skills = await _library.GetSkillsAsync("en");
        Assert.True(skills.Count > 30, $"Expected the core rulebook skill lists (~34 entries), got {skills.Count}");
        var coreSkills = skills.Where(s => s.Category != SkillCategory.Special).ToList();
        Assert.True(coreSkills.Count > 30, $"Expected the core rulebook skill lists (~34 entries), got {coreSkills.Count}");
        Assert.All(coreSkills, s => Assert.Empty(s.RestrictedToWarbandArchetypeIds));
        foreach (var category in new[] { SkillCategory.Combat, SkillCategory.Shooting, SkillCategory.Academic, SkillCategory.Strength, SkillCategory.Speed })
            Assert.Contains(skills, s => s.Category == category);

        // Special = each warband's own special-skill table (e.g. Orc Mob's Waaagh!/'Ard 'Ead/...),
        // seed-only via WarbandSeedData.Skills - always warband-restricted, some further restricted to
        // a specific WarriorArchetype (e.g. Orc Boss's "Da Cunnin' Plan").
        var specialSkills = skills.Where(s => s.Category == SkillCategory.Special).ToList();
        Assert.NotEmpty(specialSkills);
        Assert.All(specialSkills, s => Assert.Single(s.RestrictedToWarbandArchetypeIds));
        Assert.Single(specialSkills, s => s.Name == "Da Cunnin' Plan" && s.RestrictedToWarriorArchetypeIds.Count == 1);
    }

    /// <summary>HiredSwords.json seeds the "Pit Fighter" - never actually recruited into a Warband by
    /// this code (see Models.Library.HiredSword), only a static catalogue entry used for the "Vendu aux
    /// Fosses" mini-fight comparison. Locks in its profile, its 3 fixed starting-equipment items resolved
    /// against the common Equipment.json catalogue, and its "every warband except Undead and Skaven"
    /// restriction (13 of the 15 seeded warbands).</summary>
    [Fact]
    public async Task HiredSwords_SeedPitFighterFromRulebook()
    {
        var hiredSwords = await _library.GetHiredSwordsAsync("en");
        var pitFighter = Assert.Single(hiredSwords, h => h.Name == "Pit Fighter");
        Assert.Equal(ContentSource.Official, pitFighter.Source);
        Assert.Equal(30, pitFighter.HireCost);
        Assert.Equal(15, pitFighter.Upkeep);
        Assert.Equal(22, pitFighter.BaseRating);
        Assert.Equal(4, pitFighter.Movement);
        Assert.Equal(4, pitFighter.WeaponSkill);
        Assert.Equal(3, pitFighter.BallisticSkill);
        Assert.Equal(4, pitFighter.Strength);
        Assert.Equal(4, pitFighter.Toughness);
        Assert.Equal(1, pitFighter.Wounds);
        Assert.Equal(4, pitFighter.Initiative);
        Assert.Equal(2, pitFighter.Attacks);
        Assert.Equal(7, pitFighter.Leadership);
        Assert.Equal([SkillCategory.Combat, SkillCategory.Speed, SkillCategory.Strength], pitFighter.AllowedSkillCategories);

        var equipment = await _library.GetEquipmentItemsAsync("en");
        var startingEquipmentNames = equipment.Where(e => pitFighter.StartingEquipmentIds.Contains(e.Id)).Select(e => e.Name).ToList();
        Assert.Equal(3, startingEquipmentNames.Count);
        Assert.Contains("Morning star", startingEquipmentNames);
        Assert.Contains("Helmet", startingEquipmentNames);
        Assert.Contains("Spiked gauntlet", startingEquipmentNames);

        var warbands = await _library.GetWarbandArchetypesAsync("en");
        Assert.Equal(13, pitFighter.RestrictedToWarbandArchetypeIds.Count);
        Assert.DoesNotContain(warbands.Single(w => w.Name == "Undead").Id, pitFighter.RestrictedToWarbandArchetypeIds);
        Assert.DoesNotContain(warbands.Single(w => w.Name == "Skaven of Clan Eshin").Id, pitFighter.RestrictedToWarbandArchetypeIds);
    }

    /// <summary>Équipement au choix du livre : l'Ogre a son Armure légère en fixe puis deux Gourdins/Épées/Haches mélangés
    /// ou une Arme à deux mains (les deux Gourdins en premier, l'équipement qu'il avait avant les lots) ; le Tueur de
    /// Trolls n'a rien de fixe, deux Haches ou une Arme à deux mains.</summary>
    [Fact]
    public async Task HiredSwords_SeedStartingEquipmentChoices_ForOgreAndTrollSlayer()
    {
        var hiredSwords = await _library.GetHiredSwordsAsync("en");
        var officialIdById = (await _library.GetEquipmentItemsAsync("en")).ToDictionary(e => e.Id, e => e.OfficialId);
        List<string?> Officials(IEnumerable<int> ids) => ids.Select(id => officialIdById[id]).ToList();

        var ogre = Assert.Single(hiredSwords, h => h.OfficialId == "hiredsword.ogre-bodyguard");
        Assert.Equal(["equipment.light-armour"], Officials(ogre.StartingEquipmentIds));
        Assert.Equal(
        [
            ["equipment.club", "equipment.club"],
            ["equipment.sword", "equipment.sword"],
            ["equipment.axe", "equipment.axe"],
            ["equipment.sword", "equipment.axe"],
            ["equipment.sword", "equipment.club"],
            ["equipment.axe", "equipment.club"],
            ["equipment.double-handed-weapon"],
        ], ogre.StartingEquipmentChoices.Select(Officials).ToList());

        var slayer = Assert.Single(hiredSwords, h => h.OfficialId == "hiredsword.dwarf-troll-slayer");
        Assert.Empty(slayer.StartingEquipmentIds);
        Assert.Equal([["equipment.axe", "equipment.axe"], ["equipment.double-handed-weapon"]],
            slayer.StartingEquipmentChoices.Select(Officials).ToList());
    }

    /// <summary>"Pit Fighter" is the rulebook's English name for the Hired Sword type ("Franc-Tireur" in
    /// French is the CATEGORY name, not this specific archetype) - its own French name is "Gladiateur".</summary>
    [Fact]
    public async Task HiredSwords_SeedPitFighter_InFrenchToo()
    {
        var hiredSwords = await _library.GetHiredSwordsAsync("fr");
        Assert.Single(hiredSwords, h => h.Name == "Gladiateur");
    }

    /// <summary>The full Grade 1A Hired Sword roster (13 entries) - locks in the count and a few of the
    /// trickier cases: a rule reused from the shared catalog by exact English name (Ogre Bodyguard's
    /// "Causes Fear"/"Large Target", Warlock's "Wizard") vs. a rule genuinely new to this pass (Troll
    /// Slayer's "Deathwish"/"Hard to Kill"/"Hard Head"), and the "Expert Rider" name collision between
    /// Highwayman/Roadwarden resolved by disambiguating suffix (two distinct SpecialRule rows, not one
    /// shared by mistake).</summary>
    [Fact]
    public async Task HiredSwords_SeedFullGrade1ARoster()
    {
        var hiredSwords = await _library.GetHiredSwordsAsync("en");
        Assert.Equal(13, hiredSwords.Count);

        var ogre = Assert.Single(hiredSwords, h => h.Name == "Ogre Bodyguard");
        Assert.Equal(new[] { "Causes Fear", "Large Target" }, ogre.SpecialRules.Select(r => r.Name).OrderBy(n => n));

        var warlock = Assert.Single(hiredSwords, h => h.Name == "Warlock");
        Assert.Single(warlock.SpecialRules, r => r.Name == "Wizard");

        // "Death Wish"/"Hard Headed" - aligned to DwarfTreasureHunters.json's own wording (2026-08-28
        // dedup pass) so find-or-create merges this Hired Sword's rows with the warband archetype's
        // instead of creating near-duplicate SpecialRule catalog entries with flavor-text-only
        // differences (was "Deathwish"/"Hard Head" here, a naming mismatch, not two real rules).
        var trollSlayer = Assert.Single(hiredSwords, h => h.Name == "Dwarf Troll Slayer");
        Assert.Equal(new[] { "Death Wish", "Hard Headed", "Hard to Kill" }, trollSlayer.SpecialRules.Select(r => r.Name).OrderBy(n => n));

        var highwayman = Assert.Single(hiredSwords, h => h.Name == "Highwayman");
        var roadwarden = Assert.Single(hiredSwords, h => h.Name == "Roadwarden");
        var highwaymanRider = Assert.Single(highwayman.SpecialRules, r => r.Name.StartsWith("Expert Rider"));
        var roadwardenRider = Assert.Single(roadwarden.SpecialRules, r => r.Name.StartsWith("Expert Rider"));
        Assert.NotEqual(highwaymanRider.Id, roadwardenRider.Id);
        Assert.NotEqual(highwaymanRider.Description, roadwardenRider.Description);

        // "Wizard" was already seeded by the common SpellCaster convention before HiredSwords.json runs -
        // confirms the stub reuse actually found the existing row instead of creating a duplicate.
        var allWizardRules = (await _library.GetSpecialRulesAsync("en")).Where(r => r.Name == "Wizard").ToList();
        Assert.Single(allWizardRules);
    }

    /// <summary>DramatisPersonae.json (Grade 1A, catalog-only pass - see Models.Library.DramatisPersona)
    /// - locks in the count, the varied hire-fee shapes (Gold/None/Wyrdstone/Pair), a Wanderer flag, a
    /// single-warband restriction (Veskit: Skaven only), a reused common SpecialRule (Marianna's "Causes
    /// Fear"/"Immune to Poison"/"Immune to Psychology"), and a shared MagicSchool stub resolving to the
    /// same catalog row Nicodemus/Bertha both reference ("Lesser Magic"/"Prayers of Sigmar").</summary>
    [Fact]
    public async Task DramatisPersonae_SeedFullGrade1ARoster()
    {
        var personae = await _library.GetDramatisPersonaeAsync("en");
        Assert.Equal(8, personae.Count);

        var aenur = Assert.Single(personae, p => p.Name.StartsWith("Aenur"));
        Assert.Equal(ContentSource.Official, aenur.Source);
        Assert.Equal(DramatisPersonaHireFeeKind.Gold, aenur.FeeKind);
        Assert.Equal(150, aenur.HireCost);
        Assert.Null(aenur.Upkeep);
        Assert.Equal(100, aenur.RatingBonus);
        Assert.True(aenur.IsWanderer);
        Assert.True(aenur.RequiresCooldownBeforeResearch); // "can't be sought again until the warband has fought at least one battle without them"
        Assert.Single(aenur.SpecialRules, r => r.Name == "Invincible Swordsman");
        Assert.Equal(7, aenur.Skills.Count);
        Assert.Contains(aenur.Skills, s => s.Name == "Expert Swordsman");

        var equipment = await _library.GetEquipmentItemsAsync("en");
        var aenurEquipmentNames = equipment.Where(e => aenur.StartingEquipmentIds.Contains(e.Id)).Select(e => e.Name).ToList();
        Assert.Equal(new[] { "Elven Cloak", "Ienh-Khain", "Ithilmar Armour" }, aenurEquipmentNames.OrderBy(n => n));

        // Ienh-Khain/Wizard's Staff (Nicodemus)/Eshin Fighting Claws (Veskit)/The Noctu - unique to one
        // Dramatis Persona each, never purchasable at the Trading Post regardless of Category (see
        // EquipmentItem.IsUniqueArtefact, distinct from EquipmentCategory.MagicalArtefact which is
        // reserved for the rulebook's own 6 canonical Magical Artefacts).
        var ienhKhain = equipment.Single(e => e.Name == "Ienh-Khain");
        Assert.True(ienhKhain.IsUniqueArtefact);
        Assert.Equal(0, ienhKhain.Cost);
        Assert.Contains(ienhKhain.SpecialRules, r => r.Name == "Parry (Sword)");

        // "Parry (Sword)" is the same shared SpecialRule every other Sword/Scimitar already carries
        // (find-or-create by name) - confirms Ienh-Khain's stub found the existing row.
        var allParrySwordRules = (await _library.GetSpecialRulesAsync("en")).Where(r => r.Name == "Parry (Sword)").ToList();
        Assert.Single(allParrySwordRules);

        var warbands = await _library.GetWarbandArchetypesAsync("en");
        Assert.Equal(12, aenur.RestrictedToWarbandArchetypeIds.Count);
        Assert.DoesNotContain(warbands.Single(w => w.Name == "Undead").Id, aenur.RestrictedToWarbandArchetypeIds);
        Assert.DoesNotContain(warbands.Single(w => w.Name == "Skaven of Clan Eshin").Id, aenur.RestrictedToWarbandArchetypeIds);
        Assert.DoesNotContain(warbands.Single(w => w.Name == "Cult of the Possessed").Id, aenur.RestrictedToWarbandArchetypeIds);

        var bertha = Assert.Single(personae, p => p.Name.StartsWith("Bertha"));
        Assert.Equal(DramatisPersonaHireFeeKind.None, bertha.FeeKind);
        Assert.Null(bertha.HireCost);
        Assert.Single(bertha.RestrictedToWarbandArchetypeIds, warbands.Single(w => w.Name == "The Sisters of Sigmar").Id);
        Assert.Equal("Prayers of Sigmar", bertha.MagicSchool?.Name);
        Assert.True(bertha.RequiresRatingDisadvantage);
        Assert.True(bertha.IsWanderer); // "A request for Bertha... must be made for each battle" - same one-battle-only shape.
        Assert.False(bertha.RequiresCooldownBeforeResearch); // no such delay for her, unlike Aenur/Ulli & Marquand - can be re-sought the very next battle.

        var nicodemus = Assert.Single(personae, p => p.Name.StartsWith("Nicodemus"));
        Assert.Equal(DramatisPersonaHireFeeKind.Wyrdstone, nicodemus.FeeKind);
        Assert.Null(nicodemus.HireCost);
        Assert.Equal("Lesser Magic", nicodemus.MagicSchool?.Name);

        // Wizard's Staff (Nicodemus) - "les regle special des massue/rondache/2 mains" (2026-09-01, user
        // request): reuses the SAME shared rules Club ("Concussion") and Buckler ("Parry (Buckler)")
        // actually carry, rather than only describing the combo in the custom "Two-Handed Grip" rule's
        // free text - find-or-create confirms these are the real shared rows, not near-duplicates.
        var nicodemusStaff = (await _library.GetEquipmentItemsAsync("en")).Single(e => e.Name == "Wizard's Staff (Nicodemus)");
        Assert.Equal(new[] { "Concussion", "Parry (Buckler)", "Two-Handed Grip" },
            nicodemusStaff.SpecialRules.Select(r => r.Name).OrderBy(n => n));
        var allConcussionRules = (await _library.GetSpecialRulesAsync("en")).Where(r => r.Name == "Concussion").ToList();
        Assert.Single(allConcussionRules);

        // Johann's alternative payment item (2026-09-01, "on va construire un vrai truc") - the same
        // real Equipment.json catalog row (DrugsAndPoisons, common pool) Trading Post already sells,
        // resolved through DramatisPersona.AlternativePaymentItemId/AlternativePaymentItem exactly like
        // MagicSchoolId/MagicSchool.
        var johann = Assert.Single(personae, p => p.Name.StartsWith("Johann"));
        Assert.Equal(DramatisPersonaHireFeeKind.Gold, johann.FeeKind);
        Assert.Equal(70, johann.HireCost);
        Assert.Equal(30, johann.Upkeep);
        Assert.Equal("Crimson Shade", johann.AlternativePaymentItem?.Name);
        Assert.Equal((await _library.GetEquipmentItemsAsync("en")).Single(e => e.Name == "Crimson Shade").Id, johann.AlternativePaymentItemId);
        Assert.Equal(new[] { "Knife Fighter Extraordinaire" }, johann.SpecialRules.Select(r => r.Name));

        // "Daggers count as two Swords" (2026-09-01, user request) modelled the same way as Aenur's
        // Ienh-Khain - a real unique EquipmentItem ("Dagger (Johann)", IsUniqueArtefact) carrying the
        // shared "Parry (Sword)" rule, not a fake persona-level rule or a made-up "Dagger (Sword)" catalog
        // entry. User correction mid-session: only Parry, NOT the usual Armour Save bonus two real Swords
        // grant together - the item's own description spells that out rather than a second SpecialRule.
        // Two units (he wields two daggers, per startingEquipmentNames) - same duplicate-id consolidation
        // as Bertha's 2 Sigmarite Warhammers.
        var allEquipment = await _library.GetEquipmentItemsAsync("en");
        Assert.Equal(2, johann.StartingEquipmentIds.Count(id => allEquipment.First(e => e.Id == id).Name == "Dagger (Johann)"));
        var johannDagger = allEquipment.Single(e => e.Name == "Dagger (Johann)");
        Assert.True(johannDagger.IsUniqueArtefact);
        Assert.Equal(0, johannDagger.Cost);
        Assert.Contains(johannDagger.SpecialRules, r => r.Name == "Parry (Sword)");

        var marianna = Assert.Single(personae, p => p.Name.StartsWith("Countess Marianna"));
        // "Fighting Undead"/"You Can Never Escape Your Past..." extracted from free-text Description
        // into their own SpecialRule rows (2026-09-01, user request) - same catalog-visibility precedent
        // as Bertha's "High Matriarch"/"Sigmar's Handmaiden", even though the mechanic they describe
        // stays unmechanized prose (no rules engine V1). "Fighting Undead" (was "Hated by Vampires"
        // originally, renamed directly in the JSON).
        Assert.Equal(new[] { "Causes Fear", "Fighting Undead", "Immune to Poison", "Immune to Psychology", "No Pain (Marianna)", "You Can Never Escape Your Past..." },
            marianna.SpecialRules.Select(r => r.Name).OrderBy(n => n));

        var marquand = Assert.Single(personae, p => p.Name == "Marquand Volker");
        var ulli = Assert.Single(personae, p => p.Name == "Ulli Leitpold");
        Assert.Equal(DramatisPersonaHireFeeKind.Pair, marquand.FeeKind);
        Assert.Equal(DramatisPersonaHireFeeKind.Pair, ulli.FeeKind);
        Assert.True(marquand.IsWanderer);
        Assert.True(ulli.IsWanderer);
        Assert.True(marquand.RequiresCooldownBeforeResearch);
        Assert.True(ulli.RequiresCooldownBeforeResearch);
        Assert.Equal(30, marquand.RatingBonus);
        Assert.Equal(30, ulli.RatingBonus);
        Assert.Equal(60, marquand.RatingBonus + ulli.RatingBonus); // book's combined "+60" for the pair.

        // "vous devez les recruter tous les deux pour une bataille" (2026-09-01) - Marquand alone
        // represents the pair in the recruitment picker (Ulli is IsHiddenFromSearchPicker), both point at
        // each other via PairedWithDramatisPersonaId/PairedWithDramatisPersona (self-referencing
        // navigation, resolved by LibraryService.GetDramatisPersonaeAsync after every model exists).
        Assert.False(marquand.IsHiddenFromSearchPicker);
        Assert.True(ulli.IsHiddenFromSearchPicker);
        Assert.Equal(ulli.Id, marquand.PairedWithDramatisPersonaId);
        Assert.Equal(marquand.Id, ulli.PairedWithDramatisPersonaId);
        Assert.Equal("Ulli Leitpold", marquand.PairedWithDramatisPersona?.Name);
        Assert.Equal("Marquand Volker", ulli.PairedWithDramatisPersona?.Name);
        // "30 Couronnes d'Or pour les deux" - un seul HireCost partagé (jamais 60), déjà correct côté
        // catalogue (les deux valent 30 chacun, mais seul celui de Marquand est réellement prélevé - voir
        // WarbandDetailViewModel.EndOfGame.ApplyRareItemSearchAsync, hors périmètre des tests Core).
        Assert.Equal(30, marquand.HireCost);
        // "Toutes les bandes peuvent recruter Ulli et Marquand, à l'exception des Sœurs de Sigmar et des
        // Répurgateurs" - déjà correct dans le catalogue (13 bandes sur 15, exclut seulement ces deux).
        Assert.Equal(13, marquand.RestrictedToWarbandArchetypeIds.Count);
        Assert.DoesNotContain(warbands.Single(w => w.Name == "The Sisters of Sigmar").Id, marquand.RestrictedToWarbandArchetypeIds);
        Assert.DoesNotContain(warbands.Single(w => w.Name == "Witch Hunters").Id, marquand.RestrictedToWarbandArchetypeIds);

        // "A Fistful of Crowns" extracted from Marquand/Ulli's free-text Description into its own
        // SpecialRule (2026-09-01, same precedent as Marianna's above) - shows as a tappable chip on the
        // roster card instead of being buried in a wall of biography prose. Both entries carry their own
        // copy, same as "Inseparable".
        Assert.Equal(new[] { "A Fistful of Crowns", "Inseparable" }, marquand.SpecialRules.Select(r => r.Name).OrderBy(n => n));
        Assert.Equal(new[] { "A Fistful of Crowns", "Inseparable" }, ulli.SpecialRules.Select(r => r.Name).OrderBy(n => n));

        // Description individuelle vs récit partagé (2026-09-01, user-supplied source text) : chacun a sa
        // propre biographie personnelle (Description), distincte du récit du duo (PairDescription,
        // uniquement sur Marquand - voir DramatisPersonaPairDetailDialogViewModel).
        Assert.Contains("mercenary and assassin", marquand.Description);
        Assert.Contains("massive warhammer", ulli.Description);
        Assert.NotNull(marquand.PairDescription);
        Assert.Contains("Marquand Volker and Ulli Leitpold", marquand.PairDescription);
        Assert.Null(ulli.PairDescription);

        var veskit = Assert.Single(personae, p => p.Name.StartsWith("Veskit"));
        Assert.Single(veskit.RestrictedToWarbandArchetypeIds, warbands.Single(w => w.Name == "Skaven of Clan Eshin").Id);
        Assert.Equal(new[] { "Immune to Psychology", "No Pain (Veskit)", "Unblinking Eye" },
            veskit.SpecialRules.Select(r => r.Name).OrderBy(n => n));
        Assert.Single(veskit.StartingEquipmentIds);

        // Bertha references "Righteous Fury", a band-exclusive Skill declared in SistersOfSigmar.json
        // (RestrictedToThisWarband) rather than the common Skills.json pool - only resolvable because
        // DramatisPersonae.json now seeds AFTER all 15 warband files (see AppDatabase.
        // SeedDramatisPersonaeAsync's updated ordering, 2026-08-31).
        Assert.Contains(bertha.Skills, s => s.Name == "Righteous Fury");

        // "Immune to Psychology" already existed in the common catalog (SpecialRules.json) before
        // DramatisPersonae.json seeds - confirms Marianna/Veskit's stub reuse found the existing row
        // instead of creating a near-duplicate.
        var allImmuneToPsychologyRules = (await _library.GetSpecialRulesAsync("en")).Where(r => r.Name == "Immune to Psychology").ToList();
        Assert.Single(allImmuneToPsychologyRules);
    }

    /// <summary>Injuries.json seeds the rulebook's Serious Injuries charts once, common to every
    /// warband (no warband file references it) - Heroes' D66 chart (20 named rows covering the full
    /// 11-66 range) + Henchmen's much simpler D6 chart (2 rows).</summary>
    [Fact]
    public async Task Injuries_SeedsHeroesAndHenchmenChartsFromRulebook()
    {
        var injuries = await _library.GetInjuriesAsync("en");

        var heroInjuries = injuries.Where(i => i.Category == InjuryCategory.Hero).ToList();
        Assert.Equal(26, heroInjuries.Count);
        Assert.Contains(heroInjuries, i => i.Name == "Dead" && i.RollRange == "11-15");
        Assert.Contains(heroInjuries, i => i.Name == "Survives Against the Odds" && i.RollRange == "66");
        Assert.All(heroInjuries, i => Assert.False(string.IsNullOrWhiteSpace(i.RollRange)));

        // Arm Wound (23)/Smashed Leg (25) each split into 2 branch-specific rows (light "2-6"/severe
        // "1", see Injury.BranchRange) alongside the original combined-text row (rollRange only, no
        // BranchRange - kept as a fallback for the untracked "Multiple Injuries" nested-branch case).
        Assert.Contains(heroInjuries, i => i.Name == "Arm Wound: Minor" && i.RollRange == "23" && i.BranchRange == "2-6");
        // Amputated also carries a real SpecialRule (informational only - the app doesn't block
        // equipping a two-handed weapon on this warrior, see the rule's own description).
        var amputated = Assert.Single(heroInjuries, i => i.Name == "Arm Wound: Amputated" && i.RollRange == "23" && i.BranchRange == "1");
        Assert.Contains(amputated.SpecialRules, r => r.Name == "Amputated arm");
        Assert.Contains(heroInjuries, i => i.Name == "Smashed Leg: Minor" && i.RollRange == "25" && i.BranchRange == "2-6");
        // Severe crushed leg carries the same idiom (informational only - the app doesn't restrict this
        // warrior's movement, see the rule's own description).
        var smashedLegSevere = Assert.Single(heroInjuries, i => i.Name == "Smashed Leg: Severe" && i.RollRange == "25" && i.BranchRange == "1");
        Assert.Contains(smashedLegSevere.SpecialRules, r => r.Name == "Cannot Run");

        // Madness (24) splits the same way (Stupidity "1-3"/Frenzy "4-6") and, like Arm Wound/Smashed
        // Leg's severe branch, each branch also permanently grants a real SpecialRule (see
        // Injury.SpecialRules) - the rule shows up as a nested, tappable chip inside the Injury's own
        // recap dialog (InjuryDetailDialog), NOT merged into the carrying Warrior's top-level
        // SpecialRules list (WarriorRosterBuilder deliberately excludes Injury.SpecialRules,
        // see its own comment - avoids a duplicate chip).
        var stupidity = Assert.Single(heroInjuries, i => i.Name == "Madness: Stupidity" && i.RollRange == "24" && i.BranchRange == "1-3");
        Assert.Contains(stupidity.SpecialRules, r => r.Name == "Stupidity");
        var frenzy = Assert.Single(heroInjuries, i => i.Name == "Madness: Frenzy" && i.RollRange == "24" && i.BranchRange == "4-6");
        Assert.Contains(frenzy.SpecialRules, r => r.Name == "Frenzy");

        // Hardened (62-63)/Horrible Scars (64) : no sub-roll (single/ranged roll, no BranchRange), but
        // same SpecialRule idiom as the branched results above - Hardened is a NEW rule distinct from
        // Bugman's Ale's own "Immune to Fear" (that one is battle-only), Horrible Scars reuses the
        // already-enriched common "Causes Fear" rule as-is.
        var hardened = Assert.Single(heroInjuries, i => i.Name == "Hardened" && i.RollRange == "62-63");
        Assert.Contains(hardened.SpecialRules, r => r.Name == "Hardened");
        var horribleScars = Assert.Single(heroInjuries, i => i.Name == "Horrible Scars" && i.RollRange == "64");
        Assert.Contains(horribleScars.SpecialRules, r => r.Name == "Causes Fear");

        var henchmanInjuries = injuries.Where(i => i.Category == InjuryCategory.Henchman).ToList();
        Assert.Equal(2, henchmanInjuries.Count);
        Assert.Contains(henchmanInjuries, i => i.Name == "Lost" && i.RollRange == "1-2");
        Assert.Contains(henchmanInjuries, i => i.Name == "Full Recovery" && i.RollRange == "3-6");
    }

    [Fact]
    public async Task ExplorationResults_SeedsChartWithMechanizedOutcomes()
    {
        var results = await _library.GetExplorationResultsAsync("en");
        Assert.Equal(30, results.Count);

        // Returning a Favour (3,6): a free Hired Sword for the next battle - single Kind.None outcome,
        // no sub-roll, GrantsFreeHiredSword drives the End of Game wizard's ChipListView picker.
        var returningAFavour = results.Single(r => r.DiceCount == 3 && r.Value == 6);
        Assert.Equal("Returning a Favour", returningAFavour.Name);
        var favourOutcome = Assert.Single(returningAFavour.Outcomes);
        Assert.Equal(ExplorationOutcomeKind.None, favourOutcome.Kind);
        Assert.Null(favourOutcome.SubRollMin);
        Assert.True(favourOutcome.GrantsFreeHiredSword);

        // Corpse (3 3): a single-roll D6 sub-table mixing a Gold branch and four Item branches.
        var corpse = results.Single(r => r.DiceCount == 2 && r.Value == 3);
        Assert.Equal("Corpse", corpse.Name);
        Assert.False(corpse.RollsIndependently);
        Assert.Equal(5, corpse.Outcomes.Count);
        Assert.Contains(corpse.Outcomes, o => o is { SubRollMin: 1, SubRollMax: 2, Kind: ExplorationOutcomeKind.Gold, GoldFormula: "D6" });
        Assert.Contains(corpse.Outcomes, o => o is { SubRollMin: 6, SubRollMax: 6, Kind: ExplorationOutcomeKind.Item, EquipmentItemOfficialId: "equipment.light-armour" });

        // Shattered Building (5 5): a flat, automatic wyrdstone outcome (no sub-roll) PLUS an additional
        // Leadership test for a bonus Wardog (see ExplorationResult.BonusStatTestField).
        var shatteredBuilding = results.Single(r => r.DiceCount == 5 && r.Value == 5);
        Assert.Equal(ExplorationStatField.Leadership, shatteredBuilding.BonusStatTestField);
        Assert.Equal(2, shatteredBuilding.Outcomes.Count);
        var wyrdstoneOutcome = Assert.Single(shatteredBuilding.Outcomes, o => o.Kind == ExplorationOutcomeKind.Wyrdstone);
        Assert.Equal("D3", wyrdstoneOutcome.GoldFormula);
        Assert.Null(wyrdstoneOutcome.SubRollMin);
        Assert.Contains(shatteredBuilding.Outcomes, o => o is { Kind: ExplorationOutcomeKind.Item, EquipmentItemOfficialId: "equipment.wardog", StatTestPass: true });

        // Hidden Treasure (6 2): every Outcome checked independently against its own "N+" threshold
        // (2026-08-24: mechanized via ExplorationOutcomeResolver.IsIndependentThresholdResult - distinct
        // from Group B's "one branch by warband identity" shape despite both being RollsIndependently).
        var hiddenTreasure = results.Single(r => r.DiceCount == 6 && r.Value == 2);
        Assert.True(hiddenTreasure.RollsIndependently);
        Assert.Equal(8, hiddenTreasure.Outcomes.Count);
        Assert.True(ExplorationOutcomeResolver.IsIndependentThresholdResult(hiddenTreasure));
        Assert.Contains(hiddenTreasure.Outcomes, o => o is { Kind: ExplorationOutcomeKind.Gold, SubRollMin: null, GoldFormula: "5D6x5" });
        Assert.Contains(hiddenTreasure.Outcomes, o => o is { Kind: ExplorationOutcomeKind.Wyrdstone, SubRollMin: 4, GoldFormula: "D3" });
        Assert.Contains(hiddenTreasure.Outcomes, o => o is { Kind: ExplorationOutcomeKind.Item, SubRollMin: 5, TriggersArtefactRoll: true });

        // Slaughtered Warband (6 4): same shape, no warband restriction anywhere either - but unlike
        // Hidden Treasure, most Item rows have a REAL quantity formula (D3/D6, not just fixed "1"), and
        // its Auto row is itself an Item (Daggers, D6) rather than Gold - both distinctions IndependentOutcomeEntry
        // must handle generically (SubRollMin null = Auto regardless of Kind; ItemQuantityFormula
        // containing 'D' = a real roll, same convention as the single-branch shape's ItemQuantityFormula).
        var slaughteredWarband = results.Single(r => r.DiceCount == 6 && r.Value == 4);
        Assert.True(ExplorationOutcomeResolver.IsIndependentThresholdResult(slaughteredWarband));
        Assert.Contains(slaughteredWarband.Outcomes, o => o is { Kind: ExplorationOutcomeKind.Item, SubRollMin: null, EquipmentItemOfficialId: "equipment.dagger", ItemQuantityFormula: "D6" });
        Assert.Contains(slaughteredWarband.Outcomes, o => o is { Kind: ExplorationOutcomeKind.Item, SubRollMin: 5, EquipmentItemOfficialId: "equipment.heavy-armour", ItemQuantityFormula: "1" });
        Assert.Contains(slaughteredWarband.Outcomes, o => o is { Kind: ExplorationOutcomeKind.Item, SubRollMin: 2, EquipmentItemOfficialId: "equipment.shield", ItemQuantityFormula: "D3" });

        // Well (1 1): a Toughness test gates one bonus wyrdstone shard (pass) against sickness (fail) -
        // both branches Auto (no sub-roll), the wizard picks Pass/Fail itself by comparing the chosen
        // Hero's roll to their Toughness (see ExplorationStepsViewModel.ResolveStatTest).
        var well = results.Single(r => r.DiceCount == 2 && r.Value == 1);
        Assert.Equal(ExplorationStatField.Toughness, well.StatTestField);
        Assert.Equal(2, well.Outcomes.Count);
        var wellPass = well.Outcomes.Single(o => o.StatTestPass == true);
        Assert.Equal(ExplorationOutcomeKind.Wyrdstone, wellPass.Kind);
        Assert.Null(wellPass.SubRollMin);
        var wellFail = well.Outcomes.Single(o => o.StatTestPass == false);
        Assert.Equal(ExplorationOutcomeKind.None, wellFail.Kind);
        Assert.True(wellFail.CausesSickness);
        Assert.False(string.IsNullOrWhiteSpace(well.Description));

        // Tavern (3 1): same StatTestField-gated shape as Well, but always the leader (no Hero picker,
        // StatTestTargetsLeader) and some warbands skip the roll entirely (AutoPassStatTestWarbandArchetypeOfficialIds).
        // Only ONE Outcome (Pass) - a failed test produces nothing at all (2026-08-20 correction: same
        // "no Outcome at all for a failure" shape as Shattered Building's bonus War Dog test), not the
        // smaller consolation Gold the book's D6 text originally suggested.
        var tavern = results.Single(r => r.DiceCount == 3 && r.Value == 1);
        Assert.Equal(ExplorationStatField.Leadership, tavern.StatTestField);
        Assert.True(tavern.StatTestTargetsLeader);
        Assert.False(tavern.RollsIndependently);
        Assert.Equal(["warband.undead", "warband.witch-hunters", "warband.sisters-of-sigmar"], tavern.AutoPassStatTestWarbandArchetypeOfficialIds);
        var tavernPass = Assert.Single(tavern.Outcomes);
        Assert.True(tavernPass.StatTestPass);
        Assert.Equal("4D6", tavernPass.GoldFormula);

        // The Pit (6 1): sending a Hero is optional (RequiresSentHero) - a sub-roll of 1 devours them
        // (CausesDeath), 2-6 returns D6+1 wyrdstone regardless of who was sent.
        var pit = results.Single(r => r.DiceCount == 6 && r.Value == 1);
        Assert.True(pit.RequiresSentHero);
        Assert.Equal(2, pit.Outcomes.Count);
        Assert.Contains(pit.Outcomes, o => o is { SubRollMin: 1, SubRollMax: 1, Kind: ExplorationOutcomeKind.None, CausesDeath: true });
        Assert.Contains(pit.Outcomes, o => o is { SubRollMin: 2, SubRollMax: 6, Kind: ExplorationOutcomeKind.Wyrdstone, GoldFormula: "D6+1" });

        // Fighting Arena (6 5): a real, sellable Training Manual (100 gc) that unlocks Combat skills for
        // whichever Hero carries it - not flat gold (the sell-only case would silently drop the "give it
        // to a Hero instead" alternative, same class of gap already fixed for the Jewelsmith/Alchemist's
        // Lab).
        var fightingArena = results.Single(r => r.DiceCount == 6 && r.Value == 5);
        var trainingManualOutcome = Assert.Single(fightingArena.Outcomes);
        Assert.Equal(ExplorationOutcomeKind.Item, trainingManualOutcome.Kind);
        Assert.Equal("equipment.training-manual", trainingManualOutcome.EquipmentItemOfficialId);
        var trainingManual = (await _library.GetEquipmentItemsAsync("en")).Single(i => i.Name == "Training Manual");
        Assert.Equal(100, trainingManual.Cost);
        Assert.True(trainingManual.IsSellable);
        Assert.Equal(SkillCategory.Combat, trainingManual.GrantsSkillCategory);

        // Noble's Villa (6 6): the 5-6 branch doesn't name a fixed item - it needs a SECOND D6 roll on
        // the Magical Artefacts table (TriggersArtefactRoll) before the wizard knows which of the 6 it
        // is (see Core.Rules.MagicalArtefactTable).
        var nobleVilla = results.Single(r => r.DiceCount == 6 && r.Value == 6);
        Assert.Equal(3, nobleVilla.Outcomes.Count);
        Assert.Contains(nobleVilla.Outcomes, o => o is { SubRollMin: 5, SubRollMax: 6, Kind: ExplorationOutcomeKind.Item, TriggersArtefactRoll: true, EquipmentItemOfficialId: null });

        // Each roll of the table finds its artefact in the real catalog, by official id (the wizard looks it
        // up that way: an English name there found nothing and the artefact was silently lost), and the All-seeing Eye of Numas is the one item wired to the (previously unused)
        // ExplorationChart.ComputeDiceCount bonusDice parameter.
        var allEquipment = await _library.GetEquipmentItemsAsync("en");
        foreach (var (roll, artefactName) in new[]
                 {
                     (1, "Boots and Rope of Pieter"), (2, "The Count of Ventimiglia's Misericordia"), (3, "Att'la's Plate Mail"),
                     (4, "Bow of Seeking"), (5, "Executioner's Hood"), (6, "All-seeing Eye of Numas")
                 })
        {
            var artefact = Assert.Single(allEquipment, i => i.OfficialId == MagicalArtefactTable.RollForItemId(roll));
            Assert.Equal(artefactName, artefact.Name);
            Assert.Equal(EquipmentCategory.MagicalArtefact, artefact.Category);
        }
        Assert.Equal(1, allEquipment.Single(i => i.Name == "All-seeing Eye of Numas").GrantsBonusExplorationDice);
        // Fighting Arena's Training Manual: Weapon Skill may advance one point past the racial maximum.
        Assert.Equal(CharacteristicField.WeaponSkill, allEquipment.Single(i => i.Name == "Training Manual").RaisesCharacteristicMax);

        // Catacombs (4 6, Group C): a single universal branch (no warband restriction), resolved via
        // ResolveAutoOutcome - its "next battle" special deployment rule is mechanized as a pense-bête
        // (NextGameNoteText -> Warband.NextGameNote, same mechanism as Graveyard's hate note) rather than
        // staying pure text, since the app has no other way to remind the player once the wizard closes.
        var catacombs = results.Single(r => r.DiceCount == 4 && r.Value == 6);
        Assert.False(catacombs.RollsIndependently);
        var catacombsOutcome = Assert.Single(catacombs.Outcomes);
        Assert.Equal(ExplorationOutcomeKind.None, catacombsOutcome.Kind);
        Assert.Equal("Next battle: position up to 3 fighters (not Rat Ogres or the Possessed) anywhere on the battlefield at ground level, set up at the end of your first turn, not within 8\" of any enemy model.", catacombsOutcome.NextGameNoteText);

        // Entrance to the Catacombs (5 6, Group C): unlike Catacombs (4 6) above, this is a PERMANENT
        // grant (Warband.HasCatacombReroll) rather than a one-game reminder - GrantsCatacombReroll,
        // never NextGameNoteText.
        var catacombEntrance = results.Single(r => r.DiceCount == 5 && r.Value == 6);
        Assert.False(catacombEntrance.RollsIndependently);
        var catacombEntranceOutcome = Assert.Single(catacombEntrance.Outcomes);
        Assert.Equal(ExplorationOutcomeKind.None, catacombEntranceOutcome.Kind);
        Assert.True(catacombEntranceOutcome.GrantsCatacombReroll);
        Assert.Null(catacombEntranceOutcome.NextGameNoteText);

        // Straggler (2 4): Groupe B "conditioned on warband identity" (2026-08-20: the wizard now
        // resolves the applicable branch automatically from the warband's archetype - see Core.Rules.
        // ExplorationOutcomeResolver.ResolveWarbandOutcome - instead of the player picking manually) -
        // one Outcome restricted to each of Skaven/Cult of the Possessed/Undead, plus one unrestricted
        // catch-all for every other warband that also grants a next-Exploration bonus die.
        var straggler = results.Single(r => r.DiceCount == 2 && r.Value == 4);
        Assert.True(straggler.RollsIndependently);
        Assert.Equal(4, straggler.Outcomes.Count);
        Assert.All(straggler.Outcomes, o => Assert.Null(o.SubRollMin));
        Assert.Contains(straggler.Outcomes, o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.skaven-of-clan-eshin"]) && o.Kind == ExplorationOutcomeKind.Gold && o.GoldFormula == "2D6");
        Assert.Contains(straggler.Outcomes, o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.cult-of-the-possessed"]));
        Assert.Contains(straggler.Outcomes, o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.undead"]));
        var stragglerCatchAll = Assert.Single(straggler.Outcomes, o => o.RestrictedToWarbandArchetypeOfficialIds.Count == 0);
        Assert.True(stragglerCatchAll.GrantsNextExplorationBonusDie);
        var stragglerPossessed = straggler.Outcomes.Single(o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.cult-of-the-possessed"]));
        Assert.Equal(1, stragglerPossessed.GrantsLeaderExperience);
        var stragglerUndead = straggler.Outcomes.Single(o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.undead"]));
        Assert.Equal("warrior.undead.zombie", stragglerUndead.GrantsFreeHenchmanArchetypeOfficialId);

        // Prisoners (3 3): same "conditioned on warband identity" shape as Straggler - Skaven gold,
        // Undead's free Henchman grant (this time D3 Zombies, a real dice formula rather than
        // Straggler's fixed 1 - see ItemQuantityFormula reused for a Henchman grant's quantity),
        // (2026-08-20) Possessed's D3 Experience distributed among Heroes, and (2026-08-21) the "escort
        // for gold, optionally recruit if you can equip him" catch-all branch's conditional recruit
        // (GrantsOptionalEquippedHenchman - the player picks which of the warband's OWN existing
        // Henchman groups the prisoner joins, cost checked against Warband.Treasury, not a fixed
        // archetype/formula like the other three branches) are all mechanized.
        var prisoners = results.Single(r => r.DiceCount == 3 && r.Value == 3);
        Assert.True(prisoners.RollsIndependently);
        Assert.Equal(4, prisoners.Outcomes.Count);
        var prisonersSkaven = prisoners.Outcomes.Single(o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.skaven-of-clan-eshin"]));
        Assert.Equal(ExplorationOutcomeKind.Gold, prisonersSkaven.Kind);
        Assert.Equal("3D6", prisonersSkaven.GoldFormula);
        Assert.False(prisonersSkaven.GrantsOptionalEquippedHenchman);
        var prisonersUndead = prisoners.Outcomes.Single(o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.undead"]));
        Assert.Equal("warrior.undead.zombie", prisonersUndead.GrantsFreeHenchmanArchetypeOfficialId);
        Assert.Equal("D3", prisonersUndead.ItemQuantityFormula);
        var prisonersPossessed = prisoners.Outcomes.Single(o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.cult-of-the-possessed"]));
        Assert.Null(prisonersPossessed.GrantsLeaderExperience);
        Assert.Equal("D3", prisonersPossessed.GrantsDistributedHeroExperienceFormula);
        var prisonersCatchAll = Assert.Single(prisoners.Outcomes, o => o.RestrictedToWarbandArchetypeOfficialIds.Count == 0);
        Assert.Equal(ExplorationOutcomeKind.Gold, prisonersCatchAll.Kind);
        Assert.Equal("2D6", prisonersCatchAll.GoldFormula);
        Assert.Null(prisonersCatchAll.GrantsFreeHenchmanArchetypeOfficialId);
        Assert.Null(prisonersCatchAll.GrantsDistributedHeroExperienceFormula);
        Assert.True(prisonersCatchAll.GrantsOptionalEquippedHenchman);
        Assert.Equal("A muffled sound comes from one of the buildings - a group of finely dressed people locked in a cellar.", prisoners.ShortDescription);
        Assert.Equal("Undead warbands can kill the prisoners and gain D3 Zombies at no cost.", prisonersUndead.BranchText);

        // Graveyard (4 5): the mirror-image of Prisoners' shape - the CATCH-ALL branch (Gold D6x10) is
        // the one shown in ResolveWarbandOutcome's own doc comment as the motivating example, while
        // Witch Hunters/Sisters of Sigmar (the only two RESTRICTED archetypes) take D6 Experience
        // distributed among Heroes instead (GrantsDistributedHeroExperienceFormula reused as-is, no new
        // Core.Rules/wizard code needed - the existing Group B infrastructure already covers this shape
        // generically). The "hated by Witch Hunters/Sisters next game" consequence of the catch-all
        // branch is mechanized as a NextGameNoteText reminder (2026-08-21, Warband.NextGameNote) - the
        // app has no concept of opponent identity, so this stays a banner the player reads and applies
        // manually, not an enforced game rule.
        var graveyard = results.Single(r => r.DiceCount == 4 && r.Value == 5);
        Assert.True(graveyard.RollsIndependently);
        Assert.Equal(2, graveyard.Outcomes.Count);
        var graveyardCatchAll = Assert.Single(graveyard.Outcomes, o => o.RestrictedToWarbandArchetypeOfficialIds.Count == 0);
        Assert.Equal(ExplorationOutcomeKind.Gold, graveyardCatchAll.Kind);
        Assert.Equal("D6x10", graveyardCatchAll.GoldFormula);
        Assert.Equal("Next game: Witch Hunters/Sisters of Sigmar hate you (crypts looted at the Graveyard).", graveyardCatchAll.NextGameNoteText);
        var graveyardSisters = graveyard.Outcomes.Single(o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.witch-hunters", "warband.sisters-of-sigmar"]));
        Assert.Equal(ExplorationOutcomeKind.None, graveyardSisters.Kind);
        Assert.Equal("D6", graveyardSisters.GrantsDistributedHeroExperienceFormula);
        Assert.Equal("You find an old graveyard, crammed with ivy-covered sepulchres.", graveyard.ShortDescription);
        Assert.Equal("Witch Hunters and Sisters of Sigmar may instead seal the graves, gaining D6 Experience distributed amongst their Heroes.", graveyardSisters.BranchText);

        // Shrine (4 2): both branches grant the SAME Gold 3D6 (unlike Graveyard/Prisoners, where the
        // restricted branch differs) - only GrantsWeaponBlessing sets the Sisters of Sigmar/Witch Hunters
        // branch apart (2026-08-21). Converted from a single unconditional outcome (rollsIndependently
        // false) to the Group B shape once this branch needed mechanizing.
        var shrine = results.Single(r => r.DiceCount == 4 && r.Value == 2);
        Assert.True(shrine.RollsIndependently);
        Assert.Equal(2, shrine.Outcomes.Count);
        var shrineSisters = shrine.Outcomes.Single(o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.sisters-of-sigmar", "warband.witch-hunters"]));
        Assert.Equal(ExplorationOutcomeKind.Gold, shrineSisters.Kind);
        Assert.Equal("3D6", shrineSisters.GoldFormula);
        Assert.True(shrineSisters.GrantsWeaponBlessing);
        var shrineCatchAll = Assert.Single(shrine.Outcomes, o => o.RestrictedToWarbandArchetypeOfficialIds.Count == 0);
        Assert.Equal(ExplorationOutcomeKind.Gold, shrineCatchAll.Kind);
        Assert.Equal("3D6", shrineCatchAll.GoldFormula);
        Assert.False(shrineCatchAll.GrantsWeaponBlessing);
        Assert.Equal("Your warband stumbles across a ruined shrine, so badly damaged it is hard to tell which god was worshipped here.", shrine.ShortDescription);

        // ShortDescription/BranchText (2026-08-20): the wizard shows just the shared intro sentence plus
        // the resolved branch's own sentence for a warband-conditioned result, instead of the full
        // multi-branch Description - both must actually be localized (unlike Note, which never was).
        Assert.Equal("Your warband encounters one of the survivors of Mordheim, who has lost his sanity along with all his worldly possessions.", straggler.ShortDescription);
        Assert.Equal("Skaven warbands can sell the straggler to agents of Clan Eshin and gain 2D6 gc.",
            straggler.Outcomes.Single(o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.skaven-of-clan-eshin"])).BranchText);
        var frResults = await _library.GetExplorationResultsAsync("fr");
        var frStraggler = frResults.Single(r => r.DiceCount == 2 && r.Value == 4);
        Assert.Equal("Votre bande croise l'un des survivants de Mordheim, qui a perdu la raison en même temps que tous ses biens.", frStraggler.ShortDescription);
        Assert.Equal("Une bande Skaven peut le vendre aux agents du Clan Eshin et gagner 2D6 CO.",
            frStraggler.Outcomes.Single(o => o.RestrictedToWarbandArchetypeOfficialIds.SequenceEqual(["warband.skaven-of-clan-eshin"])).BranchText);

        // Dwarf Smithy (6 3): a "Gromril Axe" branch is just the base "Axe" plus the Gromril Weapon
        // material rule, not a distinct catalog item - see ExplorationOutcome.MaterialRuleOfficialId.
        var dwarfSmithy = results.Single(r => r.DiceCount == 6 && r.Value == 3);
        Assert.Contains(dwarfSmithy.Outcomes, o => o is { EquipmentItemOfficialId: "equipment.axe", MaterialRuleOfficialId: "rule.gromril-weapon" });
    }

    /// <summary>Every MagicSchool now carries a flavor-text Description (sourced from mordheimer.net's
    /// school pages, plus the Warlock's Lesser Magic added 2026-08-27) in both languages - used to be
    /// null for all 7 schools until this was filled in.</summary>
    [Fact]
    public async Task MagicSchools_AllHaveBilingualDescriptions()
    {
        var schoolsEn = await _library.GetMagicSchoolsAsync("en");
        Assert.Equal(8, schoolsEn.Count);
        Assert.All(schoolsEn, s => Assert.False(string.IsNullOrWhiteSpace(s.Description)));

        var schoolsFr = await _library.GetMagicSchoolsAsync("fr");
        Assert.Equal(8, schoolsFr.Count);
        Assert.All(schoolsFr, s => Assert.False(string.IsNullOrWhiteSpace(s.Description)));
    }

    /// <summary>"Leader" is attached from 4 different warbands' JSON files (Averlanders/Captain,
    /// Ostlanders/Elder, Dwarf Treasure Hunters/Noble, Undead/Vampire) - find-or-create by English Name
    /// (see AppDatabase.FindOrCreateSpecialRuleAsync) must resolve them all to the SAME catalog row
    /// instead of 4 duplicates, and each archetype's WarriorArchetype.SpecialRules must carry it.</summary>
    [Fact]
    public async Task SpecialRules_SharedAcrossWarbands_ResolveToSameCatalogRow()
    {
        var allRules = await _library.GetSpecialRulesAsync("en");
        Assert.Single(allRules, r => r.Name == "Leader");
        var leaderId = allRules.Single(r => r.Name == "Leader").Id;

        var archetypes = await _library.GetWarbandArchetypesAsync("en");
        var leaderBearers = new[] { ("Averlander Mercenaries", "Captain"), ("Ostlander Mercenaries", "Elder"),
            ("Dwarf Treasure Hunters", "Noble"), ("Undead", "Vampire") };

        foreach (var (bandName, warriorName) in leaderBearers)
        {
            var band = archetypes.Single(a => a.Name == bandName);
            var warrior = (await _library.GetWarriorArchetypesAsync(band.Id, "en")).Single(w => w.Name == warriorName);
            Assert.Contains(warrior.SpecialRules, r => r.Id == leaderId);
        }

        // WarriorArchetype.IsLeader is a separate, explicit flag (not derived from the "Leader" special
        // rule text above, which only 4 of the 15 warbands happen to carry) - every warband has exactly
        // one IsLeader archetype, and it's the same warrior these 4 bands already flag as "Leader".
        foreach (var (bandName, warriorName) in leaderBearers)
        {
            var band = archetypes.Single(a => a.Name == bandName);
            var bandWarriors = await _library.GetWarriorArchetypesAsync(band.Id, "en");
            Assert.Single(bandWarriors, w => w.IsLeader);
            Assert.True(bandWarriors.Single(w => w.Name == warriorName).IsLeader);
        }

        // Band-wide rules (not tied to one warrior type) live on the WarbandArchetype itself.
        var dwarfs = archetypes.Single(a => a.Name == "Dwarf Treasure Hunters");
        Assert.Contains(dwarfs.SpecialRules, r => r.Name == "Hard to Kill");
        var ostlanders = archetypes.Single(a => a.Name == "Ostlander Mercenaries");
        Assert.Contains(ostlanders.SpecialRules, r => r.Name == "Self-Reliant");
    }

    /// <summary>"Blessed Weapon" (Shrine's Sisters of Sigmar/Witch Hunters branch, see
    /// ExplorationOutcome.GrantsWeaponBlessing) reuses the same MaterialRule mechanism as Gromril/
    /// Ithilmar/Ornate Weapon (abbreviation shown in the carried-weapon chip) rather than a bespoke bool
    /// flag - CostMultiplier of 1 (no gold multiplier per the book, confirmed with the user 2026-08-28 -
    /// was null before, which kept it out of both the Codex's "Objets" classification and the
    /// material-choice checkbox list entirely, unlike Gromril/Ithilmar/Ornate) and not a resale upgrade,
    /// unlike Ornate Weapon.</summary>
    [Fact]
    public async Task SpecialRules_BlessedWeapon_IsAbbreviatedMaterialRuleNotResaleUpgrade()
    {
        var blessed = (await _library.GetSpecialRulesAsync("en")).Single(r => r.Name == "Blessed Weapon");
        Assert.Equal("B", blessed.Abbreviation);
        Assert.Equal(1, blessed.CostMultiplier);
        Assert.False(blessed.IsResaleUpgrade);
    }

    /// <summary>Reikland/Middenheim/Marienburg share the same base Mercenary roster (see
    /// Reiklanders.json/Middenheimers.json/Marienburgers.json) but diverge on city-specific rules: Reikland's
    /// Captain has Discipline Militaire (12ps command range) instead of the shared Leader rule, and its
    /// Marksman has the +1 BS bonus baked directly into its profile; Middenheim's Captain/Champion start at
    /// Strength 4; Marienburg starts with 600gc instead of 500.</summary>
    [Fact]
    public async Task MercenaryVariants_HaveCityDistinctStats()
    {
        var archetypes = await _library.GetWarbandArchetypesAsync("en");

        var reiklanders = archetypes.Single(a => a.Name == "Reiklander Mercenaries");
        var reiklanderWarriors = await _library.GetWarriorArchetypesAsync(reiklanders.Id, "en");
        Assert.Contains(reiklanderWarriors.Single(w => w.Name == "Mercenary Captain").SpecialRules, r => r.Name == "Military Discipline");
        Assert.DoesNotContain(reiklanderWarriors.Single(w => w.Name == "Mercenary Captain").SpecialRules, r => r.Name == "Leader");
        Assert.Equal(4, reiklanderWarriors.Single(w => w.Name == "Marksman").BallisticSkill);

        var middenheimers = archetypes.Single(a => a.Name == "Middenheim Mercenaries");
        var middenheimerWarriors = await _library.GetWarriorArchetypesAsync(middenheimers.Id, "en");
        Assert.Equal(4, middenheimerWarriors.Single(w => w.Name == "Mercenary Captain").Strength);
        Assert.Equal(4, middenheimerWarriors.Single(w => w.Name == "Champion").Strength);
        Assert.Contains(middenheimerWarriors.Single(w => w.Name == "Mercenary Captain").SpecialRules, r => r.Name == "Leader");
        Assert.Equal(3, middenheimerWarriors.Single(w => w.Name == "Marksman").BallisticSkill);

        var marienburgers = archetypes.Single(a => a.Name == "Marienburg Mercenaries");
        Assert.Equal(600, marienburgers.StartingTreasury);
        Assert.Contains(marienburgers.SpecialRules, r => r.Name == "Wealthy Traders");

        // "Expert Swordsman" is shared verbatim across all 3 cities' Swordsman archetype - find-or-create
        // by English Name must resolve them to the same catalog row instead of 3 duplicates.
        var allRules = await _library.GetSpecialRulesAsync("en");
        Assert.Single(allRules, r => r.Name == "Expert Swordsman");
    }

    /// <summary>Kermesse du Chaos is the first warband to use the Mutation restriction mechanism (its
    /// Nurgle's Blessings must not leak into other Chaos-adjacent warbands' mutation pickers) and to
    /// prove two warbands can each have their own distinctly-named magic school (its "Nurgle Rituals" is
    /// unrelated to the Undead's "Necromancy").</summary>
    [Fact]
    public async Task CarnivalOfChaos_MutationsAreWarbandRestricted()
    {
        var kermesse = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Carnival of Chaos");

        Assert.Contains(kermesse.MagicSchools, s => s.Name == "Nurgle Rituals");
        var master = (await _library.GetWarriorArchetypesAsync(kermesse.Id, "en")).Single(w => w.Name == "Carnival Master");
        Assert.True(master.IsSpellcaster);

        var spells = await _library.GetSpellsAsync("en");
        Assert.Equal(6, spells.Count(s => s.MagicSchool?.Name == "Nurgle Rituals"));

        var allMutations = await _library.GetMutationsAsync("en");
        var rot = allMutations.Single(m => m.Name == "Nurgle's Rot");
        Assert.Equal([kermesse.Id], rot.RestrictedToWarbandArchetypeIds);
    }

    /// <summary>Contrasts with Kermesse's restricted Nurgle's Blessings: the generic Chaos mutation
    /// list (p.76) stays unrestricted (empty RestrictedToWarbandArchetypeIds) so it's shareable with
    /// Pillards Hommes-Bêtes later - and both Possessed archetypes flagged CanBuyMutations get the
    /// mutations tab.</summary>
    [Fact]
    public async Task CultOfThePossessed_MutationsAreUnrestricted()
    {
        var possessed = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Cult of the Possessed");
        var warriors = await _library.GetWarriorArchetypesAsync(possessed.Id, "en");
        Assert.True(warriors.Single(w => w.Name == "The Possessed").CanBuyMutations);
        Assert.True(warriors.Single(w => w.Name == "Mutant").CanBuyMutations);

        var allMutations = await _library.GetMutationsAsync("en");
        var greatClaw = allMutations.Single(m => m.Name == "Great Claw");
        Assert.Empty(greatClaw.RestrictedToWarbandArchetypeIds);
    }

    /// <summary>Orc Mob is the first warband to use a non-fixed Movement characteristic (Cave Squigs roll
    /// 2D6" instead of a fixed value) - see WarriorArchetype.MovementOverride/MovementDisplay, added
    /// specifically for this case.</summary>
    [Fact]
    public async Task OrcMob_SquigMovementOverride()
    {
        var orcs = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Orc Mob");
        var warriors = await _library.GetWarriorArchetypesAsync(orcs.Id, "en");

        var squigs = warriors.Single(w => w.Name == "Cave Squigs");
        Assert.Equal("2D6", squigs.MovementOverride);
        Assert.Equal("2D6", squigs.MovementDisplay);
        Assert.Contains(squigs.SpecialRules, r => r.Name == "Never Gains Experience");

        var boss = warriors.Single(w => w.Name == "Orc Boss");
        Assert.Equal(boss.Movement.ToString(), boss.MovementDisplay);
        Assert.Contains(boss.SpecialRules, r => r.Name == "Leader");
    }

    /// <summary>Covers the deferred multi-band resolution added for common-catalog entries
    /// (EquipmentSeedData.RestrictedToWarbandNames, resolved in AppDatabase.SeedOfficialContentAsync
    /// after all 15 warbands exist) via the two Equipment.json mounts that use it: Warhorse (human
    /// warbands only) and Wardog (every warband except Skaven). War Boar was removed from Orc Mob's own
    /// equipment - it's Blazing Saddles (Mordheim Annual 2002, Grade 1b optional rules), not part of Orc
    /// Mob's own core (Grade 1a, Town Cryer #6) roster, confirmed on mordheimer.net.</summary>
    [Fact]
    public async Task Equipment_MultiBandRestrictions_ResolveAcrossWarbands()
    {
        var warbands = await _library.GetWarbandArchetypesAsync("en");
        var reiklanders = warbands.Single(w => w.Name == "Reiklander Mercenaries").Id;
        var kislevites = warbands.Single(w => w.Name == "Kislevites").Id;
        var orcMob = warbands.Single(w => w.Name == "Orc Mob").Id;
        var skaven = warbands.Single(w => w.Name == "Skaven of Clan Eshin").Id;

        var equipment = await _library.GetEquipmentItemsAsync("en");

        var warhorse = equipment.Single(i => i.Name == "Warhorse");
        Assert.Equal(EquipmentCategory.Animal, warhorse.Category);
        Assert.Contains(reiklanders, warhorse.RestrictedToWarbandArchetypeIds);
        Assert.Contains(kislevites, warhorse.RestrictedToWarbandArchetypeIds);
        Assert.DoesNotContain(orcMob, warhorse.RestrictedToWarbandArchetypeIds);
        Assert.DoesNotContain(skaven, warhorse.RestrictedToWarbandArchetypeIds);

        var wardog = equipment.Single(i => i.Name == "Wardog");
        Assert.Contains(reiklanders, wardog.RestrictedToWarbandArchetypeIds);
        Assert.Contains(orcMob, wardog.RestrictedToWarbandArchetypeIds);
        Assert.DoesNotContain(skaven, wardog.RestrictedToWarbandArchetypeIds);

        Assert.DoesNotContain(equipment, i => i.Name == "War Boar");
    }

    /// <summary>Undead is a 1-equipment-list band (all equipped warriors share it) - the simplest shape,
    /// see AppDatabase.SeedWarbandFromJsonAsync's Equipment/EquipmentLists/Warriors seeding order.</summary>
    [Fact]
    public async Task Undead_AllEquippedWarriorsShareOneEquipmentList()
    {
        var undead = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Undead");
        var lists = await _library.GetEquipmentListsAsync(undead.Id, "en");
        var list = Assert.Single(lists);
        Assert.Equal("Undead Equipment List", list.Name);
        Assert.NotEmpty(list.ItemIds);

        var warriors = await _library.GetWarriorArchetypesAsync(undead.Id, "en");
        foreach (var name in new[] { "Vampire", "Necromancer", "Dreg" })
            Assert.Equal(list.Id, warriors.Single(w => w.Name == name).EquipmentListId);

        // Zombies/Ghouls/Dire Wolves carry no equipment at all.
        Assert.Null(warriors.Single(w => w.Name == "Zombie").EquipmentListId);
    }

    /// <summary>Skaven is a 2-list band where a Hero (Night Runners) draws from the Henchmen list rather
    /// than the Heroes one - the list<->archetype mapping isn't a fixed Hero/Henchman split.</summary>
    [Fact]
    public async Task Skaven_NightRunnersHero_UsesHenchmenEquipmentList()
    {
        var skavens = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Skaven of Clan Eshin");
        var lists = await _library.GetEquipmentListsAsync(skavens.Id, "en");
        Assert.Equal(2, lists.Count);

        var warriors = await _library.GetWarriorArchetypesAsync(skavens.Id, "en");
        var heroesList = lists.Single(l => l.Name == "Heroes Equipment List");
        var henchmenList = lists.Single(l => l.Name == "Henchmen Equipment List");

        var nightRunners = warriors.Single(w => w.Name == "Night Runners");
        Assert.True(nightRunners.IsHero);
        Assert.Equal(henchmenList.Id, nightRunners.EquipmentListId);

        var assassinAdept = warriors.Single(w => w.Name == "Assassin Adept");
        Assert.Equal(heroesList.Id, assassinAdept.EquipmentListId);
    }

    /// <summary>Reiklanders.json declares no band-specific "equipment" (empty array) - its two
    /// equipment lists are built purely from ItemNames referencing the common Equipment.json pool.</summary>
    [Fact]
    public async Task Reiklanders_EquipmentListsBuiltEntirelyFromCommonPool()
    {
        var reiklanders = await GetReiklandersAsync();
        var lists = await _library.GetEquipmentListsAsync(reiklanders.Id, "en");
        Assert.Equal(2, lists.Count);
        Assert.All(lists, l => Assert.NotEmpty(l.ItemIds));

        var warriors = await _library.GetWarriorArchetypesAsync(reiklanders.Id, "en");
        Assert.All(warriors, w => Assert.NotNull(w.EquipmentListId));
    }

    /// <summary>Averlanders' "Hunting Arrows" is restricted to the Bergjaeger archetype even though it's
    /// a member of the Scout Equipment List shared with Halfling Scouts - see
    /// EquipmentItem.RestrictedToWarriorArchetypeIds.</summary>
    [Fact]
    public async Task Averlanders_HuntingArrows_RestrictedToBergjaegerOnly()
    {
        var averlanders = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Averlander Mercenaries");
        var warriors = await _library.GetWarriorArchetypesAsync(averlanders.Id, "en");
        var bergjaeger = warriors.Single(w => w.Name == "Bergjaeger");

        var equipment = await _library.GetEquipmentItemsAsync("en");
        var huntingArrows = equipment.Single(e => e.Name == "Hunting Arrows");
        Assert.Equal([bergjaeger.Id], huntingArrows.RestrictedToWarriorArchetypeIds);

        var scoutList = (await _library.GetEquipmentListsAsync(averlanders.Id, "en")).Single(l => l.Name == "Scout Equipment List");
        Assert.Contains(huntingArrows.Id, scoutList.ItemIds);
    }

    /// <summary>Holy Tome is a Rare item shared by two unrelated bands (Witch Hunters, Sisters of
    /// Sigmar), each restricting it to a different set of their own Heroes - must resolve to a single
    /// catalog row (not two duplicates) via AppDatabase.SeedWarbandFromJsonAsync's find-or-create
    /// Equipment loop, with both bands' warband/warrior restriction rows accumulating on it.</summary>
    [Fact]
    public async Task HolyTome_SharedRareItem_RestrictedPerBandAndPerHero()
    {
        var equipment = await _library.GetEquipmentItemsAsync("en");
        var holyTomes = equipment.Where(e => e.Name == "Holy Tome").ToList();
        var holyTome = Assert.Single(holyTomes);

        var witchHunters = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Witch Hunters");
        var sisters = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "The Sisters of Sigmar");
        Assert.Equal(new[] { witchHunters.Id, sisters.Id }.OrderBy(x => x), holyTome.RestrictedToWarbandArchetypeIds.OrderBy(x => x));

        var warriorPriest = (await _library.GetWarriorArchetypesAsync(witchHunters.Id, "en")).Single(w => w.Name == "Warrior-Priest");
        var sisterHeroines = (await _library.GetWarriorArchetypesAsync(sisters.Id, "en"))
            .Where(w => w.Name is "Sigmarite Matriarch" or "Augur" or "Sister Superior").Select(w => w.Id);
        var expectedWarriors = new[] { warriorPriest.Id }.Concat(sisterHeroines).OrderBy(x => x);
        Assert.Equal(expectedWarriors, holyTome.RestrictedToWarriorArchetypeIds.OrderBy(x => x));

        // The recruit picker is list-only now (see EquipmentItemViewModel.ApplyFilter) - a Rare item a
        // warrior can actually buy must be a member of their list, not just warband/warrior-restricted.
        var witchHunterList = (await _library.GetEquipmentListsAsync(witchHunters.Id, "en")).Single(l => l.Name == "Witch Hunter Equipment List");
        var sistersList = (await _library.GetEquipmentListsAsync(sisters.Id, "en")).Single(l => l.Name == "Sisters of Sigmar Equipment List");
        Assert.Contains(holyTome.Id, witchHunterList.ItemIds);
        Assert.Contains(holyTome.Id, sistersList.ItemIds);
    }

    /// <summary>Each Hero archetype's row of its warband's "skill table" (which of the 6 rulebook Skill
    /// lists it may pick an Advance from) is seeded from a source CSV, per-warrior, into
    /// WarriorArchetype.AllowedSkillCategories - data-only (not enforced in the Skill picker), same
    /// convention as the other Restricted* lists. Henchmen (no skill table in the rulebook) get none.</summary>
    [Fact]
    public async Task WarriorArchetype_AllowedSkillCategories_MatchSourceSkillTable()
    {
        var witchHunters = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Witch Hunters");
        var warriors = await _library.GetWarriorArchetypesAsync(witchHunters.Id, "en");

        var captain = warriors.Single(w => w.Name == "Witch Hunter Captain");
        Assert.Equal(
            new[] { SkillCategory.Combat, SkillCategory.Shooting, SkillCategory.Academic, SkillCategory.Strength, SkillCategory.Speed },
            captain.AllowedSkillCategories);

        var priest = warriors.Single(w => w.Name == "Warrior-Priest");
        Assert.Equal([SkillCategory.Combat, SkillCategory.Academic, SkillCategory.Strength], priest.AllowedSkillCategories);

        var warHounds = warriors.Single(w => w.Name == "War Hounds");
        Assert.Empty(warHounds.AllowedSkillCategories);

        var dwarfs = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Dwarf Treasure Hunters");
        var trollSlayer = (await _library.GetWarriorArchetypesAsync(dwarfs.Id, "en")).Single(w => w.Name == "Troll Slayer");
        Assert.Equal([SkillCategory.Combat, SkillCategory.Strength, SkillCategory.Special], trollSlayer.AllowedSkillCategories);
    }

    // --- Effets de compétences (Skill.Effects) du seed ---

    [Fact]
    public async Task Seed_LoadsSkillEffects()
    {
        var skills = (await _library.GetSkillsAsync("en")).Where(s => s.OfficialId is not null).ToDictionary(s => s.OfficialId!);

        var streetwise = Assert.Single(skills["skill.academic.streetwise"].Effects);
        Assert.Equal(EffectMoment.RareItemSearch, streetwise.Moment);
        Assert.Equal(2, EffectValues.ParseAmount(streetwise.Value));

        var haggle = Assert.Single(skills["skill.academic.haggle"].Effects);
        Assert.Equal((EffectKind.Discount, "2D6", 1, EffectFrequency.OncePerPostBattle), (haggle.Kind, haggle.Value, haggle.MinimumPrice, haggle.Frequency));

        Assert.Equal(["MissileWeapon"], Assert.Single(skills["skill.shooting.weapons-expert"].Effects).Targets);
        Assert.Equal(EffectKind.Reroll, Assert.Single(skills["skill.special.extra-tough"].Effects).Kind);
        Assert.Equal(2, skills["skill.academic.arcane-lore"].Effects.Count);
        Assert.Empty(skills["skill.combat.step-aside"].Effects);
    }

    /// <summary>Toute cible d'effet (OfficialId ou nom d'enum) doit désigner quelque chose qui existe :
    /// une coquille dans un JSON de seed ne serait sinon jamais détectée.</summary>
    [Fact]
    public async Task Seed_EffectTargetsAllResolve()
    {
        var known = new HashSet<string>();
        known.UnionWith((await _library.GetWarbandArchetypesAsync("en")).Select(a => a.OfficialId!).Where(id => id is not null));
        known.UnionWith((await _library.GetEquipmentItemsAsync("en")).Select(i => i.OfficialId!).Where(id => id is not null));
        known.UnionWith((await _library.GetMagicSchoolsAsync("en")).Select(s => s.OfficialId!).Where(id => id is not null));
        var skills = await _library.GetSkillsAsync("en");
        known.UnionWith(skills.Select(s => s.OfficialId!).Where(id => id is not null));
        foreach (var warband in await _library.GetWarbandArchetypesAsync("en"))
            known.UnionWith((await _library.GetWarriorArchetypesAsync(warband.Id, "en")).Select(w => w.OfficialId!).Where(id => id is not null));
        known.UnionWith(Enum.GetNames<EquipmentCategory>());
        known.UnionWith(Enum.GetNames<SkillCategory>());
        known.UnionWith(Enum.GetNames<CharacteristicField>());

        var unknown = skills.SelectMany(s => s.Effects.SelectMany(e => e.Targets.Concat(e.ConditionTargets)).Select(t => $"{s.OfficialId}: {t}"))
            .Where(t => !known.Contains(t[(t.IndexOf(": ", StringComparison.Ordinal) + 2)..]))
            .ToList();
        Assert.Empty(unknown);
    }

    /// <summary>Publication d'origine (ticket Support #4) : un objet du catalogue commun déclare la sienne.</summary>
    [Fact]
    public async Task Seed_CommonCatalogEntry_CarriesItsPublication()
    {
        var axe = (await _library.GetEquipmentItemsAsync("en")).Single(e => e.OfficialId == "equipment.axe");
        Assert.Equal("Mordheim Rulebook", axe.Publication);
        Assert.Equal(PublicationGrade.Core, axe.Grade);
    }

    /// <summary>Ce que déclare un fichier de bande sans source propre hérite de celle de la bande, et les sorts
    /// d'une école de celle de l'école.</summary>
    [Fact]
    public async Task Seed_EntriesWithoutTheirOwnPublication_InheritTheirOwners()
    {
        var reiklanders = await GetReiklandersAsync();
        Assert.Equal("Mordheim Rulebook", reiklanders.Publication);
        var captain = (await _library.GetWarriorArchetypesAsync(reiklanders.Id, "en")).Single(w => w.OfficialId == "warrior.reiklanders.mercenary-captain");
        Assert.Equal("Mordheim Rulebook", captain.Publication);
        Assert.Equal(PublicationGrade.Core, captain.Grade);

        var necromancy = (await _library.GetMagicSchoolsAsync("en")).Single(s => s.OfficialId == "school.necromancy");
        var spell = (await _library.GetSpellsAsync("en")).First(s => s.MagicSchoolId == necromancy.Id);
        Assert.Equal("Mordheim Rulebook", spell.Publication);
        Assert.Equal(PublicationGrade.Core, spell.Grade);
    }

    /// <summary>Chaque entrée officielle du Codex a sa publication et son grade (relevés sur mordheimer.net).</summary>
    [Fact]
    public async Task Seed_EveryOfficialEntry_HasAPublicationAndGrade()
    {
        var warbands = await _library.GetWarbandArchetypesAsync("en");
        var entries = new List<(string Kind, string? Id, IPublished Entry)>();
        void AddAll(string kind, IEnumerable<IPublished> items, Func<IPublished, string?> id) =>
            entries.AddRange(items.Select(i => (kind, id(i), i)));
        AddAll("warband", warbands, i => ((WarbandArchetype)i).OfficialId);
        AddAll("warrior", await _library.GetWarriorArchetypesAsync(warbands.Select(w => w.Id), "en"), i => ((WarriorArchetype)i).OfficialId);
        AddAll("equipment", await _library.GetEquipmentItemsAsync("en"), i => ((EquipmentItem)i).OfficialId);
        AddAll("mutation", await _library.GetMutationsAsync("en"), i => ((Mutation)i).OfficialId);
        AddAll("skill", await _library.GetSkillsAsync("en"), i => ((Skill)i).OfficialId);
        AddAll("rule", await _library.GetSpecialRulesAsync("en"), i => ((SpecialRule)i).OfficialId);
        AddAll("school", await _library.GetMagicSchoolsAsync("en"), i => ((MagicSchool)i).OfficialId);
        AddAll("spell", await _library.GetSpellsAsync("en"), i => ((Spell)i).OfficialId);
        AddAll("hired sword", await _library.GetHiredSwordsAsync("en"), i => ((HiredSword)i).OfficialId);
        AddAll("persona", await _library.GetDramatisPersonaeAsync("en"), i => ((DramatisPersona)i).OfficialId);
        AddAll("injury", await _library.GetInjuriesAsync("en"), i => ((Injury)i).OfficialId);

        var missing = entries
            .Where(e => string.IsNullOrWhiteSpace(e.Entry.Publication) || e.Entry.Grade is null)
            .Select(e => $"{e.Kind}: {e.Id}")
            .ToList();
        Assert.Empty(missing);
    }

    /// <summary>La source des Francs-Tireurs vit dans le champ, plus en tête de la description.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    public async Task HiredSwords_DescriptionsNoLongerStartWithTheirSource(string languageCode)
    {
        var hiredSwords = await _library.GetHiredSwordsAsync(languageCode);
        Assert.DoesNotContain(hiredSwords, h => h.Description?.StartsWith("Source", StringComparison.Ordinal) == true);
        Assert.Equal("Town Cryer #22", hiredSwords.Single(h => h.OfficialId == "hiredsword.arabian-merchant").Publication);
    }

    /// <summary>Publications proposées par le sélecteur des formulaires du Codex : chacune une fois, triées.</summary>
    /// <summary>Une branche sans or, objet ni pierre montre son texte : dès qu'elle a une note, il existe dans les deux langues.</summary>
    [Theory]
    [InlineData("fr")]
    [InlineData("en")]
    public async Task Exploration_BranchesThatOnlyShowTheirText_AreTranslated(string language)
    {
        var results = await _library.GetExplorationResultsAsync(language);

        Assert.Equal([], results.SelectMany(r => r.Outcomes
            .Where(o => o.Kind == ExplorationOutcomeKind.None && !string.IsNullOrWhiteSpace(o.Note) && string.IsNullOrWhiteSpace(o.BranchText)).Select(o => $"{r.Name} : {o.Note}")));
    }

    [Fact]
    public async Task Publications_ListsEachKnownPublicationOnce_Sorted()
    {
        var publications = await _library.GetPublicationsAsync();

        Assert.Contains("Mordheim Rulebook", publications);
        Assert.Contains("Border Town Burning", publications);
        Assert.Contains("Town Cryer #22", publications);
        Assert.Equal(publications.Distinct().Count(), publications.Count);
        Assert.Equal(publications.Order(StringComparer.CurrentCultureIgnoreCase), publications);
    }
}

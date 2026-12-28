using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Data.Entities;
using MordheimLedgerApp.Core.Data.Entities.Library;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;

namespace MordheimLedgerApp.Tests;

/// <summary>Tests that mutate warband/catalog state (recruit, delete, flip Official to Modified) - each
/// gets its own freshly-seeded database (unlike DataServiceTests' shared SeededDatabaseFixture) so one
/// test's writes can't leak into another's assertions.</summary>
public class WarbandMutationTests : IDisposable
{
    private readonly string _dbPath;
    private readonly AppDatabase _db;
    private readonly ILibraryService _library;
    private readonly IWarbandService _warbands;
    private readonly string _photoRoot;
    private readonly WarriorPhotoStore _photos;

    public WarbandMutationTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"mordheimledger-tests-{Guid.NewGuid()}.db3");
        _db = new AppDatabase(_dbPath);
        _library = new LibraryService(_db);
        _photoRoot = Path.Combine(Path.GetTempPath(), $"mordheimledger-photos-{Guid.NewGuid()}");
        _photos = new WarriorPhotoStore(_photoRoot);
        _warbands = new WarbandService(_db, _library, _photos);
    }

    public void Dispose()
    {
        // Le seed démarre dès la création de la base : un test qui n'y touche pas (ex. photos) fermerait sinon
        // le fichier en plein seed (« utilisé par un autre processus » au moment de le supprimer).
        try { _db.Initialization.GetAwaiter().GetResult(); } catch { /* le test l'a déjà signalé */ }
        _db.Connection.CloseAsync().GetAwaiter().GetResult();
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
        if (Directory.Exists(_photoRoot)) Directory.Delete(_photoRoot, recursive: true);
    }

    private async Task<WarbandArchetype> GetReiklandersAsync(string languageCode = "en") =>
        (await _library.GetWarbandArchetypesAsync(languageCode)).Single(a => a.Name is "Reiklander Mercenaries" or "Mercenaires Reiklander");

    /// <summary>DataVersion (2026-11-03) : le Codex ne relit sa section Bandes au retour sur l'onglet que si
    /// cette valeur a bougé - une lecture ne doit pas la changer, une écriture catalogue (sauvegarde Codex)
    /// ou partie jouée (création de bande) si.</summary>
    [Fact]
    public async Task DataVersion_ChangesOnWritesOnly()
    {
        var archetype = await GetReiklandersAsync();
        var afterRead = _library.DataVersion;
        await _library.GetWarbandArchetypesAsync("en");
        Assert.Equal(afterRead, _library.DataVersion);

        archetype.Name = "Reiklander Mercenaries (house rules)";
        await _library.SaveWarbandArchetypeAsync(archetype, "en");
        var afterCatalogWrite = _library.DataVersion;
        Assert.NotEqual(afterRead, afterCatalogWrite);

        await _warbands.CreateWarbandAsync("The Bleeding Roses", archetype);
        Assert.NotEqual(afterCatalogWrite, _library.DataVersion);
    }

    [Fact]
    public async Task CreateWarband_PreFillsTreasuryFromArchetype()
    {
        var archetype = await GetReiklandersAsync();

        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", archetype);

        Assert.NotEqual(0, warband.Id);
        Assert.Equal(archetype.StartingTreasury, warband.Treasury);
        Assert.Equal(archetype.Id, warband.WarbandArchetypeId);
    }

    /// <summary>Race (2026-08-20): every warband archetype resolves to exactly one Race, seeded from
    /// each band's own JSON "race" field (SeedWarbandFromJsonAsync) - Reiklander Mercenaries are Human,
    /// same as most mercenary/Order bands.</summary>
    [Fact]
    public async Task WarbandArchetype_ResolvesRace()
    {
        var archetype = await GetReiklandersAsync();

        Assert.NotEqual(0, archetype.RaceId);
        Assert.NotNull(archetype.Race);
        Assert.Equal("Human", archetype.Race!.Name);
    }

    /// <summary>Carnival of Chaos and Cult of the Possessed are human in body but corrupted by Chaos -
    /// a distinct "Chaos Human" race, not plain "Human" (correction 2026-08-21: both were initially
    /// seeded as plain Human, same mistake a careless read of the roster would make).</summary>
    [Fact]
    public async Task WarbandArchetype_ChaosWarbands_ResolveChaosHumanRace()
    {
        var archetypes = await _library.GetWarbandArchetypesAsync("en");
        var kermesse = archetypes.Single(a => a.Name == "Carnival of Chaos");
        var possessed = archetypes.Single(a => a.Name == "Cult of the Possessed");

        Assert.Equal("Chaos Human", kermesse.Race!.Name);
        Assert.Equal("Chaos Human", possessed.Race!.Name);
    }

    [Fact]
    public async Task RecruitWarrior_PreFillsStatsFromArchetype_AndPersists()
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);
        var captainArchetype = (await _library.GetWarriorArchetypesAsync(warbandArchetype.Id, "en"))
            .Single(a => a.Name == "Mercenary Captain");

        var recruited = await _warbands.RecruitWarriorAsync(warband.Id, captainArchetype, "Otto");

        Assert.NotEqual(0, recruited.Id);
        Assert.Equal(captainArchetype.Movement, recruited.Movement);
        Assert.Equal(captainArchetype.Cost, recruited.Cost);

        var roster = await _warbands.GetWarriorsAsync(warband.Id, "en");
        var persisted = Assert.Single(roster);
        Assert.Equal("Otto", persisted.Name);
    }

    /// <summary>Hired Sword recruitment (see Models.Library.HiredSword/WarbandService.
    /// RecruitHiredSwordAsync) - mirrors RecruitWarrior_PreFillsStatsFromArchetype_AndPersists above,
    /// but via HiredSword.ToWarrior() (no WarriorArchetype involved) and with real starting-equipment
    /// rows inserted in the same call, since a Hired Sword's gear is fixed rather than picked.</summary>
    [Fact]
    public async Task RecruitHiredSword_PreFillsProfileAddsStartingEquipment_AndPersists()
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);
        var pitFighter = (await _library.GetHiredSwordsAsync("en")).Single(h => h.Name == "Pit Fighter");
        var startingEquipment = (await _library.GetEquipmentItemsAsync("en"))
            .Where(e => pitFighter.StartingEquipmentIds.Contains(e.Id)).ToList();

        var recruited = await _warbands.RecruitHiredSwordAsync(warband.Id, pitFighter, "Grimjaw", startingEquipment);

        Assert.NotEqual(0, recruited.Id);
        Assert.True(recruited.IsHiredSword);
        Assert.Equal(pitFighter.Id, recruited.HiredSwordId);
        Assert.Equal(pitFighter.BaseRating, recruited.HiredSwordBaseRating);
        Assert.False(recruited.IsHero);
        Assert.False(recruited.CanUseEquipment);

        var roster = await _warbands.GetWarriorsAsync(warband.Id, "en");
        var persisted = Assert.Single(roster);
        Assert.Equal("Grimjaw", persisted.Name);
        Assert.Equal(startingEquipment.Count, persisted.Equipment.Count);
    }

    /// <summary>Équipement fixe et lots d'un Franc-Tireur modifiés dans le Codex : relus tels quels, doublons et ordre
    /// compris (deux Épées fixes restent deux Épées) ; l'entrée Officielle passe en Modifiée.</summary>
    [Fact]
    public async Task SaveHiredSword_KeepsStartingEquipmentChoicesWithDuplicates_AndFlipsToModified()
    {
        var equipment = await _library.GetEquipmentItemsAsync("en");
        int Id(string officialId) => equipment.Single(e => e.OfficialId == officialId).Id;
        var pitFighter = (await _library.GetHiredSwordsAsync("en")).Single(h => h.Name == "Pit Fighter");
        var fixedGear = new List<int> { Id("equipment.sword"), Id("equipment.sword"), Id("equipment.helmet") };
        pitFighter.StartingEquipmentIds = fixedGear;
        pitFighter.StartingEquipmentChoices = [[Id("equipment.sword"), Id("equipment.sword")], [Id("equipment.double-handed-weapon")]];

        await _library.SaveHiredSwordAsync(pitFighter, "en");

        var reread = (await _library.GetHiredSwordsAsync("en")).Single(h => h.Id == pitFighter.Id);
        Assert.Equal(ContentSource.Modified, reread.Source);
        Assert.Equal(fixedGear, reread.StartingEquipmentIds);
        Assert.Equal(2, reread.StartingEquipmentChoices.Count);
        Assert.Equal([Id("equipment.sword"), Id("equipment.sword")], reread.StartingEquipmentChoices[0]);
        Assert.Equal([Id("equipment.double-handed-weapon")], reread.StartingEquipmentChoices[1]);
    }

    /// <summary>Un lot vide (ajouté dans le Codex sans objet) n'est pas enregistré ; les lots suivants se renumérotent.</summary>
    [Fact]
    public async Task SaveHiredSword_DropsEmptyLoadout_AndRenumbersTheNextOnes()
    {
        var equipment = await _library.GetEquipmentItemsAsync("en");
        int Id(string officialId) => equipment.Single(e => e.OfficialId == officialId).Id;
        var pitFighter = (await _library.GetHiredSwordsAsync("en")).Single(h => h.Name == "Pit Fighter");
        pitFighter.StartingEquipmentChoices = [[Id("equipment.sword")], [], [Id("equipment.axe")]];

        await _library.SaveHiredSwordAsync(pitFighter, "en");

        var reread = (await _library.GetHiredSwordsAsync("en")).Single(h => h.Id == pitFighter.Id);
        Assert.Equal([[Id("equipment.sword")], [Id("equipment.axe")]], reread.StartingEquipmentChoices);
        var choiceIndexes = (await _db.Connection.Table<HiredSwordEquipmentEntity>().Where(r => r.HiredSwordId == pitFighter.Id).ToListAsync())
            .Select(r => r.ChoiceIndex).Where(i => i is not null).Distinct().Order();
        Assert.Equal([0, 1], choiceIndexes);
    }

    /// <summary>Un lot de deux Épées donne bien deux Épées au Franc-Tireur engagé (l'engagement fusionnait les doublons).</summary>
    [Fact]
    public async Task RecruitHiredSword_WithTwoSwordsLoadout_CarriesTwoSwords()
    {
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", await GetReiklandersAsync());
        var equipment = await _library.GetEquipmentItemsAsync("en");
        var sword = equipment.Single(e => e.OfficialId == "equipment.sword");
        var hiredSword = (await _library.GetHiredSwordsAsync("en")).Single(h => h.Name == "Pit Fighter");
        hiredSword.StartingEquipmentIds = [];
        hiredSword.StartingEquipmentChoices = [[sword.Id, sword.Id]];

        await _warbands.RecruitHiredSwordAsync(warband.Id, hiredSword, "Grimjaw", HiredSwordLoadouts.StartingEquipment(hiredSword, 0, equipment));

        var persisted = Assert.Single(await _warbands.GetWarriorsAsync(warband.Id, "en"));
        // Une seule ligne « x2 », comme pour les doublons des Dramatis Personae (RecruitDramatisPersonaAsync).
        Assert.Equal(2, Assert.Single(persisted.Equipment, e => e.Item.Id == sword.Id).Quantity);
    }

    /// <summary>The Warlock is the one Hired Sword that's a spellcaster in its own right (Lesser Magic,
    /// not the hiring warband's own schools) - see Models.Library.HiredSword.MagicSchoolId, seeded via
    /// HiredSwords.json's magicSchoolName stub resolved against the same MagicSchools.json entry every
    /// other Lesser Magic spellcaster shares.</summary>
    [Fact]
    public async Task Warlock_ResolvesOwnMagicSchool()
    {
        var hiredSwords = await _library.GetHiredSwordsAsync("en");
        var warlock = hiredSwords.Single(h => h.Name == "Warlock");

        Assert.NotNull(warlock.MagicSchool);
        Assert.Equal("Lesser Magic", warlock.MagicSchool!.Name);

        var pitFighter = hiredSwords.Single(h => h.Name == "Pit Fighter");
        Assert.Null(pitFighter.MagicSchool);
    }

    /// <summary>Regression test for a real bug: GetWarriorsAsync used to resolve each carried
    /// EquipmentItem via a minimal FindAsync+ToModel(translations) call, leaving SpecialRules (and
    /// restrictions) empty for every already-recruited warrior's equipment - invisible until the
    /// warband-detail chip dialogs started actually displaying them.</summary>
    /// <summary>Un guerrier passé à l'adversaire pour cette bataille ne compte pas : même valeur dans la liste que sur la fiche.</summary>
    [Fact]
    public async Task WarbandRating_HostileWarrior_NotCounted()
    {
        var archetype = (await _library.GetWarbandArchetypesAsync("en")).First();
        var warband = await _warbands.CreateWarbandAsync("Rating", archetype);
        var type = (await _library.GetWarriorArchetypesAsync(archetype.Id, "en")).First(a => !a.IsHero);
        await _warbands.RecruitWarriorAsync(warband.Id, type, "Loyal");
        var before = await _warbands.GetWarbandRatingAsync(warband.Id);
        var hostile = await _warbands.RecruitWarriorAsync(warband.Id, type, "Hostile");
        Assert.True(await _warbands.GetWarbandRatingAsync(warband.Id) > before);

        hostile.IsHostileThisBattle = true;
        await _warbands.SaveWarriorAsync(hostile);

        Assert.Equal(before, await _warbands.GetWarbandRatingAsync(warband.Id));
    }

    [Fact]
    public async Task RecruitedWarrior_CarriedEquipment_HasSpecialRulesResolved()
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);
        var captainArchetype = (await _library.GetWarriorArchetypesAsync(warbandArchetype.Id, "en")).First();
        var recruited = await _warbands.RecruitWarriorAsync(warband.Id, captainArchetype, "Otto");

        var equipmentWithRule = (await _library.GetEquipmentItemsAsync("en")).First(i => i.SpecialRules.Count > 0);
        await _warbands.AddWarriorEquipmentAsync(recruited.Id, equipmentWithRule);

        var roster = await _warbands.GetWarriorsAsync(warband.Id, "en");
        var warrior = Assert.Single(roster);
        var carried = Assert.Single(warrior.Equipment);
        Assert.NotEmpty(carried.Item.SpecialRules);
    }

    /// <summary>Photo de la figurine (Warrior.PhotoPath) : le chemin relatif renvoyé par WarriorPhotoStore
    /// est persisté par SaveWarriorAsync et relu tel quel par GetWarriorsAsync, et supprimer le guerrier
    /// supprime aussi son fichier - toutes les suppressions (fiche, Fin de Partie, bande entière) passent
    /// par DeleteWarriorAsync.</summary>
    [Fact]
    public async Task WarriorPhoto_IsPersisted_AndDeletedWithWarrior()
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);
        var captainArchetype = (await _library.GetWarriorArchetypesAsync(warbandArchetype.Id, "en")).First();
        var recruited = await _warbands.RecruitWarriorAsync(warband.Id, captainArchetype, "Otto");

        using var image = new MemoryStream([0xFF, 0xD8, 0xFF, 0xD9]);
        recruited.PhotoPath = await _photos.SaveAsync(image, ".JPG");
        await _warbands.SaveWarriorAsync(recruited);

        var reloaded = Assert.Single(await _warbands.GetWarriorsAsync(warband.Id, "en"));
        Assert.Equal(recruited.PhotoPath, reloaded.PhotoPath);
        Assert.StartsWith(WarriorPhotoStore.FolderName + "/", reloaded.PhotoPath);
        Assert.EndsWith(".jpg", reloaded.PhotoPath);
        var file = _photos.GetExistingFullPath(reloaded.PhotoPath);
        Assert.NotNull(file);

        await _warbands.DeleteWarbandAsync(warband.Id);

        Assert.False(File.Exists(file));
    }

    /// <summary>Une bande et ses données (Historique, Réserve, délais de Dramatis Personae), une autre bande
    /// remplie pareil pour vérifier qu'on ne touche qu'à la bonne.</summary>
    private async Task<(Warband Warband, Warrior Warrior)> WarbandWithDataAsync(string name)
    {
        var archetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync(name, archetype);
        var warrior = await _warbands.RecruitWarriorAsync(warband.Id, (await _library.GetWarriorArchetypesAsync(archetype.Id, "en")).First(), "Otto");
        var sword = (await _library.GetEquipmentItemsAsync("en")).First();
        await _warbands.AddWarbandEquipmentAsync(warband.Id, sword);
        await _warbands.AddWarriorEquipmentAsync(warrior.Id, sword);
        await _warbands.AddHistoryEntryAsync(warband.Id, "Victory.");
        await _warbands.AddDramatisPersonaCooldownAsync(warband.Id, 1);
        return (warband, warrior);
    }

    private async Task<int> PlayedRowsAsync(int warbandId, int warriorId) =>
        await _db.Connection.Table<HistoryEntryEntity>().Where(r => r.WarbandId == warbandId).CountAsync()
        + await _db.Connection.Table<WarbandEquipmentEntity>().Where(r => r.WarbandId == warbandId).CountAsync()
        + await _db.Connection.Table<WarbandDramatisPersonaCooldownEntity>().Where(r => r.WarbandId == warbandId).CountAsync()
        + await _db.Connection.Table<WarriorEntity>().Where(r => r.WarbandId == warbandId).CountAsync()
        + await _db.Connection.Table<WarriorEquipmentEntity>().Where(r => r.WarriorId == warriorId).CountAsync();

    [Fact]
    public async Task DeleteWarband_RemovesItsHistoryReserveAndCooldowns_Only()
    {
        var (deleted, deletedWarrior) = await WarbandWithDataAsync("The Bleeding Roses");
        var (kept, keptWarrior) = await WarbandWithDataAsync("The Grey Wolves");
        var keptRows = await PlayedRowsAsync(kept.Id, keptWarrior.Id);

        await _warbands.DeleteWarbandAsync(deleted.Id);

        Assert.Equal(0, await PlayedRowsAsync(deleted.Id, deletedWarrior.Id));
        Assert.Equal(keptRows, await PlayedRowsAsync(kept.Id, keptWarrior.Id));
    }

    /// <summary>Bases d'avant le correctif : la bande supprimée avait laissé ses lignes, retirées au lancement.</summary>
    [Fact]
    public async Task Repair_RemovesRowsOfAlreadyDeletedWarbands_Only()
    {
        var (deleted, deletedWarrior) = await WarbandWithDataAsync("The Bleeding Roses");
        var (kept, keptWarrior) = await WarbandWithDataAsync("The Grey Wolves");
        var keptRows = await PlayedRowsAsync(kept.Id, keptWarrior.Id);
        await _db.Connection.DeleteAsync<WarbandEntity>(deleted.Id);      // l'ancienne suppression,
        await _db.Connection.DeleteAsync<WarriorEntity>(deletedWarrior.Id); // sans les lignes rattachées

        await _db.RemoveOrphanedPlayedDataAsync();

        Assert.Equal(0, await PlayedRowsAsync(deleted.Id, deletedWarrior.Id));
        Assert.Equal(keptRows, await PlayedRowsAsync(kept.Id, keptWarrior.Id));
    }

    /// <summary>Enregistrement de la Fin de partie (RunInTransactionAsync) : une exception au milieu annule
    /// toutes les écritures déjà faites, y compris un guerrier supprimé dont la photo doit rester sur le disque.</summary>
    [Fact]
    public async Task RunInTransaction_Failure_RollsBackEveryWrite_AndKeepsPhoto()
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);
        var captainArchetype = (await _library.GetWarriorArchetypesAsync(warbandArchetype.Id, "en")).First();
        var otto = await _warbands.RecruitWarriorAsync(warband.Id, captainArchetype, "Otto");
        using var image = new MemoryStream([0xFF, 0xD8, 0xFF, 0xD9]);
        otto.PhotoPath = await _photos.SaveAsync(image, ".jpg");
        await _warbands.SaveWarriorAsync(otto);
        var photo = _photos.GetExistingFullPath(otto.PhotoPath);
        var treasury = warband.Treasury;

        await Assert.ThrowsAsync<InvalidOperationException>(() => _warbands.RunInTransactionAsync(async () =>
        {
            warband.Treasury += 50;
            warband.GameInProgress = false;
            await _warbands.SaveWarbandAsync(warband);
            await _warbands.AddHistoryEntryAsync(warband.Id, "Victory.");
            await _warbands.DeleteWarriorAsync(otto.Id);
            await _warbands.RecruitWarriorAsync(warband.Id, captainArchetype, "Ulrich");
            throw new InvalidOperationException("boom");
        }));

        var reloaded = await _warbands.GetWarbandAsync(warband.Id);
        Assert.Equal(treasury, reloaded!.Treasury);
        Assert.Equal("Otto", Assert.Single(await _warbands.GetWarriorsAsync(warband.Id, "en")).Name);
        Assert.Empty(await _warbands.GetHistoryEntriesAsync(warband.Id));
        Assert.True(File.Exists(photo));

        // Validée, la même suppression efface bien la photo, après le COMMIT.
        await _warbands.RunInTransactionAsync(() => _warbands.DeleteWarriorAsync(otto.Id));
        Assert.Empty(await _warbands.GetWarriorsAsync(warband.Id, "en"));
        Assert.False(File.Exists(photo));
    }

    // --- Ennemis hors de combat (compteur de la partie en cours) ---

    [Fact]
    public async Task EnemiesOutOfAction_CountedPerWarrior_KeptByAFullSave_ResetForTheWarbandOnly()
    {
        var archetype = await GetReiklandersAsync();
        var captain = (await _library.GetWarriorArchetypesAsync(archetype.Id, "en")).First(a => a.IsLeader);
        var warband = await _warbands.CreateWarbandAsync("Une", archetype);
        var other = await _warbands.CreateWarbandAsync("Autre", archetype);
        var otto = await _warbands.RecruitWarriorAsync(warband.Id, captain, "Otto");
        var karl = await _warbands.RecruitWarriorAsync(other.Id, captain, "Karl");
        async Task<Warrior> ReadAsync(Warband band) => Assert.Single(await _warbands.GetWarriorsAsync(band.Id, "en"));
        // Colonne ajoutée par la mise à jour : vide pour un guerrier déjà recruté.
        await _db.Connection.ExecuteAsync("UPDATE WarriorEntity SET EnemiesOutOfAction = NULL WHERE Id = ?", otto.Id);

        await _warbands.AddEnemiesOutOfActionAsync(otto.Id, 1);
        await _warbands.AddEnemiesOutOfActionAsync(otto.Id, 1);
        await _warbands.AddEnemiesOutOfActionAsync(otto.Id, -1);
        await _warbands.AddEnemiesOutOfActionAsync(otto.Id, 1);
        await _warbands.AddEnemiesOutOfActionAsync(karl.Id, 3);
        await _warbands.SaveWarriorAsync(await ReadAsync(warband));

        Assert.Equal((2, 3), ((await ReadAsync(warband)).EnemiesOutOfAction, (await ReadAsync(other)).EnemiesOutOfAction));

        await _warbands.ResetEnemiesOutOfActionAsync(warband.Id);
        Assert.Equal((0, 3), ((await ReadAsync(warband)).EnemiesOutOfAction, (await ReadAsync(other)).EnemiesOutOfAction));
    }

    // --- Duo de Dramatis Personae (partenaire choisi dans le Codex, 2026-11-14) ---------------------------------

    private async Task<(DramatisPersona Marquand, DramatisPersona Ulli, DramatisPersona Other)> PersonaeAsync()
    {
        var all = await _library.GetDramatisPersonaeAsync("en");
        var marquand = all.Single(p => p.OfficialId == "persona.marquand-volker");
        var ulli = all.Single(p => p.OfficialId == "persona.ulli-leitpold");
        var other = all.First(p => p.PairedWithDramatisPersonaId is null && p.Id != marquand.Id && p.Id != ulli.Id);
        return (marquand, ulli, other);
    }

    private async Task<DramatisPersona> PersonaAsync(int id) => (await _library.GetDramatisPersonaeAsync("en")).Single(p => p.Id == id);

    // --- « Une Poignée d'Or » portée par d'autres personnages (2026-11-14) ---------------------------------------

    private async Task<int> FistfulOfCrownsRuleIdAsync() =>
        (await _library.GetSpecialRulesAsync("en")).Single(r => r.OfficialId == OfficialIds.FistfulOfCrownsRule).Id;

    [Fact]
    public async Task FistfulOfCrowns_OfficialCatalog_IsOneDuo_MarquandFirst()
    {
        var (marquand, ulli, _) = await PersonaeAsync();

        var groups = FistfulOfCrownsRules.Groups(await _library.GetDramatisPersonaeAsync("en"), await FistfulOfCrownsRuleIdAsync());

        var group = Assert.Single(groups);
        Assert.Equal(marquand.Id, group.Primary.Id);
        Assert.Equal(ulli.Id, group.Partner?.Id);
    }

    [Fact]
    public async Task FistfulOfCrowns_RuleGivenToALonePersona_AddsASoloGroup()
    {
        var (marquand, _, other) = await PersonaeAsync();
        var ruleId = await FistfulOfCrownsRuleIdAsync();
        other.SpecialRules.Add((await _library.GetSpecialRulesAsync("en")).Single(r => r.Id == ruleId));
        await _library.SaveDramatisPersonaAsync(other, "en");

        var groups = FistfulOfCrownsRules.Groups(await _library.GetDramatisPersonaeAsync("en"), ruleId);

        Assert.Equal(2, groups.Count);
        Assert.Contains(groups, g => g.Primary.Id == marquand.Id && g.Partner is not null);
        var solo = Assert.Single(groups, g => g.Primary.Id == other.Id);
        Assert.Null(solo.Partner);
        Assert.Equal(other.Name, solo.DisplayName);
    }

    [Fact]
    public async Task DramatisPersonaPartner_OfficialDuo_IsSymmetric_WithUlliHidden()
    {
        var (marquand, ulli, _) = await PersonaeAsync();

        Assert.Equal(ulli.Id, marquand.PairedWithDramatisPersonaId);
        Assert.Equal(marquand.Id, ulli.PairedWithDramatisPersonaId);
        Assert.False(marquand.IsHiddenFromSearchPicker);
        Assert.True(ulli.IsHiddenFromSearchPicker);
    }

    [Fact]
    public async Task DramatisPersonaPartner_NewPartner_LinksBothWays_AndUnlinksTheOldOne()
    {
        var (marquand, ulli, other) = await PersonaeAsync();

        marquand.PairedWithDramatisPersonaId = other.Id;
        marquand.PairDescription = "A new duo.";
        await _library.SaveDramatisPersonaAsync(marquand, "en");

        var newPartner = await PersonaAsync(other.Id);
        Assert.Equal(marquand.Id, newPartner.PairedWithDramatisPersonaId);
        Assert.True(newPartner.IsHiddenFromSearchPicker);
        Assert.Equal(ContentSource.Modified, newPartner.Source);

        var formerPartner = await PersonaAsync(ulli.Id);
        Assert.Null(formerPartner.PairedWithDramatisPersonaId);
        Assert.False(formerPartner.IsHiddenFromSearchPicker);

        var reloaded = await PersonaAsync(marquand.Id);
        Assert.False(reloaded.IsHiddenFromSearchPicker);
        Assert.Equal("A new duo.", reloaded.PairDescription);
    }

    [Fact]
    public async Task DramatisPersonaPartner_Removed_BothBecomeVisibleSingles()
    {
        var (marquand, ulli, _) = await PersonaeAsync();

        ulli.PairedWithDramatisPersonaId = null;
        await _library.SaveDramatisPersonaAsync(ulli, "en");

        var u = await PersonaAsync(ulli.Id);
        var m = await PersonaAsync(marquand.Id);
        Assert.Null(u.PairedWithDramatisPersonaId);
        Assert.False(u.IsHiddenFromSearchPicker);
        Assert.Null(m.PairedWithDramatisPersonaId);
        Assert.False(m.IsHiddenFromSearchPicker);
        Assert.Null(m.PairDescription);
    }

    [Fact]
    public async Task DramatisPersonaPartner_EditingTheHiddenHalf_KeepsTheRoles()
    {
        var (marquand, ulli, _) = await PersonaeAsync();

        ulli.Name = "Ulli the Bold";
        await _library.SaveDramatisPersonaAsync(ulli, "en");

        var u = await PersonaAsync(ulli.Id);
        var m = await PersonaAsync(marquand.Id);
        Assert.True(u.IsHiddenFromSearchPicker);
        Assert.False(m.IsHiddenFromSearchPicker);
        Assert.Equal(marquand.Id, u.PairedWithDramatisPersonaId);
        Assert.Equal(ulli.Id, m.PairedWithDramatisPersonaId);
        Assert.False(string.IsNullOrWhiteSpace(m.PairDescription));
    }

    /// <summary>Garde-fou de WarriorPhotoStore.Delete : un PhotoPath qui sortirait du dossier des photos
    /// (base modifiée à la main) ne doit jamais effacer un autre fichier.</summary>
    [Fact]
    public void WarriorPhotoStore_Delete_IgnoresPathsOutsidePhotoFolder()
    {
        Directory.CreateDirectory(_photoRoot);
        var outside = Path.Combine(_photoRoot, "keep.txt");
        File.WriteAllText(outside, "x");

        _photos.Delete("warrior-photos/../keep.txt");

        Assert.True(File.Exists(outside));
    }

    /// <summary>Bertha's own catalogue entry lists "Sigmarite Warhammer" twice in
    /// DramatisPersonae.json.startingEquipmentNames (she carries two) - locks in the 2026-09-01 fix
    /// (user report: "j'ai pas réussi à le gérer") for two distinct bugs found together: (1) the
    /// EquipmentItemId resolution used to go through EquipmentItem.Where(id-list.Contains(...)), which
    /// silently collapsed the duplicate since it iterates the catalog, never the id list twice; (2) even
    /// with the id preserved twice, RecruitDramatisPersonaAsync used to insert one WarriorEquipment row
    /// per occurrence instead of a single row with Quantity=2. Both fixed together: a single row,
    /// Quantity=2, "Sigmarite Warhammer x2" (see WarriorEquipment.NameDisplay's own quantity suffix, also
    /// new this pass).</summary>
    [Fact]
    public async Task RecruitingBertha_ConsolidatesDuplicateStartingEquipmentIntoOneQuantityTwoRow()
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);

        var bertha = (await _library.GetDramatisPersonaeAsync("en")).Single(p => p.Name.StartsWith("Bertha"));
        var allEquipment = await _library.GetEquipmentItemsAsync("en");
        // Même résolution que l'appelant réel (WarbandDetailViewModel.EndOfGame.ApplyRareItemSearchAsync) -
        // par id, pas par Where(catalog).Contains(ids), pour préserver les doublons.
        var startingEquipment = bertha.StartingEquipmentIds.Select(id => allEquipment.First(e => e.Id == id)).ToList();
        Assert.Equal(2, startingEquipment.Count(e => e.Name == "Sigmarite Warhammer"));

        var recruited = await _warbands.RecruitDramatisPersonaAsync(warband.Id, bertha, "Bertha", startingEquipment, bertha.Skills);

        var roster = await _warbands.GetWarriorsAsync(warband.Id, "en");
        var warrior = Assert.Single(roster, w => w.Id == recruited.Id);
        var warhammer = Assert.Single(warrior.Equipment, e => e.Item.Name == "Sigmarite Warhammer");
        Assert.Equal(2, warhammer.Quantity);
        Assert.Equal("Sigmarite Warhammer x2", warhammer.NameDisplay);
        Assert.Equal(4, warrior.Equipment.Count); // Warhammer(x2)/Gromril Armour/Blessed Water/Holy Relic - 4 distinct rows, not 5.
    }

    /// <summary>Bertha seedée avec un seul Marteau de Sigmarite, avant que son entrée JSON n'en porte deux (2026-09-01) :
    /// la synchro au démarrage rétablit ses deux lignes d'équipement.</summary>
    [Fact]
    public async Task DramatisPersonaEquipment_StaleFromBeforeADuplicateWasAdded_IsRepairedByOfficialContentSync()
    {
        await _db.Initialization;

        var bertha = (await _library.GetDramatisPersonaeAsync("en")).Single(p => p.Name.StartsWith("Bertha"));
        var allEquipment = await _library.GetEquipmentItemsAsync("en");
        var warhammerId = allEquipment.Single(e => e.Name == "Sigmarite Warhammer").Id;

        // Simule une base seedée AVANT l'ajout du doublon dans DramatisPersonae.json : ne garder qu'UNE
        // seule ligne DramatisPersonaEquipmentEntity pour le Marteau de Sigmarite (au lieu de 2).
        var warhammerRows = await _db.Connection.Table<DramatisPersonaEquipmentEntity>()
            .Where(r => r.DramatisPersonaId == bertha.Id && r.EquipmentItemId == warhammerId).ToListAsync();
        Assert.Equal(2, warhammerRows.Count);
        await _db.Connection.DeleteAsync(warhammerRows[0]);

        var reopenedDb = await ReopenBehindOfficialContentAsync();
        var reopenedLibrary = new LibraryService(reopenedDb);

        var reopenedBertha = (await reopenedLibrary.GetDramatisPersonaeAsync("en")).Single(p => p.Name.StartsWith("Bertha"));
        Assert.Equal(2, reopenedBertha.StartingEquipmentIds.Count(id => id == warhammerId));

        await reopenedDb.Connection.CloseAsync();
    }

    /// <summary>Johann seedé avant l'arrivée de son paiement alternatif (AlternativePaymentItemId null) : la synchro
    /// au démarrage le renseigne.</summary>
    [Fact]
    public async Task DramatisPersonaAlternativePaymentItem_StaleFromBeforeItExisted_IsRepairedByOfficialContentSync()
    {
        await _db.Initialization;

        var johann = (await _library.GetDramatisPersonaeAsync("en")).Single(p => p.Name.StartsWith("Johann"));
        Assert.NotNull(johann.AlternativePaymentItemId);

        // Simule une base seedée AVANT l'ajout du champ - efface la valeur déjà résolue.
        var entity = await _db.Connection.FindAsync<DramatisPersonaEntity>(johann.Id);
        entity.AlternativePaymentItemId = null;
        await _db.Connection.UpdateAsync(entity);

        var reopenedDb = await ReopenBehindOfficialContentAsync();
        var reopenedLibrary = new LibraryService(reopenedDb);

        var reopenedJohann = (await reopenedLibrary.GetDramatisPersonaeAsync("en")).Single(p => p.Name.StartsWith("Johann"));
        Assert.Equal("Crimson Shade", reopenedJohann.AlternativePaymentItem?.Name);

        await reopenedDb.Connection.CloseAsync();
    }

    /// <summary>Marquand/Ulli seedés avant les champs de duo (PairedWithDramatisPersonaId/IsHiddenFromSearchPicker) :
    /// la synchro au démarrage les renseigne, référence croisée comprise.</summary>
    [Fact]
    public async Task DramatisPersonaPairing_StaleFromBeforeItExisted_IsRepairedByOfficialContentSync()
    {
        await _db.Initialization;

        var marquand = (await _library.GetDramatisPersonaeAsync("en")).Single(p => p.Name == "Marquand Volker");
        var ulli = (await _library.GetDramatisPersonaeAsync("en")).Single(p => p.Name == "Ulli Leitpold");

        // Simule une base seedée AVANT l'ajout des champs - efface les valeurs déjà résolues.
        var marquandEntity = await _db.Connection.FindAsync<DramatisPersonaEntity>(marquand.Id);
        marquandEntity.PairedWithDramatisPersonaId = null;
        await _db.Connection.UpdateAsync(marquandEntity);
        var ulliEntity = await _db.Connection.FindAsync<DramatisPersonaEntity>(ulli.Id);
        ulliEntity.PairedWithDramatisPersonaId = null;
        ulliEntity.IsHiddenFromSearchPicker = false;
        await _db.Connection.UpdateAsync(ulliEntity);

        var reopenedDb = await ReopenBehindOfficialContentAsync();
        var reopenedLibrary = new LibraryService(reopenedDb);

        var reopenedPersonae = await reopenedLibrary.GetDramatisPersonaeAsync("en");
        var reopenedMarquand = reopenedPersonae.Single(p => p.Name == "Marquand Volker");
        var reopenedUlli = reopenedPersonae.Single(p => p.Name == "Ulli Leitpold");
        Assert.Equal("Ulli Leitpold", reopenedMarquand.PairedWithDramatisPersona?.Name);
        Assert.Equal("Marquand Volker", reopenedUlli.PairedWithDramatisPersona?.Name);
        Assert.True(reopenedUlli.IsHiddenFromSearchPicker);

        await reopenedDb.Connection.CloseAsync();
    }

    /// <summary>"A Fistful of Crowns" ajoutée à Marquand après un premier seed : la synchro au démarrage rajoute le
    /// lien sans perdre "Inseparable".</summary>
    [Fact]
    public async Task DramatisPersonaSpecialRule_AddedAfterADatabaseWasAlreadySeeded_IsRepairedByOfficialContentSync()
    {
        await _db.Initialization;

        var marquand = (await _library.GetDramatisPersonaeAsync("en")).Single(p => p.Name == "Marquand Volker");
        Assert.Equal(2, marquand.SpecialRules.Count);

        // Simule une base seedée AVANT l'ajout de la règle - retire uniquement son lien de jointure,
        // laisse "Inseparable" intact.
        var staleLinks = await _db.Connection.Table<DramatisPersonaSpecialRuleEntity>()
            .Where(l => l.DramatisPersonaId == marquand.Id).ToListAsync();
        var fistfulLink = staleLinks.Single(l => l.SpecialRuleId == marquand.SpecialRules.Single(r => r.Name == "A Fistful of Crowns").Id);
        await _db.Connection.DeleteAsync(fistfulLink);

        var reopenedDb = await ReopenBehindOfficialContentAsync();
        var reopenedLibrary = new LibraryService(reopenedDb);

        var reopenedMarquand = (await reopenedLibrary.GetDramatisPersonaeAsync("en")).Single(p => p.Name == "Marquand Volker");
        Assert.Equal(new[] { "A Fistful of Crowns", "Inseparable" }, reopenedMarquand.SpecialRules.Select(r => r.Name).OrderBy(n => n));

        await reopenedDb.Connection.CloseAsync();
    }

    /// <summary>Description périmée et PairDescription absente (base d'avant le 2026-09-01) : la synchro au démarrage
    /// recopie les deux textes.</summary>
    [Fact]
    public async Task DramatisPersonaDescriptions_StaleOrMissing_AreRepairedByOfficialContentSync()
    {
        await _db.Initialization;

        var marquand = (await _library.GetDramatisPersonaeAsync("en")).Single(p => p.Name == "Marquand Volker");
        var marquandEntity = await _db.Connection.FindAsync<DramatisPersonaEntity>(marquand.Id);
        var staleDescKey = marquandEntity.DescriptionKey!;
        var staleTranslation = await _db.Connection.Table<TranslationEntity>()
            .Where(t => t.Key == staleDescKey && t.LanguageCode == "en").FirstAsync();
        staleTranslation.Value = "stale placeholder bio";
        await _db.Connection.UpdateAsync(staleTranslation);
        marquandEntity.PairDescriptionKey = null;
        await _db.Connection.UpdateAsync(marquandEntity);

        var reopenedDb = await ReopenBehindOfficialContentAsync();
        var reopenedLibrary = new LibraryService(reopenedDb);

        var reopenedMarquand = (await reopenedLibrary.GetDramatisPersonaeAsync("en")).Single(p => p.Name == "Marquand Volker");
        Assert.Contains("mercenary and assassin", reopenedMarquand.Description);
        Assert.NotNull(reopenedMarquand.PairDescription);
        Assert.Contains("Marquand Volker and Ulli Leitpold", reopenedMarquand.PairDescription);

        await reopenedDb.Connection.CloseAsync();
    }

    /// <summary>"Dagger (Johann)" ajoutée à Equipment.json après un premier seed : la synchro au démarrage l'insère,
    /// avec sa règle Parade.</summary>
    [Fact]
    public async Task NewEquipmentItem_AddedAfterADatabaseWasAlreadySeeded_IsRepairedByOfficialContentSync()
    {
        await _db.Initialization;

        var johannDagger = (await _library.GetEquipmentItemsAsync("en")).Single(e => e.Name == "Dagger (Johann)");

        // Simule une base seedée AVANT l'ajout de "Dagger (Johann)" à Equipment.json : supprime la ligne
        // (+ sa règle Parade attachée) comme si elle n'avait jamais existé.
        await _db.Connection.ExecuteAsync("DELETE FROM EquipmentItemSpecialRuleEntity WHERE EquipmentItemId = ?", johannDagger.Id);
        await _db.Connection.DeleteAsync<EquipmentItemEntity>(johannDagger.Id);

        var reopenedDb = await ReopenBehindOfficialContentAsync();
        var reopenedLibrary = new LibraryService(reopenedDb);

        var reopenedDagger = Assert.Single(await reopenedLibrary.GetEquipmentItemsAsync("en"), e => e.Name == "Dagger (Johann)");
        Assert.True(reopenedDagger.IsUniqueArtefact);
        Assert.Equal(0, reopenedDagger.Cost);
        Assert.Contains(reopenedDagger.SpecialRules, r => r.Name == "Parry (Sword)");

        await reopenedDb.Connection.CloseAsync();
    }

    /// <summary>Bâton de Nicodemus seedé avant l'ajout de Concussion/Parry (Buckler) : la synchro au démarrage
    /// rétablit ses trois règles.</summary>
    [Fact]
    public async Task EquipmentItemSpecialRules_StaleFromBeforeTheyWereAdded_AreRepairedByOfficialContentSync()
    {
        await _db.Initialization;

        var staff = (await _library.GetEquipmentItemsAsync("en")).Single(e => e.Name == "Wizard's Staff (Nicodemus)");
        Assert.Equal(3, staff.SpecialRules.Count);

        // Simule une base seedée AVANT l'ajout de Concussion/Parry (Buckler) : ne garder que "Two-Handed
        // Grip" (sa règle d'origine).
        var twoHandedGripRule = staff.SpecialRules.Single(r => r.Name == "Two-Handed Grip");
        await _db.Connection.ExecuteAsync(
            "DELETE FROM EquipmentItemSpecialRuleEntity WHERE EquipmentItemId = ? AND SpecialRuleId != ?", staff.Id, twoHandedGripRule.Id);

        var reopenedDb = await ReopenBehindOfficialContentAsync();
        var reopenedLibrary = new LibraryService(reopenedDb);

        var reopenedStaff = (await reopenedLibrary.GetEquipmentItemsAsync("en")).Single(e => e.Name == "Wizard's Staff (Nicodemus)");
        Assert.Equal(new[] { "Concussion", "Parry (Buckler)", "Two-Handed Grip" },
            reopenedStaff.SpecialRules.Select(r => r.Name).OrderBy(n => n));

        await reopenedDb.Connection.CloseAsync();
    }

    /// <summary>Shrine's blessing (see ExplorationOutcome.GrantsWeaponBlessing) attaches "Blessed
    /// Weapon" via WarriorEquipment.BlessingRule - a SEPARATE slot from MaterialRule (Gromril/Ithilmar/
    /// Ornate), confirmed by the user 2026-08-21: a weapon already in Gromril that also gets blessed
    /// keeps BOTH, shown as "(G, B)" rather than the blessing overwriting the material.</summary>
    [Fact]
    public async Task BlessedWeapon_CoexistsWithExistingMaterialRule()
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);
        var captainArchetype = (await _library.GetWarriorArchetypesAsync(warbandArchetype.Id, "en")).First();
        var recruited = await _warbands.RecruitWarriorAsync(warband.Id, captainArchetype, "Otto");

        var axe = (await _library.GetEquipmentItemsAsync("en")).First(i => i.Name == "Axe");
        var gromril = (await _library.GetSpecialRulesAsync("en")).Single(r => r.Name == "Gromril Weapon");
        var blessed = (await _library.GetSpecialRulesAsync("en")).Single(r => r.Name == "Blessed Weapon");

        var carried = await _warbands.AddWarriorEquipmentAsync(recruited.Id, axe, materialRule: gromril);
        await _warbands.SetWarriorEquipmentBlessingRuleAsync(carried.Id, blessed.Id);

        var roster = await _warbands.GetWarriorsAsync(warband.Id, "en");
        var reloaded = Assert.Single(Assert.Single(roster).Equipment);
        Assert.Equal("Gromril Weapon", reloaded.MaterialRule?.Name);
        Assert.Equal("Blessed Weapon", reloaded.BlessingRule?.Name);
        Assert.Equal("Axe (G, B)", reloaded.NameDisplay);
    }

    /// <summary>Équiper un groupe d'Hommes de main depuis la réserve (décision du 2026-11-11) : un exemplaire
    /// identique par modèle, pris sur plusieurs lignes si besoin ; un Héros garde la ligne entière.</summary>
    private async Task<(Core.Models.Warband Warband, Core.Models.Warrior Group, EquipmentItem Axe)> GroupWithStashAsync(int headCount)
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);
        var henchmanArchetype = (await _library.GetWarriorArchetypesAsync(warbandArchetype.Id, "en")).First(a => !a.IsHero);
        var group = await _warbands.RecruitWarriorAsync(warband.Id, henchmanArchetype, "Reik Blades", headCount);
        var axe = (await _library.GetEquipmentItemsAsync("en")).First(i => i.Name == "Axe");
        return (warband, group, axe);
    }

    [Fact]
    public async Task EquipStashItem_HenchmanGroup_TakesOneCopyPerModelAcrossRows()
    {
        var (warband, group, axe) = await GroupWithStashAsync(3);
        var first = await _warbands.AddWarbandEquipmentAsync(warband.Id, axe, quantity: 2);
        await _warbands.AddWarbandEquipmentAsync(warband.Id, axe);

        var carried = await _warbands.EquipWarbandItemToWarriorAsync(first.Id, group.Id);

        Assert.NotNull(carried);
        Assert.Empty(await _warbands.GetWarbandEquipmentAsync(warband.Id, "en"));
        var row = Assert.Single(Assert.Single(await _warbands.GetWarriorsAsync(warband.Id, "en")).Equipment);
        Assert.Equal(1, row.Quantity); // quantité PAR MODÈLE
    }

    [Fact]
    public async Task EquipStashItem_HenchmanGroup_NotEnoughCopies_ChangesNothing()
    {
        var (warband, group, axe) = await GroupWithStashAsync(3);
        var gromril = (await _library.GetSpecialRulesAsync("en")).Single(r => r.Name == "Gromril Weapon");
        var first = await _warbands.AddWarbandEquipmentAsync(warband.Id, axe, quantity: 2);
        await _warbands.AddWarbandEquipmentAsync(warband.Id, axe, materialRule: gromril); // pas identique : ne compte pas

        var carried = await _warbands.EquipWarbandItemToWarriorAsync(first.Id, group.Id);

        Assert.Null(carried);
        Assert.Equal(3, (await _warbands.GetWarbandEquipmentAsync(warband.Id, "en")).Sum(e => e.Quantity));
        Assert.Empty(Assert.Single(await _warbands.GetWarriorsAsync(warband.Id, "en")).Equipment);
    }

    [Fact]
    public async Task EquipStashItem_Hero_MovesTheWholeRow()
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);
        var captainArchetype = (await _library.GetWarriorArchetypesAsync(warbandArchetype.Id, "en")).First(a => a.IsHero);
        var captain = await _warbands.RecruitWarriorAsync(warband.Id, captainArchetype, "Otto");
        var axe = (await _library.GetEquipmentItemsAsync("en")).First(i => i.Name == "Axe");
        var stash = await _warbands.AddWarbandEquipmentAsync(warband.Id, axe, quantity: 2);

        var carried = await _warbands.EquipWarbandItemToWarriorAsync(stash.Id, captain.Id);

        Assert.Equal(2, carried!.Quantity);
        Assert.Empty(await _warbands.GetWarbandEquipmentAsync(warband.Id, "en"));
    }

    [Fact]
    public async Task EditingOfficialArchetype_FlipsSourceToModified()
    {
        var archetype = await GetReiklandersAsync();
        archetype.StartingTreasury = 600;

        await _library.SaveWarbandArchetypeAsync(archetype, "en");

        var reloaded = await GetReiklandersAsync();
        Assert.Equal(ContentSource.Modified, reloaded.Source);
        Assert.Equal(600, reloaded.StartingTreasury);
    }

    [Fact]
    public async Task DeleteWarband_CascadesToWarriorsAndEquipment()
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warband = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);
        var captainArchetype = (await _library.GetWarriorArchetypesAsync(warbandArchetype.Id, "en")).First();
        await _warbands.RecruitWarriorAsync(warband.Id, captainArchetype, "Otto");

        await _warbands.DeleteWarbandAsync(warband.Id);

        Assert.Null(await _warbands.GetWarbandAsync(warband.Id));
        Assert.Empty(await _warbands.GetWarriorsAsync(warband.Id, "en"));
    }

    [Fact]
    public async Task ExplorationResults_DuplicatedByADoubleSeed_AreBackfilledOnNextLaunch()
    {
        // Reproduit le bug trouvé le 2026-08-17 sur une base de dev existante : une seconde exécution de
        // SeedExplorationResultsAsync (hors du garde-fou normal "catalogue vide") insère un doublon pour
        // "Corpse" (2,3) avec ses propres clés de traduction jamais enregistrées dans TranslationEntity -
        // exactement le symptôme observé (nom/description affichant la clé brute au lieu du texte
        // résolu, le wizard tombant sur cette copie cassée via FirstOrDefault). Depuis le 2026-08-18,
        // ResyncExplorationResultsAsync (remplace l'ancien backfill ciblé sur ce seul symptôme) revide et
        // reseede tout le catalogue à chaque lancement plutôt que de juste dédupliquer - ce doublon
        // disparaît donc comme n'importe quel autre état périmé, plus seulement le cas des clés cassées.
        await _db.Initialization;

        var brokenDuplicate = new ExplorationResultEntity
        {
            DiceCount = 2,
            Value = 3,
            NameKey = Guid.NewGuid().ToString("N"),
            DescriptionKey = Guid.NewGuid().ToString("N"),
            Source = ContentSource.Official,
            RollsIndependently = false
        };
        await _db.Connection.InsertAsync(brokenDuplicate);
        await _db.Connection.InsertAsync(new ExplorationOutcomeEntity
        {
            ExplorationResultId = brokenDuplicate.Id,
            SubRollMin = 1,
            SubRollMax = 6,
            Kind = ExplorationOutcomeKind.Gold,
            GoldFormula = "D6"
        });

        // Rouvrir la même base de données (nouvelle instance AppDatabase sur le même fichier) rejoue
        // InitializeAsync : le garde-fou de seed ne se redéclenche pas (catalogue déjà peuplé), mais le
        // backfill tourne à chaque lancement, comme en conditions réelles au prochain démarrage de l'app.
        // La connexion _db du test reste ouverte en parallèle (SQLite autorise plusieurs connexions sur
        // le même fichier) - Dispose() la fermera normalement à la fin du test.
        var reopenedDb = new AppDatabase(_dbPath);
        await reopenedDb.Initialization;
        var reopenedLibrary = new LibraryService(reopenedDb);

        var results = await reopenedLibrary.GetExplorationResultsAsync("en");
        Assert.Equal(30, results.Count);
        var corpse = results.Single(r => r.DiceCount == 2 && r.Value == 3);
        Assert.Equal("Corpse", corpse.Name);

        await reopenedDb.Connection.CloseAsync();
    }

    /// <summary>Délai de re-recherche (2026-09-01, "on va bien s'amuser pour finaliser le duo") - voir
    /// DramatisPersona.RequiresCooldownBeforeResearch. Couvre les 3 opérations CRUD de
    /// WarbandService directement (pas le picker/le wizard, testés côté tête MAUI, hors périmètre de ce
    /// projet de tests) : Add pose un cooldown, Get le retrouve, Clear efface tout pour la bande - jamais
    /// pour une AUTRE bande (Aenur pourrait être en cooldown pour la Bande A tout en restant recherchable
    /// par la Bande B).</summary>
    [Fact]
    public async Task DramatisPersonaCooldown_AddGetClear_ScopedPerWarband()
    {
        var warbandArchetype = await GetReiklandersAsync();
        var warbandA = await _warbands.CreateWarbandAsync("The Bleeding Roses", warbandArchetype);
        var warbandB = await _warbands.CreateWarbandAsync("The Iron Fists", warbandArchetype);

        var aenur = (await _library.GetDramatisPersonaeAsync("en")).Single(p => p.Name.StartsWith("Aenur"));
        Assert.True(aenur.RequiresCooldownBeforeResearch);

        await _warbands.AddDramatisPersonaCooldownAsync(warbandA.Id, aenur.Id);

        Assert.Equal(new[] { aenur.Id }, await _warbands.GetDramatisPersonaCooldownIdsAsync(warbandA.Id));
        Assert.Empty(await _warbands.GetDramatisPersonaCooldownIdsAsync(warbandB.Id));

        await _warbands.ClearAllDramatisPersonaCooldownsAsync(warbandA.Id);
        Assert.Empty(await _warbands.GetDramatisPersonaCooldownIdsAsync(warbandA.Id));
    }

    /// <summary>Cache de lecture d'AppDatabase (2026-09-24) : une édition du catalogue doit être visible
    /// dès la lecture suivante - nom (traduction, Update ORM) comme restrictions vidées (DELETE en SQL
    /// brut sans Insert derrière, invisible pour TableChanged - voir LibraryService.
    /// ExecuteRawDeleteAsync).</summary>
    [Fact]
    public async Task EditingCatalogItem_IsVisibleImmediately_DespiteReadCache()
    {
        var item = (await _library.GetEquipmentItemsAsync("en")).First(i => i.RestrictedToWarbandArchetypeIds.Count > 0);

        item.Name = "Renamed Item";
        item.RestrictedToWarbandArchetypeIds = new List<int>();
        await _library.SaveEquipmentItemAsync(item, "en");

        var reloaded = (await _library.GetEquipmentItemsAsync("en")).Single(i => i.Id == item.Id);
        Assert.Equal("Renamed Item", reloaded.Name);
        Assert.Empty(reloaded.RestrictedToWarbandArchetypeIds);
        Assert.Equal(ContentSource.Modified, reloaded.Source);
    }

    /// <summary>Type de guerrier seedé avant RacialProfileId (0 partout) : la synchro au démarrage lui rend son
    /// profil - et, dans la même ouverture, un guerrier déjà recruté récupère ses maximums raciaux
    /// (RepairPlayedDataAsync tourne APRÈS la synchro, voir AppDatabase.InitializeAsync).</summary>
    [Fact]
    public async Task RacialProfile_MissingOnLegacyDatabase_IsRepairedByOfficialContentSync()
    {
        await _db.Initialization;
        var reiklanders = await GetReiklandersAsync();
        var captain = (await _library.GetWarriorArchetypesAsync(reiklanders.Id, "en")).First(a => a.RacialProfileId != 0);
        var expectedProfileId = captain.RacialProfileId;
        var warband = await _warbands.CreateWarbandAsync("Legacy", reiklanders);
        var warrior = await _warbands.RecruitWarriorAsync(warband.Id, captain, "Old Captain");

        // Simule une base d'avant RacialProfileId : archétype sans profil, guerrier sans maximums.
        var entity = await _db.Connection.FindAsync<WarriorArchetypeEntity>(captain.Id);
        entity.RacialProfileId = 0;
        await _db.Connection.UpdateAsync(entity);
        await _db.Connection.ExecuteAsync("UPDATE WarriorEntity SET MaxWeaponSkill = NULL WHERE Id = ?", warrior.Id);

        var reopenedDb = await ReopenBehindOfficialContentAsync();
        Assert.Equal(expectedProfileId, (await reopenedDb.Connection.FindAsync<WarriorArchetypeEntity>(captain.Id)).RacialProfileId);
        Assert.NotNull((await reopenedDb.Connection.FindAsync<WarriorEntity>(warrior.Id)).MaxWeaponSkill);
        await reopenedDb.Connection.CloseAsync();
    }

    /// <summary>Base seedée avant WarriorArchetype.MustStartWithMutation (drapeau à false partout) : la
    /// synchro au démarrage remarque le Mutant.</summary>
    [Fact]
    public async Task MustStartWithMutation_MissingOnLegacyDatabase_IsRepairedByOfficialContentSync()
    {
        await _db.Initialization;
        var cult = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.Name == "Cult of the Possessed");
        var mutant = (await _library.GetWarriorArchetypesAsync(cult.Id, "en")).Single(w => w.Name == "Mutant");

        var entity = await _db.Connection.FindAsync<WarriorArchetypeEntity>(mutant.Id);
        entity.MustStartWithMutation = false;
        await _db.Connection.UpdateAsync(entity);

        var reopenedDb = await ReopenBehindOfficialContentAsync();
        Assert.True((await reopenedDb.Connection.FindAsync<WarriorArchetypeEntity>(mutant.Id)).MustStartWithMutation);
        await reopenedDb.Connection.CloseAsync();
    }

    private async Task<Dictionary<string, int>> CatalogCountsAsync(AppDatabase db)
    {
        var counts = new Dictionary<string, int>();
        foreach (var table in new[] { "RaceEntity", "RacialProfileEntity", "WarbandArchetypeEntity", "WarriorArchetypeEntity",
                     "EquipmentItemEntity", "SpecialRuleEntity", "SkillEntity", "OfficialContentHashEntity" })
            counts[table] = await db.Connection.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {table}");
        return counts;
    }

    /// <summary>Bouton Réinitialiser des Paramètres : le catalogue revient à l'identique d'un seed neuf, sans
    /// doublon (RaceEntity n'était pas supprimée - chaque race se dupliquait et la réinitialisation échouait
    /// sur l'empreinte en double, 2026-09-28), et les parties jouées disparaissent.</summary>
    [Fact]
    public async Task Reset_RebuildsTheSameCatalog_AndDropsPlayedData()
    {
        await _db.Initialization;
        var before = await CatalogCountsAsync(_db);
        await _warbands.CreateWarbandAsync("To be wiped", await GetReiklandersAsync());

        await _db.ResetAsync();
        await _db.ResetAsync();

        Assert.Equal(before, await CatalogCountsAsync(_db));
        Assert.Empty(await _warbands.GetWarbandsAsync());
        Assert.True(await _db.IsOfficialContentUpToDateAsync());
    }

    /// <summary>Base abîmée par une réinitialisation interrompue avant ce correctif : tables vidées, races
    /// restées - le lancement suivant doit reseeder sans dupliquer les races ni échouer.</summary>
    [Fact]
    public async Task DatabaseWipedExceptRaces_ReseedsWithoutDuplicates()
    {
        await _db.Initialization;
        var before = await CatalogCountsAsync(_db);
        var tables = await _db.Connection.QueryScalarsAsync<string>(
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT IN ('RaceEntity', 'sqlite_sequence')");
        foreach (var table in tables)
            await _db.Connection.ExecuteAsync($"DELETE FROM \"{table}\"");
        await _db.Connection.CloseAsync();

        var reopened = new AppDatabase(_dbPath);
        await reopened.Initialization;

        Assert.Equal(before, await CatalogCountsAsync(reopened));
        await reopened.Connection.CloseAsync();
    }

    /// <summary>seed.db3 à jour, générée une fois pour toute la classe : sert de contenu officiel "embarqué"
    /// aux tests qui simulent une base en retard.</summary>
    private static readonly Lazy<Task<string>> FreshSeedPath = new(async () =>
    {
        var path = Path.Combine(Path.GetTempPath(), $"mordheimledger-fresh-seed-{Guid.NewGuid()}.db3");
        var seed = new AppDatabase(path);
        await seed.Initialization;
        await seed.Connection.CloseAsync();
        return path;
    });

    /// <summary>Rouvre la base comme une installation en retard sur le contenu officiel (version effacée) :
    /// le lancement synchronise depuis la seed à jour, comme dans l'appli.</summary>
    private async Task<AppDatabase> ReopenBehindOfficialContentAsync()
    {
        await _db.Connection.ExecuteAsync("DELETE FROM ContentMetaEntity");
        await _db.Connection.CloseAsync();
        var seedPath = await FreshSeedPath.Value;
        var reopened = new AppDatabase(_dbPath, () => Task.FromResult<Stream>(File.OpenRead(seedPath)));
        await reopened.Initialization;
        Assert.Null(reopened.StartupSyncError);
        return reopened;
    }

    /// <summary>Les modèles sont reconstruits à chaque appel depuis les lignes cachées - modifier un
    /// modèle renvoyé sans le sauvegarder ne doit pas fuiter dans les lectures suivantes.</summary>
    [Fact]
    public async Task MutatingReturnedModel_DoesNotLeakIntoCache()
    {
        var first = (await _library.GetEquipmentItemsAsync("en")).First();
        var originalName = first.Name;
        first.Name = "Unsaved Change";
        first.SpecialRules.Clear();

        var again = (await _library.GetEquipmentItemsAsync("en")).Single(i => i.Id == first.Id);
        Assert.Equal(originalName, again.Name);
        Assert.NotSame(first, again);
    }

    /// <summary>Base installée avant les ids stables : aucune ligne n'a d'OfficialId, user_version s'arrête à 2.
    /// Au lancement suivant, AssignOfficialIdsOnceAsync doit rendre à chaque entrée officielle exactement l'id
    /// que lui aurait donné un seed neuf - et jamais à une entrée personnalisée.</summary>
    [Fact]
    public async Task OfficialIdBridge_RestoresEveryIdOnPreIdDatabase()
    {
        await _db.Initialization;
        var tables = (await _db.Connection.QueryScalarsAsync<string>("SELECT name FROM sqlite_master WHERE type = 'table'"))
            .Where(t => _db.Connection.QueryAsync<ColumnInfo>($"PRAGMA table_info(\"{t}\")").Result.Any(c => c.name == "OfficialId"))
            // Exploration : reconstruite à chaque lancement (ids de ligne neufs), hors du pont.
            .Where(t => !t.StartsWith("Exploration") && t is not (nameof(OfficialContentHashEntity) or nameof(ContentConflictEntity))).ToList();
        async Task<List<string>> SnapshotAsync()
        {
            var rows = new List<string>();
            foreach (var t in tables)
                rows.AddRange((await _db.Connection.QueryAsync<IdRow>($"SELECT Id, OfficialId FROM \"{t}\" WHERE OfficialId IS NOT NULL"))
                    .Select(r => $"{t}:{r.Id}={r.OfficialId}"));
            return rows.OrderBy(r => r).ToList();
        }
        var expected = await SnapshotAsync();
        var custom = (await _library.GetSpecialRulesAsync("en")).First();

        foreach (var t in tables)
            await _db.Connection.ExecuteAsync($"UPDATE \"{t}\" SET OfficialId = NULL");
        await _db.Connection.ExecuteAsync("UPDATE EquipmentItemEntity SET GrantsSpecificSkillOfficialId = NULL");
        await _db.Connection.ExecuteAsync("UPDATE SpecialRuleEntity SET Source = ? WHERE Id = ?", ContentSource.Custom, custom.Id);
        await _db.Connection.ExecuteAsync("PRAGMA user_version = 2");
        await _db.Connection.CloseAsync();

        var reopened = new AppDatabase(_dbPath);
        await reopened.Initialization;
        var restored = new List<string>();
        foreach (var t in tables)
            restored.AddRange((await reopened.Connection.QueryAsync<IdRow>($"SELECT Id, OfficialId FROM \"{t}\" WHERE OfficialId IS NOT NULL"))
                .Select(r => $"{t}:{r.Id}={r.OfficialId}"));
        var grantedSkills = await reopened.Connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM EquipmentItemEntity WHERE GrantsSpecificSkillOfficialId IS NOT NULL");
        await reopened.Connection.CloseAsync();

        Assert.Equal(expected.Where(r => !r.StartsWith($"SpecialRuleEntity:{custom.Id}=")), restored.OrderBy(r => r));
        Assert.True(grantedSkills > 0);
    }

    /// <summary>Bande d'exemple de l'accueil : 3 héros + 2 groupes de 2, équipés, trésorerie diminuée du
    /// coût des recrues et de l'équipement (dague gratuite comprise, groupes payés par tête).</summary>
    [Fact]
    public async Task SampleWarband_RecruitsEquippedRosterAndSpendsTreasury()
    {
        var warband = await SampleWarband.CreateAsync(_warbands, _library, "en", "The Bleeding Roses", ["Warriors", "Marksmen"]);

        Assert.NotNull(warband);
        var archetype = await GetReiklandersAsync();
        var warriors = await _warbands.GetWarriorsAsync(warband!.Id, "en");
        Assert.Equal(5, warriors.Count);
        Assert.Equal(7, warriors.Sum(w => w.HeadCount));
        Assert.Contains(warriors, w => w.Name == "Warriors" && w.HeadCount == 2);
        Assert.All(warriors, w => Assert.NotEmpty(w.Equipment));
        // 90 + 50 + 25 + 2×35 + 2×35 = 305 couronnes dépensées.
        Assert.Equal(archetype.StartingTreasury - 305, (await _warbands.GetWarbandAsync(warband.Id))!.Treasury);
    }

    /// <summary>Effets d'une compétence modifiés dans le Codex : enregistrés tels quels, et la compétence
    /// officielle passe en Modifiée comme pour tout autre champ.</summary>
    [Fact]
    public async Task SaveSkill_PersistsEditedEffects_AndMarksOfficialSkillModified()
    {
        var streetwise = (await _library.GetSkillsAsync("en")).Single(s => s.OfficialId == "skill.academic.streetwise");
        Assert.Equal(ContentSource.Official, streetwise.Source);

        streetwise.Effects[0].Value = "+3";
        streetwise.Effects.Add(new SkillEffect { Moment = EffectMoment.Purchase, Kind = EffectKind.Reminder, Note = "House rule" });
        await _library.SaveSkillAsync(streetwise, "en");

        var reloaded = (await _library.GetSkillsAsync("en")).Single(s => s.OfficialId == "skill.academic.streetwise");
        Assert.Equal(ContentSource.Modified, reloaded.Source);
        Assert.Equal(2, reloaded.Effects.Count);
        Assert.Equal("+3", reloaded.Effects[0].Value);
        Assert.Equal("House rule", reloaded.Effects[1].Note);
    }

    private class ColumnInfo { public string name { get; set; } = ""; }
    private class IdRow { public int Id { get; set; } public string OfficialId { get; set; } = ""; }
}

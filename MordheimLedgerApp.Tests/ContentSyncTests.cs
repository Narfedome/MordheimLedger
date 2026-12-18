using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Data.Entities;
using MordheimLedgerApp.Core.Data.Entities.Library;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;

namespace MordheimLedgerApp.Tests;

/// <summary>AppDatabase.SyncOfficialContentAsync : deux bases seedées indépendamment (Id et clés de
/// traduction différents, comme une vraie base installée face à une seed.db3 plus récente). La "seed" est
/// modifiée à la main pour simuler une nouvelle version du contenu officiel.</summary>
public class ContentSyncTests : IAsyncLifetime
{
    private readonly string _seedPath = Path.Combine(Path.GetTempPath(), $"mordheimledger-seed-{Guid.NewGuid()}.db3");
    private readonly string _localPath = Path.Combine(Path.GetTempPath(), $"mordheimledger-local-{Guid.NewGuid()}.db3");
    private AppDatabase _seed = null!;
    private AppDatabase _local = null!;
    private ILibraryService _library = null!;

    public async Task InitializeAsync()
    {
        _seed = new AppDatabase(_seedPath);
        _local = new AppDatabase(_localPath);
        _library = new LibraryService(_local);
        await Task.WhenAll(_seed.Initialization, _local.Initialization);
    }

    public async Task DisposeAsync()
    {
        await _seed.Connection.CloseAsync();
        await _local.Connection.CloseAsync();
        foreach (var path in new[] { _seedPath, _localPath })
            if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>Ferme la base "seed" (la synchro l'ouvre en lecture seule) puis synchronise.</summary>
    private async Task<ContentSyncReport> SyncAsync()
    {
        await _seed.Connection.CloseAsync();
        return await _local.SyncOfficialContentAsync(_seedPath);
    }

    private static async Task<T> ByOfficialIdAsync<T>(AppDatabase db, string officialId) where T : new() =>
        (await db.Connection.QueryAsync<T>($"SELECT * FROM {typeof(T).Name} WHERE OfficialId = ?", officialId)).Single();

    private async Task<EquipmentItem> LocalItemAsync(string officialId, string languageCode = "en") =>
        (await _library.GetEquipmentItemsAsync(languageCode)).Single(i => i.OfficialId == officialId);

    private static async Task SetTranslationAsync(AppDatabase db, string key, string languageCode, string value) =>
        await db.Connection.ExecuteAsync("UPDATE TranslationEntity SET Value = ? WHERE Key = ? AND LanguageCode = ?", value, key, languageCode);

    [Fact]
    public async Task IdenticalSeed_ChangesNothing()
    {
        var report = await SyncAsync();

        Assert.False(report.HasChanges, report.ToString());
    }

    [Fact]
    public async Task OfficialRow_UpdatedInPlace_KeepsLocalId()
    {
        var before = await LocalItemAsync("equipment.axe");
        var seedAxe = await ByOfficialIdAsync<EquipmentItemEntity>(_seed, "equipment.axe");
        seedAxe.Cost = 99;
        await _seed.Connection.UpdateAsync(seedAxe);
        await SetTranslationAsync(_seed, seedAxe.NameKey, "fr", "Hache de test");

        var report = await SyncAsync();

        Assert.Equal(new ContentSyncReport(1, 0, 0, 0), report);
        var after = await LocalItemAsync("equipment.axe", "fr");
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(99, after.Cost);
        Assert.Equal("Hache de test", after.Name);
        Assert.Equal(ContentSource.Official, after.Source);
        Assert.Equal("Axe", (await LocalItemAsync("equipment.axe")).Name);
    }

    /// <summary>Une base installée avant le champ Publication reçoit la source de chaque entrée par la synchro.</summary>
    [Fact]
    public async Task InstalledBaseWithoutPublications_ReceivesThem()
    {
        var localAxe = await ByOfficialIdAsync<EquipmentItemEntity>(_local, "equipment.axe");
        localAxe.Publication = null;
        localAxe.Grade = null;
        await _local.Connection.UpdateAsync(localAxe);

        var report = await SyncAsync();

        Assert.Equal(new ContentSyncReport(1, 0, 0, 0), report);
        var after = await LocalItemAsync("equipment.axe");
        Assert.Equal("Mordheim Rulebook", after.Publication);
        Assert.Equal(PublicationGrade.Core, after.Grade);
        Assert.Equal(ContentSource.Official, after.Source);
    }

    /// <summary>Entrée modifiée par le joueur avant l'arrivée des sources : si la source est la seule nouveauté
    /// officielle, elle la reçoit sans conflit à départager et garde ses modifications.</summary>
    [Fact]
    public async Task ModifiedRowFromBeforePublications_TakesThePublication_WithoutConflict()
    {
        // Version officielle d'avant : la Hache sans source.
        var seedAxe = await ByOfficialIdAsync<EquipmentItemEntity>(_seed, "equipment.axe");
        seedAxe.Publication = null;
        seedAxe.Grade = null;
        await _seed.Connection.UpdateAsync(seedAxe);
        await SyncAsync();
        var mine = await LocalItemAsync("equipment.axe");
        mine.Cost = 7;
        await _library.SaveEquipmentItemAsync(mine, "en");
        // Nouvelle version officielle : la même Hache, avec sa source.
        var seed = new SQLite.SQLiteAsyncConnection(_seedPath);
        await seed.ExecuteAsync("UPDATE EquipmentItemEntity SET Publication = ?, Grade = ? WHERE OfficialId = ?",
            "Mordheim Rulebook", (int)PublicationGrade.Core, "equipment.axe");
        await seed.CloseAsync();

        var report = await SyncAsync();

        Assert.Equal(0, report.Conflicts);
        var after = await LocalItemAsync("equipment.axe");
        Assert.Equal(7, after.Cost);
        Assert.Equal(ContentSource.Modified, after.Source);
        Assert.Equal("Mordheim Rulebook", after.Publication);
        Assert.Equal(PublicationGrade.Core, after.Grade);
    }

    [Fact]
    public async Task NewRow_InsertedWithTranslationsAndLinks()
    {
        var nameKey = Guid.NewGuid().ToString("N");
        await _seed.Connection.InsertAsync(new TranslationEntity { Key = nameKey, LanguageCode = "en", Value = "Test Rule" });
        await _seed.Connection.InsertAsync(new TranslationEntity { Key = nameKey, LanguageCode = "fr", Value = "Règle de test" });
        var rule = new SpecialRuleEntity { NameKey = nameKey, Source = ContentSource.Official, OfficialId = "rule.test-rule" };
        await _seed.Connection.InsertAsync(rule);
        var seedAxe = await ByOfficialIdAsync<EquipmentItemEntity>(_seed, "equipment.axe");
        await _seed.Connection.InsertAsync(new EquipmentItemSpecialRuleEntity { EquipmentItemId = seedAxe.Id, SpecialRuleId = rule.Id });

        var report = await SyncAsync();

        // La règle est nouvelle ; la Hache (Officielle) change parce que sa liste de règles change.
        Assert.Equal(new ContentSyncReport(1, 1, 0, 0), report);
        var localRule = (await _library.GetSpecialRulesAsync("fr")).Single(r => r.OfficialId == "rule.test-rule");
        Assert.Equal("Règle de test", localRule.Name);
        Assert.Equal(ContentSource.Official, localRule.Source);
        Assert.Contains((await LocalItemAsync("equipment.axe")).SpecialRules, r => r.Id == localRule.Id);
    }

    [Fact]
    public async Task ModifiedRow_KeptAndFlagged_WhenOfficialChanges()
    {
        var mine = await LocalItemAsync("equipment.axe");
        mine.Cost = 7;
        await _library.SaveEquipmentItemAsync(mine, "en");
        var seedAxe = await ByOfficialIdAsync<EquipmentItemEntity>(_seed, "equipment.axe");
        seedAxe.Cost = 99;
        await _seed.Connection.UpdateAsync(seedAxe);

        var report = await SyncAsync();

        Assert.Equal(new ContentSyncReport(0, 0, 0, 1), report);
        var after = await LocalItemAsync("equipment.axe");
        Assert.Equal(7, after.Cost);
        Assert.Equal(ContentSource.Modified, after.Source);
        var conflict = Assert.Single(await _local.Connection.Table<ContentConflictEntity>().ToListAsync());
        Assert.Equal("equipment.axe", conflict.OfficialId);
        Assert.Equal(nameof(EquipmentItemEntity), conflict.TableName);
    }

    private Task<Stream> OpenSeed() => Task.FromResult<Stream>(File.OpenRead(_seedPath));

    /// <summary>Hache modifiée par le joueur (coût 7) alors que l'officielle passe à 99 : en attente de choix.</summary>
    private async Task CreateAxeConflictAsync()
    {
        var mine = await LocalItemAsync("equipment.axe");
        mine.Cost = 7;
        await _library.SaveEquipmentItemAsync(mine, "en");
        var seedAxe = await ByOfficialIdAsync<EquipmentItemEntity>(_seed, "equipment.axe");
        seedAxe.Cost = 99;
        await _seed.Connection.UpdateAsync(seedAxe);
        await SyncAsync();
    }

    [Fact]
    public async Task Conflict_ListsOnlyDifferingFields()
    {
        await CreateAxeConflictAsync();

        var conflict = Assert.Single(await _local.GetContentConflictsAsync(OpenSeed, "fr"));

        Assert.Equal("equipment.axe", conflict.OfficialId);
        Assert.Equal("Hache", conflict.Name);
        Assert.Equal(new ContentFieldDifference("Cost", "99", "7"), Assert.Single(conflict.Differences));
    }

    [Fact]
    public async Task Conflict_TakeOfficial_RewritesRowAsOfficial()
    {
        await CreateAxeConflictAsync();
        var id = (await LocalItemAsync("equipment.axe")).Id;

        await _local.ResolveContentConflictAsync("equipment.axe", takeOfficial: true, OpenSeed);

        var axe = await LocalItemAsync("equipment.axe");
        Assert.Equal(id, axe.Id);
        Assert.Equal(99, axe.Cost);
        Assert.Equal(ContentSource.Official, axe.Source);
        Assert.Equal(0, await _local.GetPendingContentConflictCountAsync());
    }

    [Fact]
    public async Task Conflict_KeepMine_NotAskedAgainUntilOfficialChanges()
    {
        await CreateAxeConflictAsync();

        await _local.ResolveContentConflictAsync("equipment.axe", takeOfficial: false, OpenSeed);
        var again = await _local.SyncOfficialContentAsync(_seedPath);

        var axe = await LocalItemAsync("equipment.axe");
        Assert.Equal(7, axe.Cost);
        Assert.Equal(ContentSource.Modified, axe.Source);
        Assert.False(again.HasChanges, again.ToString());
        Assert.Equal(0, await _local.GetPendingContentConflictCountAsync());
    }

    [Fact]
    public async Task ModifiedRow_NotFlagged_WhenOfficialUnchanged()
    {
        var mine = await LocalItemAsync("equipment.axe");
        mine.Cost = 7;
        await _library.SaveEquipmentItemAsync(mine, "en");
        var seedSword = await ByOfficialIdAsync<EquipmentItemEntity>(_seed, "equipment.sword");
        seedSword.Cost = 99;
        await _seed.Connection.UpdateAsync(seedSword);

        var report = await SyncAsync();

        Assert.Equal(new ContentSyncReport(1, 0, 0, 0), report);
        Assert.Equal(7, (await LocalItemAsync("equipment.axe")).Cost);
        Assert.Empty(await _local.Connection.Table<ContentConflictEntity>().ToListAsync());
    }

    /// <summary>Base installée avant les empreintes (OfficialContentHashEntity vide) : impossible de savoir si
    /// l'officiel a changé depuis la modification du joueur - la différence est signalée une fois, puis plus
    /// jamais tant que l'officiel ne rebouge pas.</summary>
    [Fact]
    public async Task ModifiedRow_OnDatabaseWithoutHashes_FlaggedOnce()
    {
        await _local.Connection.ExecuteAsync("DELETE FROM OfficialContentHashEntity");
        var mine = await LocalItemAsync("equipment.axe");
        mine.Cost = 7;
        await _library.SaveEquipmentItemAsync(mine, "en");

        var first = await SyncAsync();
        await _local.Connection.ExecuteAsync("DELETE FROM ContentConflictEntity");
        var second = await _local.SyncOfficialContentAsync(_seedPath);

        Assert.Equal(new ContentSyncReport(0, 0, 0, 1), first);
        Assert.False(second.HasChanges, second.ToString());
    }

    [Fact]
    public async Task RowRemovedFromSeed_BecomesCustom_AndCustomRowsUntouched()
    {
        var seedMutation = (await _seed.Connection.Table<MutationEntity>().ToListAsync()).First(m => m.OfficialId is not null);
        await _seed.Connection.ExecuteAsync("DELETE FROM WarbandArchetypeMutationEntity WHERE MutationId = ?", seedMutation.Id);
        await _seed.Connection.DeleteAsync(seedMutation);
        var custom = new SpecialRule { Name = "House rule", Source = ContentSource.Custom };
        await _library.SaveSpecialRuleAsync(custom, "en");

        var report = await SyncAsync();

        Assert.Equal(new ContentSyncReport(0, 0, 1, 0), report);
        var retired = (await _local.Connection.Table<MutationEntity>().ToListAsync()).Where(m => m.OfficialId == seedMutation.OfficialId);
        Assert.Empty(retired);
        Assert.Equal(1, await _local.Connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM MutationEntity WHERE Source = ? AND OfficialId IS NULL", ContentSource.Custom));
        var house = (await _library.GetSpecialRulesAsync("en")).Single(r => r.Id == custom.Id);
        Assert.Equal(ContentSource.Custom, house.Source);
        Assert.Equal("House rule", house.Name);
    }

    /// <summary>Au lancement : synchro seulement si la base a reçu un autre contenu (empreinte différente de
    /// celle des JSON embarqués).</summary>
    [Fact]
    public async Task Startup_SyncsOnlyWhenFingerprintDiffers()
    {
        var localAxe = await ByOfficialIdAsync<EquipmentItemEntity>(_local, "equipment.axe");
        localAxe.Cost = 1;
        await _local.Connection.UpdateAsync(localAxe);
        await _local.Connection.InsertOrReplaceAsync(new ContentMetaEntity { Key = SeedContent.FingerprintKey, Value = "OLD" });
        await _local.Connection.CloseAsync();
        await _seed.Connection.CloseAsync();
        Task<Stream> OpenSeed() => Task.FromResult<Stream>(File.OpenRead(_seedPath));

        var behind = new AppDatabase(_localPath, OpenSeed);
        await behind.Initialization;
        var report = behind.StartupSyncReport;
        var fingerprint = await behind.GetContentFingerprintAsync();
        var cost = (await ByOfficialIdAsync<EquipmentItemEntity>(behind, "equipment.axe")).Cost;
        await behind.Connection.CloseAsync();
        var upToDate = new AppDatabase(_localPath, OpenSeed);
        await upToDate.Initialization;
        _local = upToDate;

        Assert.Null(behind.StartupSyncError);
        Assert.Equal(new ContentSyncReport(1, 0, 0, 0), report);
        Assert.Equal(SeedContent.Fingerprint, fingerprint);
        Assert.NotEqual(1, cost);
        Assert.Null(upToDate.StartupSyncReport);
    }

    /// <summary>Après synchro, la base porte l'empreinte de la seed reçue - et plus rien d'une éventuelle
    /// ancienne clé (ex. le numéro ContentVersion d'avant le passage aux empreintes).</summary>
    [Fact]
    public async Task Fingerprint_TakenFromSeed()
    {
        await _seed.Connection.InsertOrReplaceAsync(new ContentMetaEntity { Key = SeedContent.FingerprintKey, Value = "NEW" });
        await _local.Connection.InsertOrReplaceAsync(new ContentMetaEntity { Key = "ContentVersion", Value = "1" });

        await SyncAsync();

        Assert.Equal("NEW", await _local.GetContentFingerprintAsync());
        Assert.Null(await _local.Connection.FindAsync<ContentMetaEntity>("ContentVersion"));
    }

    // --- Réglages « Mort du chef » (1.6) arrivant sur une base installée avant eux ---

    /// <summary>Base installée avant la 1.6 : les nouvelles colonnes y valent faux (valeur par défaut d'une colonne
    /// ajoutée), la seed les porte à vrai.</summary>
    private async Task ClearLeaderDeathSettingsLocallyAsync()
    {
        await _local.Connection.ExecuteAsync("UPDATE WarriorArchetypeEntity SET IsDesignatedSuccessor = 0, CanBeRehiredAfterDeath = 0");
        await _local.Connection.ExecuteAsync("UPDATE WarbandArchetypeEntity SET SuccessorLearnsMagic = 0");
    }

    [Fact]
    public async Task LeaderDeathSettings_ReachAnInstalledDatabase()
    {
        await ClearLeaderDeathSettingsLocallyAsync();

        var report = await SyncAsync();

        Assert.True(report.HasChanges, report.ToString());
        Assert.True((await ByOfficialIdAsync<WarriorArchetypeEntity>(_local, "warrior.undead.necromancer")).IsDesignatedSuccessor);
        Assert.True((await ByOfficialIdAsync<WarriorArchetypeEntity>(_local, "warrior.undead.vampire")).CanBeRehiredAfterDeath);
        foreach (var id in new[] { "warband.sisters-of-sigmar", "warband.cult-of-the-possessed", "warband.carnival-of-chaos" })
        {
            var warband = await ByOfficialIdAsync<WarbandArchetypeEntity>(_local, id);
            Assert.True(warband.SuccessorLearnsMagic);
            Assert.Equal(ContentSource.Official, warband.Source);
        }
        Assert.False((await ByOfficialIdAsync<WarbandArchetypeEntity>(_local, "warband.reiklanders")).SuccessorLearnsMagic);
    }

    [Fact]
    public async Task LeaderDeathSetting_OnAModifiedRow_IsListedAsADifference()
    {
        // Le joueur a modifié son Nécromancien et décoché le réglage ; l'officiel le coche ensuite.
        var undead = (await _library.GetWarbandArchetypesAsync("en")).Single(a => a.OfficialId == "warband.undead");
        var mine = (await _library.GetWarriorArchetypesAsync(undead.Id, "en")).Single(a => a.OfficialId == "warrior.undead.necromancer");
        mine.IsDesignatedSuccessor = false;
        await _library.SaveWarriorArchetypeAsync(mine, "en");
        var seedNecromancer = await ByOfficialIdAsync<WarriorArchetypeEntity>(_seed, "warrior.undead.necromancer");
        seedNecromancer.Cost += 1;
        await _seed.Connection.UpdateAsync(seedNecromancer);

        await SyncAsync();

        var conflict = Assert.Single(await _local.GetContentConflictsAsync(OpenSeed, "en"));
        Assert.Equal("warrior.undead.necromancer", conflict.OfficialId);
        Assert.Contains(conflict.Differences, d => d.Field == nameof(WarriorArchetypeEntity.IsDesignatedSuccessor));
        Assert.False((await ByOfficialIdAsync<WarriorArchetypeEntity>(_local, "warrior.undead.necromancer")).IsDesignatedSuccessor);
    }

    [Fact]
    public async Task TypeRace_ReachesAnInstalledDatabase_AsALocalId()
    {
        // Base installée avant la 1.6 : pas de race par type. La seed la porte, avec ses propres Id de race.
        await _local.Connection.ExecuteAsync("UPDATE WarriorArchetypeEntity SET RaceId = NULL");

        await SyncAsync();

        var localHuman = await ByOfficialIdAsync<RaceEntity>(_local, "race.human");
        Assert.Equal(localHuman.Id, (await ByOfficialIdAsync<WarriorArchetypeEntity>(_local, "warrior.undead.necromancer")).RaceId);
        Assert.Null((await ByOfficialIdAsync<WarriorArchetypeEntity>(_local, "warrior.undead.zombie")).RaceId);
    }

    [Fact]
    public async Task ItemRacesWithoutEffect_ReachAnInstalledDatabase_AsLocalIds()
    {
        await _local.Connection.ExecuteAsync("UPDATE EquipmentItemEntity SET NoEffectOnRaceIds = NULL, SingleUseJson = NULL");

        await SyncAsync();

        var undead = await ByOfficialIdAsync<RaceEntity>(_local, "race.undead");
        var possessed = await ByOfficialIdAsync<RaceEntity>(_local, "race.possessed");
        var crimson = await ByOfficialIdAsync<EquipmentItemEntity>(_local, "equipment.crimson-shade");
        Assert.Equal(new[] { undead.Id, possessed.Id }.Order(), MordheimLedgerApp.Core.Rules.RaceRules.ParseIds(crimson.NoEffectOnRaceIds).Order());
        Assert.NotNull(crimson.SingleUseJson);
    }
    private async Task<HiredSword> LocalHiredSwordAsync(string officialId) =>
        (await _library.GetHiredSwordsAsync("en")).Single(h => h.OfficialId == officialId);

    /// <summary>Dans la seed, l'Arme à deux mains de l'Ogre passe en premier lot et les deux Gourdins en dernier.</summary>
    private async Task SwapOgreFirstAndLastLoadoutsInSeedAsync()
    {
        var ogre = await ByOfficialIdAsync<HiredSwordEntity>(_seed, "hiredsword.ogre-bodyguard");
        await _seed.Connection.ExecuteAsync(
            "UPDATE HiredSwordEquipmentEntity SET ChoiceIndex = CASE ChoiceIndex WHEN 0 THEN 6 ELSE 0 END WHERE HiredSwordId = ? AND ChoiceIndex IN (0, 6)",
            ogre.Id);
    }

    [Fact]
    public async Task HiredSwordLoadouts_OfficialChange_ReachesAnOfficialRow()
    {
        await SwapOgreFirstAndLastLoadoutsInSeedAsync();

        var report = await SyncAsync();

        Assert.Equal(new ContentSyncReport(1, 0, 0, 0), report);
        var ogre = await LocalHiredSwordAsync("hiredsword.ogre-bodyguard");
        var equipment = (await _library.GetEquipmentItemsAsync("en")).ToDictionary(e => e.Id, e => e.OfficialId);
        Assert.Equal(7, ogre.StartingEquipmentChoices.Count);
        Assert.Equal(["equipment.double-handed-weapon"], ogre.StartingEquipmentChoices[0].Select(id => equipment[id]));
        Assert.Equal(["equipment.club", "equipment.club"], ogre.StartingEquipmentChoices[6].Select(id => equipment[id]));
        Assert.Equal(["equipment.light-armour"], ogre.StartingEquipmentIds.Select(id => equipment[id]));
    }

    [Fact]
    public async Task HiredSwordLoadouts_OfAModifiedRow_KeptWhenOfficialChanges()
    {
        var sword = await LocalItemAsync("equipment.sword");
        var mine = await LocalHiredSwordAsync("hiredsword.ogre-bodyguard");
        mine.StartingEquipmentChoices = [[sword.Id, sword.Id]];
        await _library.SaveHiredSwordAsync(mine, "en");
        await SwapOgreFirstAndLastLoadoutsInSeedAsync();

        var report = await SyncAsync();

        Assert.Equal(new ContentSyncReport(0, 0, 0, 1), report);
        var ogre = await LocalHiredSwordAsync("hiredsword.ogre-bodyguard");
        Assert.Equal(ContentSource.Modified, ogre.Source);
        Assert.Equal([[sword.Id, sword.Id]], ogre.StartingEquipmentChoices);
    }
    /// <summary>« Versions à départager » d'un Franc-Tireur Modifié : l'équipement fixe d'abord, puis chaque lot entre
    /// crochets dans l'ordre des lots ; une jointure sans groupe (règles spéciales) garde sa simple liste triée.</summary>
    [Fact]
    public async Task HiredSwordLoadouts_Conflict_ShowsFixedGearThenEachLoadoutInBrackets()
    {
        var sword = await LocalItemAsync("equipment.sword");
        var mine = await LocalHiredSwordAsync("hiredsword.ogre-bodyguard");
        mine.StartingEquipmentChoices = [[sword.Id, sword.Id]];
        mine.SpecialRules = mine.SpecialRules.Where(r => r.OfficialId == "rule.causes-fear").ToList();
        await _library.SaveHiredSwordAsync(mine, "en");
        await SwapOgreFirstAndLastLoadoutsInSeedAsync();
        await SyncAsync();

        var conflict = Assert.Single(await _local.GetContentConflictsAsync(OpenSeed, "en"));

        var equipment = Assert.Single(conflict.Differences, d => d.Field == nameof(HiredSwordEquipmentEntity));
        Assert.Equal("Light Armour, [Double-handed weapon], [Sword, Sword], [Axe, Axe], [Axe, Sword], [Club, Sword], [Axe, Club], [Club, Club]",
            equipment.Official);
        Assert.Equal("Light Armour, [Sword, Sword]", equipment.Mine);
        var rules = Assert.Single(conflict.Differences, d => d.Field == nameof(HiredSwordSpecialRuleEntity));
        Assert.Equal(("Causes Fear, Large Target", "Causes Fear"), (rules.Official, rules.Mine));
    }
}

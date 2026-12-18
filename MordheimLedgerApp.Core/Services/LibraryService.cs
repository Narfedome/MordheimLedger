// Stryker disable all : requêtes sqlite-net (arbres d'expression) - un mutant y empêche la traduction SQL et fausse les tests de mutation (voir MordheimLedgerApp.Tests/stryker-config.json).
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Data.Entities;
using MordheimLedgerApp.Core.Data.Entities.Library;
using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Core.Services;

public class LibraryService : ILibraryService
{
    private readonly AppDatabase _db;

    public LibraryService(AppDatabase db) => _db = db;

    public int DataVersion => _db.DataVersion;

    private Task<Dictionary<string, string>> ResolveTranslationsAsync(IEnumerable<string?> keys, string languageCode) =>
        TranslationResolver.ResolveAsync(_db, keys, languageCode);

    private Task<string> SetTranslationAsync(string? key, string languageCode, string value) =>
        TranslationResolver.SetAsync(_db, key, languageCode, value);

    /// <summary>Un DELETE en SQL brut ne déclenche pas TableChanged (contrairement à Insert/Update/
    /// Delete ORM) - évince donc explicitement T du cache de lecture d'AppDatabase, sinon une liste de
    /// jointure vidée (ex. toutes les restrictions retirées, aucun Insert derrière) resterait servie
    /// depuis le cache.</summary>
    private async Task ExecuteRawDeleteAsync<T>(string sql, params object[] args)
    {
        await _db.Connection.ExecuteAsync(sql, args);
        _db.InvalidateCachedTable<T>();
    }

    public async Task<List<WarbandArchetype>> GetWarbandArchetypesAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<WarbandArchetypeEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        var specialRules = await LoadWarbandSpecialRulesAsync(languageCode);
        var magicSchools = await LoadWarbandMagicSchoolsAsync(languageCode);
        var racesById = (await GetRacesAsync(languageCode)).ToDictionary(r => r.Id);
        return rows.Select(r => r.ToModel(translations, specialRules, magicSchools, racesById)).ToList();
    }

    public async Task<WarbandArchetype?> GetWarbandArchetypeAsync(int id, string languageCode)
    {
        await _db.Initialization;
        var row = await _db.Connection.FindAsync<WarbandArchetypeEntity>(id);
        if (row is null) return null;
        var translations = await ResolveTranslationsAsync([row.NameKey, row.DescriptionKey], languageCode);
        var specialRules = await LoadWarbandSpecialRulesAsync(languageCode);
        var magicSchools = await LoadWarbandMagicSchoolsAsync(languageCode);
        var racesById = (await GetRacesAsync(languageCode)).ToDictionary(r => r.Id);
        return row.ToModel(translations, specialRules, magicSchools, racesById);
    }

    public async Task<List<Race>> GetRacesAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<RaceEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        return rows.Select(r => r.ToModel(translations)).OrderBy(r => r.Name).ToList();
    }

    public async Task<List<WarriorArchetype>> GetWarriorArchetypesAsync(int warbandArchetypeId, string languageCode)
    {
        await _db.Initialization;
        var rows = (await _db.CachedTableAsync<WarriorArchetypeEntity>()).Where(w => w.WarbandArchetypeId == warbandArchetypeId).ToList();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        var specialRules = await LoadWarriorSpecialRulesAsync(languageCode);
        var racialProfilesById = (await GetRacialProfilesAsync(languageCode)).ToDictionary(r => r.Id);
        return rows.Select(r => r.ToModel(translations, specialRules, racialProfilesById)).ToList();
    }

    public async Task<List<WarriorArchetype>> GetWarriorArchetypesAsync(IEnumerable<int> warbandArchetypeIds, string languageCode)
    {
        var ids = warbandArchetypeIds as ICollection<int> ?? warbandArchetypeIds.ToList();
        if (ids.Count == 0) return new List<WarriorArchetype>();

        await _db.Initialization;
        var rows = (await _db.CachedTableAsync<WarriorArchetypeEntity>())
            .Where(w => ids.Contains(w.WarbandArchetypeId)).ToList();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        var specialRules = await LoadWarriorSpecialRulesAsync(languageCode);
        var racialProfilesById = (await GetRacialProfilesAsync(languageCode)).ToDictionary(r => r.Id);
        return rows.Select(r => r.ToModel(translations, specialRules, racialProfilesById)).ToList();
    }

    public async Task<WarriorArchetype?> GetWarriorArchetypeAsync(int id, string languageCode)
    {
        await _db.Initialization;
        var row = await _db.Connection.FindAsync<WarriorArchetypeEntity>(id);
        if (row is null) return null;
        var translations = await ResolveTranslationsAsync([row.NameKey, row.DescriptionKey], languageCode);
        var specialRules = await LoadWarriorSpecialRulesAsync(languageCode);
        var racialProfilesById = (await GetRacialProfilesAsync(languageCode)).ToDictionary(r => r.Id);
        return row.ToModel(translations, specialRules, racialProfilesById);
    }

    public async Task<List<RacialProfile>> GetRacialProfilesAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<RacialProfileEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        return rows.Select(r => r.ToModel(translations)).OrderBy(r => r.Name).ToList();
    }

    public async Task<List<EquipmentItem>> GetEquipmentItemsAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<EquipmentItemEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        var restrictions = await LoadEquipmentRestrictionsAsync();
        var warriorRestrictions = await LoadEquipmentWarriorRestrictionsAsync();
        var specialRules = await LoadEquipmentSpecialRulesAsync(languageCode);
        return rows.Select(r => r.ToModel(translations, restrictions, warriorRestrictions, specialRules)).ToList();
    }

    /// <summary>Same resolution as GetEquipmentItemsAsync(languageCode), but filtered to specific ids
    /// before translating instead of mapping the whole Trading Post catalog - used by
    /// EquipmentListDetailDialogViewModel to resolve one list's member items without paying for every
    /// other item's mapping. Empty input = empty result, no call.</summary>
    public async Task<List<EquipmentItem>> GetEquipmentItemsAsync(IEnumerable<int> ids, string languageCode)
    {
        var idSet = ids as ICollection<int> ?? ids.ToList();
        if (idSet.Count == 0) return new List<EquipmentItem>();

        await _db.Initialization;
        var rows = (await _db.CachedTableAsync<EquipmentItemEntity>()).Where(r => idSet.Contains(r.Id)).ToList();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        var restrictions = await LoadEquipmentRestrictionsAsync();
        var warriorRestrictions = await LoadEquipmentWarriorRestrictionsAsync();
        var specialRules = await LoadEquipmentSpecialRulesAsync(languageCode);
        return rows.Select(r => r.ToModel(translations, restrictions, warriorRestrictions, specialRules)).ToList();
    }

    public async Task<List<EquipmentList>> GetEquipmentListsAsync(int warbandArchetypeId, string languageCode)
    {
        await _db.Initialization;
        var rows = (await _db.CachedTableAsync<EquipmentListEntity>()).Where(l => l.WarbandArchetypeId == warbandArchetypeId).ToList();
        var translations = await ResolveTranslationsAsync(rows.Select(r => r.NameKey), languageCode);
        var itemsByListId = await LoadEquipmentListMembershipAsync();
        return rows.Select(r => r.ToModel(translations, itemsByListId)).OrderBy(r => r.Name).ToList();
    }

    public async Task<List<NamedRef>> GetEquipmentListNamesAsync(int warbandArchetypeId, string languageCode)
    {
        await _db.Initialization;
        var rows = (await _db.CachedTableAsync<EquipmentListEntity>()).Where(l => l.WarbandArchetypeId == warbandArchetypeId).ToList();
        var translations = await ResolveTranslationsAsync(rows.Select(r => r.NameKey), languageCode);
        return rows.Select(r => new NamedRef { Id = r.Id, Name = EntityMapping.ResolveName(r.NameKey, translations) })
            .OrderBy(r => r.Name).ToList();
    }

    private async Task<Dictionary<int, List<int>>> LoadEquipmentListMembershipAsync()
    {
        var rows = await _db.CachedTableAsync<EquipmentListItemEntity>();
        return rows.GroupBy(r => r.EquipmentListId).ToDictionary(g => g.Key, g => g.Select(r => r.EquipmentItemId).ToList());
    }

    /// <summary>Item ids that are members of the given EquipmentList - the "starting list" channel
    /// consumed by the roster equipment picker, distinct from EquipmentItem.RestrictedToWarbandArchetypeIds
    /// (the Rare/Trading-Post channel).</summary>
    public async Task<HashSet<int>> GetEquipmentListItemIdsAsync(int equipmentListId)
    {
        await _db.Initialization;
        var rows = (await _db.CachedTableAsync<EquipmentListItemEntity>()).Where(l => l.EquipmentListId == equipmentListId).ToList();
        return rows.Select(r => r.EquipmentItemId).ToHashSet();
    }

    public async Task<List<Skill>> GetSkillsAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<SkillEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        var restrictions = await LoadSkillRestrictionsAsync();
        var warriorRestrictions = await LoadSkillWarriorRestrictionsAsync();
        return rows.Select(r => r.ToModel(translations, restrictions, warriorRestrictions)).ToList();
    }

    public async Task<List<HiredSword>> GetHiredSwordsAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<HiredSwordEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        var restrictions = await LoadHiredSwordRestrictionsAsync();
        var (startingEquipment, startingEquipmentChoices) = await LoadHiredSwordEquipmentAsync();
        var specialRules = await LoadHiredSwordSpecialRulesAsync(languageCode);
        // Une poignée de Francs-Tireurs sont lanceurs de sorts en propre (ex. le Sorcier/"Warlock",
        // Magie Mineure) - voir Models.Library.HiredSword.MagicSchoolId, un simple FK, pas de table de
        // jointure comme les 3 chargements ci-dessus.
        var magicSchoolsById = (await GetMagicSchoolsAsync(languageCode)).ToDictionary(s => s.Id);
        return rows.Select(r => r.ToModel(translations, restrictions, startingEquipment, specialRules, magicSchoolsById, startingEquipmentChoices)).ToList();
    }

    public async Task<List<DramatisPersona>> GetDramatisPersonaeAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<DramatisPersonaEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey, r.PairDescriptionKey }), languageCode);
        var restrictions = await LoadDramatisPersonaRestrictionsAsync();
        var specialRules = await LoadDramatisPersonaSpecialRulesAsync(languageCode);
        var startingEquipment = await LoadDramatisPersonaEquipmentAsync();
        var skills = await LoadDramatisPersonaSkillsAsync(languageCode);
        var magicSchoolsById = (await GetMagicSchoolsAsync(languageCode)).ToDictionary(s => s.Id);
        // Résout AlternativePaymentItemId (ex. Johann/Ombre Cramoisie) - même dictionnaire complet que
        // partout ailleurs où un DramatisPersona référence un objet du catalogue (voir StartingEquipmentIds
        // plus haut dans cette méthode).
        var equipmentById = (await GetEquipmentItemsAsync(languageCode)).ToDictionary(i => i.Id);
        var models = rows.Select(r => r.ToModel(translations, restrictions, specialRules, startingEquipment, skills, magicSchoolsById, equipmentById)).ToList();

        // Résout PairedWithDramatisPersonaId (Ulli/Marquand, 2026-09-01) - navigation self-référente,
        // donc résolue APRÈS que tous les modèles existent (pas de dictionnaire passé à ToModel comme les
        // autres résolutions ci-dessus, plus simple ainsi pour une auto-référence).
        var modelsById = models.ToDictionary(m => m.Id);
        foreach (var model in models)
        {
            if (model.PairedWithDramatisPersonaId is { } pairedId)
                model.PairedWithDramatisPersona = modelsById.GetValueOrDefault(pairedId);
        }

        return models.OrderBy(r => r.Name).ToList();
    }

    public async Task<List<Injury>> GetInjuriesAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<InjuryEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        var specialRules = await LoadInjurySpecialRulesAsync(languageCode);
        return rows.Select(r => r.ToModel(translations, specialRules)).ToList();
    }

    public async Task<List<ExplorationResult>> GetExplorationResultsAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<ExplorationResultEntity>();
        var outcomeEntities = await _db.CachedTableAsync<ExplorationOutcomeEntity>();
        var translations = await ResolveTranslationsAsync(
            rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey, r.ShortDescriptionKey })
                .Concat(outcomeEntities.Select(o => o.BranchTextKey))
                .Concat(outcomeEntities.Select(o => o.NextGameNoteTextKey)),
            languageCode);
        var outcomesByResultId = outcomeEntities
            .Select(o => o.ToModel(translations))
            .GroupBy(o => o.ExplorationResultId)
            .ToDictionary(g => g.Key, g => (IEnumerable<ExplorationOutcome>)g.ToList());
        return rows.Select(r => r.ToModel(translations, outcomesByResultId.GetValueOrDefault(r.Id)))
            .OrderBy(r => r.DiceCount).ThenBy(r => r.Value).ToList();
    }

    public async Task<List<Spell>> GetSpellsAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<SpellEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        var magicSchoolsById = (await GetMagicSchoolsAsync(languageCode)).ToDictionary(s => s.Id);
        return rows.Select(r => r.ToModel(translations, magicSchoolsById))
            .OrderBy(s => s.MagicSchool?.Name).ThenBy(s => s.RollValue).ToList();
    }

    public async Task<List<MagicSchool>> GetMagicSchoolsAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<MagicSchoolEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        return rows.Select(r => r.ToModel(translations)).OrderBy(r => r.Name).ToList();
    }

    /// <summary>Tables du Codex qui portent une source (voir IPublished).</summary>
    private static readonly Type[] PublishedTables =
    [
        typeof(WarbandArchetypeEntity), typeof(WarriorArchetypeEntity), typeof(EquipmentItemEntity), typeof(MutationEntity),
        typeof(SkillEntity), typeof(SpecialRuleEntity), typeof(MagicSchoolEntity), typeof(SpellEntity), typeof(HiredSwordEntity),
        typeof(DramatisPersonaEntity), typeof(InjuryEntity),
    ];

    public async Task<List<string>> GetPublicationsAsync()
    {
        await _db.Initialization;
        var union = string.Join(" UNION ", PublishedTables.Select(t => $"SELECT Publication FROM {t.Name} WHERE Publication IS NOT NULL AND Publication <> ''"));
        var publications = await _db.Connection.QueryScalarsAsync<string>(union);
        return publications.Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<List<SpecialRule>> GetSpecialRulesAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<SpecialRuleEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        return rows.Select(r => r.ToModel(translations)).OrderBy(r => r.Name).ToList();
    }

    /// <summary>Ids of SpecialRules attached to at least one WarbandArchetype/WarriorArchetype
    /// (FighterRuleIds) vs. at least one EquipmentItem (ItemRuleIds - includes Animal-category items,
    /// since a mount is just an EquipmentItem now) - derived from the 3 attachment join tables rather
    /// than a stored category field, since a rule could in principle belong to both. Used by
    /// SpecialRuleViewModel's group filter (Codex "Guerriers &amp; Bandes" vs "Objets" split).</summary>
    public async Task<(HashSet<int> WarbandRuleIds, HashSet<int> WarriorRuleIds, HashSet<int> ItemRuleIds)> GetSpecialRuleAttachmentsAsync()
    {
        await _db.Initialization;
        var warbandIds = (await _db.CachedTableAsync<WarbandArchetypeSpecialRuleEntity>()).Select(l => l.SpecialRuleId);
        var warriorIds = (await _db.CachedTableAsync<WarriorArchetypeSpecialRuleEntity>()).Select(l => l.SpecialRuleId);
        // Un Franc-Tireur (HiredSword) est un type de guerrier recrutable comme un autre, juste sans
        // WarriorArchetype - une règle qui n'est attachée qu'à lui (ex. "Tête Dure"/"Vœu de Mort" du
        // Tueur de Troll Nain) doit tomber dans le même groupe "Guerriers" plutôt que "Non classée" -
        // trou repéré 2026-08-28 (ce join n'existait pas encore quand les Francs-Tireurs ont été ajoutés).
        var hiredSwordIds = (await _db.CachedTableAsync<HiredSwordSpecialRuleEntity>()).Select(l => l.SpecialRuleId);
        var itemIds = (await _db.CachedTableAsync<EquipmentItemSpecialRuleEntity>()).Select(l => l.SpecialRuleId);
        return (new HashSet<int>(warbandIds), new HashSet<int>(warriorIds.Concat(hiredSwordIds)), new HashSet<int>(itemIds));
    }

    public async Task<List<Mutation>> GetMutationsAsync(string languageCode)
    {
        await _db.Initialization;
        var rows = await _db.CachedTableAsync<MutationEntity>();
        var translations = await ResolveTranslationsAsync(rows.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }), languageCode);
        var restrictions = await LoadMutationRestrictionsAsync();
        return rows.Select(r => r.ToModel(translations, restrictions)).OrderBy(r => r.Name).ToList();
    }

    private async Task<Dictionary<int, List<int>>> LoadMutationRestrictionsAsync()
    {
        var rows = await _db.CachedTableAsync<WarbandArchetypeMutationEntity>();
        return rows.GroupBy(r => r.MutationId).ToDictionary(g => g.Key, g => g.Select(r => r.WarbandArchetypeId).ToList());
    }

    private async Task SaveMutationRestrictionsAsync(int mutationId, List<int> warbandArchetypeIds)
    {
        await ExecuteRawDeleteAsync<WarbandArchetypeMutationEntity>("DELETE FROM WarbandArchetypeMutationEntity WHERE MutationId = ?", mutationId);
        foreach (var warbandArchetypeId in warbandArchetypeIds)
            await _db.Connection.InsertAsync(new WarbandArchetypeMutationEntity { MutationId = mutationId, WarbandArchetypeId = warbandArchetypeId });
    }

    /// <summary>Loads the whole SpecialRule catalog (resolved) plus the whole band-level attachment join
    /// table once, then groups into WarbandArchetypeId -> resolved rules - same bulk-load idiom as
    /// LoadEquipmentRestrictionsAsync, except here we want the full rule (name+text), not just ids.</summary>
    private async Task<Dictionary<int, List<SpecialRule>>> LoadWarbandSpecialRulesAsync(string languageCode)
    {
        var rulesById = (await GetSpecialRulesAsync(languageCode)).ToDictionary(r => r.Id);
        var links = await _db.CachedTableAsync<WarbandArchetypeSpecialRuleEntity>();
        return links.GroupBy(l => l.WarbandArchetypeId)
            .ToDictionary(g => g.Key, g => g.Select(l => rulesById[l.SpecialRuleId]).ToList());
    }

    private async Task<Dictionary<int, List<SpecialRule>>> LoadWarriorSpecialRulesAsync(string languageCode)
    {
        var rulesById = (await GetSpecialRulesAsync(languageCode)).ToDictionary(r => r.Id);
        var links = await _db.CachedTableAsync<WarriorArchetypeSpecialRuleEntity>();
        return links.GroupBy(l => l.WarriorArchetypeId)
            .ToDictionary(g => g.Key, g => g.Select(l => rulesById[l.SpecialRuleId]).ToList());
    }

    /// <summary>Loads the whole MagicSchool catalog plus the whole band-grant join table once, then
    /// groups into WarbandArchetypeId -> resolved schools - same bulk idiom as LoadWarbandSpecialRulesAsync.</summary>
    private async Task<Dictionary<int, List<MagicSchool>>> LoadWarbandMagicSchoolsAsync(string languageCode)
    {
        var schoolsById = (await GetMagicSchoolsAsync(languageCode)).ToDictionary(s => s.Id);
        var links = await _db.CachedTableAsync<WarbandArchetypeMagicSchoolEntity>();
        return links.GroupBy(l => l.WarbandArchetypeId)
            .ToDictionary(g => g.Key, g => g.Select(l => schoolsById[l.MagicSchoolId]).ToList());
    }

    /// <summary>Replace-all: deletes the band's existing MagicSchool grant rows and inserts the current
    /// list - no diffing needed at this scale.</summary>
    private async Task SaveWarbandMagicSchoolsAsync(int warbandArchetypeId, List<MagicSchool> magicSchools)
    {
        await ExecuteRawDeleteAsync<WarbandArchetypeMagicSchoolEntity>("DELETE FROM WarbandArchetypeMagicSchoolEntity WHERE WarbandArchetypeId = ?", warbandArchetypeId);
        foreach (var school in magicSchools)
            await _db.Connection.InsertAsync(new WarbandArchetypeMagicSchoolEntity { WarbandArchetypeId = warbandArchetypeId, MagicSchoolId = school.Id });
    }

    /// <summary>Replace-all: deletes the archetype's existing SpecialRule attachment rows and inserts
    /// the current list - no diffing needed at this scale.</summary>
    private async Task SaveWarbandSpecialRulesAsync(int warbandArchetypeId, List<SpecialRule> specialRules)
    {
        await ExecuteRawDeleteAsync<WarbandArchetypeSpecialRuleEntity>("DELETE FROM WarbandArchetypeSpecialRuleEntity WHERE WarbandArchetypeId = ?", warbandArchetypeId);
        foreach (var rule in specialRules)
            await _db.Connection.InsertAsync(new WarbandArchetypeSpecialRuleEntity { WarbandArchetypeId = warbandArchetypeId, SpecialRuleId = rule.Id });
    }

    private async Task SaveWarriorSpecialRulesAsync(int warriorArchetypeId, List<SpecialRule> specialRules)
    {
        await ExecuteRawDeleteAsync<WarriorArchetypeSpecialRuleEntity>("DELETE FROM WarriorArchetypeSpecialRuleEntity WHERE WarriorArchetypeId = ?", warriorArchetypeId);
        foreach (var rule in specialRules)
            await _db.Connection.InsertAsync(new WarriorArchetypeSpecialRuleEntity { WarriorArchetypeId = warriorArchetypeId, SpecialRuleId = rule.Id });
    }

    /// <summary>Loads the whole restriction join table once (same "load whole table, filter in-memory"
    /// idiom as TranslationResolver) rather than a FindAsync per item - catalogs are small enough that
    /// this beats N+1 queries.</summary>
    private async Task<Dictionary<int, List<int>>> LoadEquipmentRestrictionsAsync()
    {
        var rows = await _db.CachedTableAsync<WarbandArchetypeEquipmentEntity>();
        return rows.GroupBy(r => r.EquipmentItemId).ToDictionary(g => g.Key, g => g.Select(r => r.WarbandArchetypeId).ToList());
    }

    private async Task<Dictionary<int, List<int>>> LoadSkillRestrictionsAsync()
    {
        var rows = await _db.CachedTableAsync<WarbandArchetypeSkillEntity>();
        return rows.GroupBy(r => r.SkillId).ToDictionary(g => g.Key, g => g.Select(r => r.WarbandArchetypeId).ToList());
    }

    private async Task<Dictionary<int, List<int>>> LoadHiredSwordRestrictionsAsync()
    {
        var rows = await _db.CachedTableAsync<WarbandArchetypeHiredSwordEntity>();
        return rows.GroupBy(r => r.HiredSwordId).ToDictionary(g => g.Key, g => g.Select(r => r.WarbandArchetypeId).ToList());
    }

    /// <summary>Équipement fixe (ChoiceIndex null) et lots au choix (par ChoiceIndex croissant) de chaque Franc-Tireur,
    /// doublons compris.</summary>
    private async Task<(Dictionary<int, List<int>> Fixed, Dictionary<int, List<List<int>>> Choices)> LoadHiredSwordEquipmentAsync()
    {
        var rows = await _db.CachedTableAsync<HiredSwordEquipmentEntity>();
        var fixedGear = rows.Where(r => r.ChoiceIndex is null).GroupBy(r => r.HiredSwordId)
            .ToDictionary(g => g.Key, g => g.Select(r => r.EquipmentItemId).ToList());
        var choices = rows.Where(r => r.ChoiceIndex is not null).GroupBy(r => r.HiredSwordId)
            .ToDictionary(g => g.Key, g => g.GroupBy(r => r.ChoiceIndex!.Value).OrderBy(c => c.Key)
                .Select(c => c.Select(r => r.EquipmentItemId).ToList()).ToList());
        return (fixedGear, choices);
    }

    private async Task<Dictionary<int, List<SpecialRule>>> LoadHiredSwordSpecialRulesAsync(string languageCode)
    {
        var rulesById = (await GetSpecialRulesAsync(languageCode)).ToDictionary(r => r.Id);
        var links = await _db.CachedTableAsync<HiredSwordSpecialRuleEntity>();
        return links.GroupBy(l => l.HiredSwordId)
            .ToDictionary(g => g.Key, g => g.Select(l => rulesById[l.SpecialRuleId]).ToList());
    }

    private async Task<Dictionary<int, List<int>>> LoadDramatisPersonaRestrictionsAsync()
    {
        var rows = await _db.CachedTableAsync<WarbandArchetypeDramatisPersonaEntity>();
        return rows.GroupBy(r => r.DramatisPersonaId).ToDictionary(g => g.Key, g => g.Select(r => r.WarbandArchetypeId).ToList());
    }

    private async Task<Dictionary<int, List<SpecialRule>>> LoadDramatisPersonaSpecialRulesAsync(string languageCode)
    {
        var rulesById = (await GetSpecialRulesAsync(languageCode)).ToDictionary(r => r.Id);
        var links = await _db.CachedTableAsync<DramatisPersonaSpecialRuleEntity>();
        return links.GroupBy(l => l.DramatisPersonaId)
            .ToDictionary(g => g.Key, g => g.Select(l => rulesById[l.SpecialRuleId]).ToList());
    }

    private async Task SaveDramatisPersonaRestrictionsAsync(int dramatisPersonaId, List<int> warbandArchetypeIds)
    {
        await ExecuteRawDeleteAsync<WarbandArchetypeDramatisPersonaEntity>("DELETE FROM WarbandArchetypeDramatisPersonaEntity WHERE DramatisPersonaId = ?", dramatisPersonaId);
        foreach (var warbandArchetypeId in warbandArchetypeIds)
            await _db.Connection.InsertAsync(new WarbandArchetypeDramatisPersonaEntity { DramatisPersonaId = dramatisPersonaId, WarbandArchetypeId = warbandArchetypeId });
    }

    private async Task SaveDramatisPersonaSpecialRulesAsync(int dramatisPersonaId, List<SpecialRule> specialRules)
    {
        await ExecuteRawDeleteAsync<DramatisPersonaSpecialRuleEntity>("DELETE FROM DramatisPersonaSpecialRuleEntity WHERE DramatisPersonaId = ?", dramatisPersonaId);
        foreach (var rule in specialRules)
            await _db.Connection.InsertAsync(new DramatisPersonaSpecialRuleEntity { DramatisPersonaId = dramatisPersonaId, SpecialRuleId = rule.Id });
    }

    private async Task<Dictionary<int, List<int>>> LoadDramatisPersonaEquipmentAsync()
    {
        var rows = await _db.CachedTableAsync<DramatisPersonaEquipmentEntity>();
        return rows.GroupBy(r => r.DramatisPersonaId).ToDictionary(g => g.Key, g => g.Select(r => r.EquipmentItemId).ToList());
    }

    private async Task SaveDramatisPersonaEquipmentAsync(int dramatisPersonaId, List<int> equipmentItemIds)
    {
        await ExecuteRawDeleteAsync<DramatisPersonaEquipmentEntity>("DELETE FROM DramatisPersonaEquipmentEntity WHERE DramatisPersonaId = ?", dramatisPersonaId);
        foreach (var equipmentItemId in equipmentItemIds)
            await _db.Connection.InsertAsync(new DramatisPersonaEquipmentEntity { DramatisPersonaId = dramatisPersonaId, EquipmentItemId = equipmentItemId });
    }

    private async Task<Dictionary<int, List<Skill>>> LoadDramatisPersonaSkillsAsync(string languageCode)
    {
        var skillsById = (await GetSkillsAsync(languageCode)).ToDictionary(s => s.Id);
        var links = await _db.CachedTableAsync<DramatisPersonaSkillEntity>();
        return links.GroupBy(l => l.DramatisPersonaId)
            .ToDictionary(g => g.Key, g => g.Select(l => skillsById[l.SkillId]).ToList());
    }

    private async Task SaveDramatisPersonaSkillsAsync(int dramatisPersonaId, List<Skill> skills)
    {
        await ExecuteRawDeleteAsync<DramatisPersonaSkillEntity>("DELETE FROM DramatisPersonaSkillEntity WHERE DramatisPersonaId = ?", dramatisPersonaId);
        foreach (var skill in skills)
            await _db.Connection.InsertAsync(new DramatisPersonaSkillEntity { DramatisPersonaId = dramatisPersonaId, SkillId = skill.Id });
    }

    /// <summary>Seed-only axis (see Skill.RestrictedToWarriorArchetypeIds) - loaded/saved here so
    /// editing a seeded special skill through SkillEditDialog round-trips it instead of silently
    /// dropping it, even though the dialog has no UI to set it directly.</summary>
    private async Task<Dictionary<int, List<int>>> LoadSkillWarriorRestrictionsAsync()
    {
        var rows = await _db.CachedTableAsync<WarriorArchetypeSkillEntity>();
        return rows.GroupBy(r => r.SkillId).ToDictionary(g => g.Key, g => g.Select(r => r.WarriorArchetypeId).ToList());
    }

    /// <summary>Seed-only axis (see EquipmentItem.RestrictedToWarriorArchetypeIds), same rationale as
    /// LoadSkillWarriorRestrictionsAsync.</summary>
    private async Task<Dictionary<int, List<int>>> LoadEquipmentWarriorRestrictionsAsync()
    {
        var rows = await _db.CachedTableAsync<WarriorArchetypeEquipmentEntity>();
        return rows.GroupBy(r => r.EquipmentItemId).ToDictionary(g => g.Key, g => g.Select(r => r.WarriorArchetypeId).ToList());
    }

    private async Task<Dictionary<int, List<SpecialRule>>> LoadEquipmentSpecialRulesAsync(string languageCode)
    {
        var rulesById = (await GetSpecialRulesAsync(languageCode)).ToDictionary(r => r.Id);
        var links = await _db.CachedTableAsync<EquipmentItemSpecialRuleEntity>();
        return links.GroupBy(l => l.EquipmentItemId)
            .ToDictionary(g => g.Key, g => g.Select(l => rulesById[l.SpecialRuleId]).ToList());
    }

    /// <summary>Same pattern as LoadEquipmentSpecialRulesAsync - rules permanently granted by an Injury
    /// (e.g. Stupidity/Frenzy from Madness, 24), merged into the carrying Warrior's own SpecialRules chip
    /// list by WarbandDetailViewModel.ToRow.</summary>
    private async Task<Dictionary<int, List<SpecialRule>>> LoadInjurySpecialRulesAsync(string languageCode)
    {
        var rulesById = (await GetSpecialRulesAsync(languageCode)).ToDictionary(r => r.Id);
        var links = await _db.CachedTableAsync<InjurySpecialRuleEntity>();
        return links.GroupBy(l => l.InjuryId)
            .ToDictionary(g => g.Key, g => g.Select(l => rulesById[l.SpecialRuleId]).ToList());
    }

    /// <summary>Replace-all: deletes the item's existing restriction rows and inserts the current list -
    /// no diffing needed at this scale.</summary>
    private async Task SaveEquipmentRestrictionsAsync(int equipmentItemId, List<int> warbandArchetypeIds)
    {
        await ExecuteRawDeleteAsync<WarbandArchetypeEquipmentEntity>("DELETE FROM WarbandArchetypeEquipmentEntity WHERE EquipmentItemId = ?", equipmentItemId);
        foreach (var warbandArchetypeId in warbandArchetypeIds)
            await _db.Connection.InsertAsync(new WarbandArchetypeEquipmentEntity { EquipmentItemId = equipmentItemId, WarbandArchetypeId = warbandArchetypeId });
    }

    private async Task SaveEquipmentWarriorRestrictionsAsync(int equipmentItemId, List<int> warriorArchetypeIds)
    {
        await ExecuteRawDeleteAsync<WarriorArchetypeEquipmentEntity>("DELETE FROM WarriorArchetypeEquipmentEntity WHERE EquipmentItemId = ?", equipmentItemId);
        foreach (var warriorArchetypeId in warriorArchetypeIds)
            await _db.Connection.InsertAsync(new WarriorArchetypeEquipmentEntity { EquipmentItemId = equipmentItemId, WarriorArchetypeId = warriorArchetypeId });
    }

    private async Task SaveEquipmentSpecialRulesAsync(int equipmentItemId, List<SpecialRule> specialRules)
    {
        await ExecuteRawDeleteAsync<EquipmentItemSpecialRuleEntity>("DELETE FROM EquipmentItemSpecialRuleEntity WHERE EquipmentItemId = ?", equipmentItemId);
        foreach (var rule in specialRules)
            await _db.Connection.InsertAsync(new EquipmentItemSpecialRuleEntity { EquipmentItemId = equipmentItemId, SpecialRuleId = rule.Id });
    }

    /// <summary>Replace-all membership of an EquipmentList's items - distinct from
    /// SaveEquipmentRestrictionsAsync (warband-gated Rare/Trading-Post channel).</summary>
    private async Task SaveEquipmentListItemsAsync(int equipmentListId, List<int> equipmentItemIds)
    {
        await ExecuteRawDeleteAsync<EquipmentListItemEntity>("DELETE FROM EquipmentListItemEntity WHERE EquipmentListId = ?", equipmentListId);
        foreach (var equipmentItemId in equipmentItemIds)
            await _db.Connection.InsertAsync(new EquipmentListItemEntity { EquipmentListId = equipmentListId, EquipmentItemId = equipmentItemId });
    }

    private async Task SaveSkillRestrictionsAsync(int skillId, List<int> warbandArchetypeIds)
    {
        await ExecuteRawDeleteAsync<WarbandArchetypeSkillEntity>("DELETE FROM WarbandArchetypeSkillEntity WHERE SkillId = ?", skillId);
        foreach (var warbandArchetypeId in warbandArchetypeIds)
            await _db.Connection.InsertAsync(new WarbandArchetypeSkillEntity { SkillId = skillId, WarbandArchetypeId = warbandArchetypeId });
    }

    private async Task SaveSkillWarriorRestrictionsAsync(int skillId, List<int> warriorArchetypeIds)
    {
        await ExecuteRawDeleteAsync<WarriorArchetypeSkillEntity>("DELETE FROM WarriorArchetypeSkillEntity WHERE SkillId = ?", skillId);
        foreach (var warriorArchetypeId in warriorArchetypeIds)
            await _db.Connection.InsertAsync(new WarriorArchetypeSkillEntity { SkillId = skillId, WarriorArchetypeId = warriorArchetypeId });
    }

    private async Task SaveHiredSwordRestrictionsAsync(int hiredSwordId, List<int> warbandArchetypeIds)
    {
        await ExecuteRawDeleteAsync<WarbandArchetypeHiredSwordEntity>("DELETE FROM WarbandArchetypeHiredSwordEntity WHERE HiredSwordId = ?", hiredSwordId);
        foreach (var warbandArchetypeId in warbandArchetypeIds)
            await _db.Connection.InsertAsync(new WarbandArchetypeHiredSwordEntity { HiredSwordId = hiredSwordId, WarbandArchetypeId = warbandArchetypeId });
    }

    private async Task SaveHiredSwordEquipmentAsync(int hiredSwordId, List<int> equipmentItemIds, List<List<int>> choices)
    {
        await ExecuteRawDeleteAsync<HiredSwordEquipmentEntity>("DELETE FROM HiredSwordEquipmentEntity WHERE HiredSwordId = ?", hiredSwordId);
        foreach (var equipmentItemId in equipmentItemIds)
            await _db.Connection.InsertAsync(new HiredSwordEquipmentEntity { HiredSwordId = hiredSwordId, EquipmentItemId = equipmentItemId });
        // Un lot vide ne se stocke pas (aucune ligne) : il disparaît à la relecture, les suivants se renumérotent.
        var choiceIndex = 0;
        foreach (var choice in choices.Where(c => c.Count > 0))
        {
            foreach (var equipmentItemId in choice)
                await _db.Connection.InsertAsync(new HiredSwordEquipmentEntity { HiredSwordId = hiredSwordId, EquipmentItemId = equipmentItemId, ChoiceIndex = choiceIndex });
            choiceIndex++;
        }
    }

    private async Task SaveHiredSwordSpecialRulesAsync(int hiredSwordId, List<SpecialRule> specialRules)
    {
        await ExecuteRawDeleteAsync<HiredSwordSpecialRuleEntity>("DELETE FROM HiredSwordSpecialRuleEntity WHERE HiredSwordId = ?", hiredSwordId);
        foreach (var rule in specialRules)
            await _db.Connection.InsertAsync(new HiredSwordSpecialRuleEntity { HiredSwordId = hiredSwordId, SpecialRuleId = rule.Id });
    }

    public async Task SaveWarbandArchetypeAsync(WarbandArchetype archetype, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(archetype, languageCode);

        if (archetype.Id == 0)
        {
            var entity = archetype.ToEntity();
            await _db.Connection.InsertAsync(entity);
            archetype.Id = entity.Id;
        }
        else
        {
            var existing = await _db.Connection.FindAsync<WarbandArchetypeEntity>(archetype.Id);
            if (existing?.Source == ContentSource.Official) archetype.Source = ContentSource.Modified;
            await _db.Connection.UpdateAsync(archetype.ToEntity());
        }

        await SaveWarbandSpecialRulesAsync(archetype.Id, archetype.SpecialRules);
        await SaveWarbandMagicSchoolsAsync(archetype.Id, archetype.MagicSchools);
    }

    public async Task SaveWarriorArchetypeAsync(WarriorArchetype archetype, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(archetype, languageCode);

        if (archetype.Id == 0)
        {
            var entity = archetype.ToEntity();
            await _db.Connection.InsertAsync(entity);
            archetype.Id = entity.Id;
        }
        else
        {
            var existing = await _db.Connection.FindAsync<WarriorArchetypeEntity>(archetype.Id);
            if (existing?.Source == ContentSource.Official) archetype.Source = ContentSource.Modified;
            await _db.Connection.UpdateAsync(archetype.ToEntity());
        }

        await SaveWarriorSpecialRulesAsync(archetype.Id, archetype.SpecialRules);
    }

    public async Task SaveEquipmentItemAsync(EquipmentItem item, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(item, languageCode);

        if (item.Id == 0)
        {
            var entity = item.ToEntity();
            await _db.Connection.InsertAsync(entity);
            item.Id = entity.Id;
        }
        else
        {
            var existing = await _db.Connection.FindAsync<EquipmentItemEntity>(item.Id);
            if (existing?.Source == ContentSource.Official) item.Source = ContentSource.Modified;
            await _db.Connection.UpdateAsync(item.ToEntity());
        }

        await SaveEquipmentRestrictionsAsync(item.Id, item.RestrictedToWarbandArchetypeIds);
        await SaveEquipmentWarriorRestrictionsAsync(item.Id, item.RestrictedToWarriorArchetypeIds);
        await SaveEquipmentSpecialRulesAsync(item.Id, item.SpecialRules);
    }

    public async Task SaveEquipmentListAsync(EquipmentList list, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(list, languageCode);

        if (list.Id == 0)
        {
            var entity = list.ToEntity();
            await _db.Connection.InsertAsync(entity);
            list.Id = entity.Id;
        }
        else
        {
            var existing = await _db.Connection.FindAsync<EquipmentListEntity>(list.Id);
            if (existing?.Source == ContentSource.Official) list.Source = ContentSource.Modified;
            await _db.Connection.UpdateAsync(list.ToEntity());
        }

        await SaveEquipmentListItemsAsync(list.Id, list.ItemIds);
    }

    public async Task SaveSkillAsync(Skill skill, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(skill, languageCode);

        if (skill.Id == 0)
        {
            var entity = skill.ToEntity();
            await _db.Connection.InsertAsync(entity);
            skill.Id = entity.Id;
        }
        else
        {
            var existing = await _db.Connection.FindAsync<SkillEntity>(skill.Id);
            if (existing?.Source == ContentSource.Official) skill.Source = ContentSource.Modified;
            await _db.Connection.UpdateAsync(skill.ToEntity());
        }

        await SaveSkillRestrictionsAsync(skill.Id, skill.RestrictedToWarbandArchetypeIds);
        await SaveSkillWarriorRestrictionsAsync(skill.Id, skill.RestrictedToWarriorArchetypeIds);
    }

    public async Task SaveHiredSwordAsync(HiredSword hiredSword, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(hiredSword, languageCode);

        if (hiredSword.Id == 0)
        {
            var entity = hiredSword.ToEntity();
            await _db.Connection.InsertAsync(entity);
            hiredSword.Id = entity.Id;
        }
        else
        {
            var existing = await _db.Connection.FindAsync<HiredSwordEntity>(hiredSword.Id);
            if (existing?.Source == ContentSource.Official) hiredSword.Source = ContentSource.Modified;
            await _db.Connection.UpdateAsync(hiredSword.ToEntity());
        }

        await SaveHiredSwordRestrictionsAsync(hiredSword.Id, hiredSword.RestrictedToWarbandArchetypeIds);
        await SaveHiredSwordEquipmentAsync(hiredSword.Id, hiredSword.StartingEquipmentIds, hiredSword.StartingEquipmentChoices);
        await SaveHiredSwordSpecialRulesAsync(hiredSword.Id, hiredSword.SpecialRules);
    }

    public async Task SaveDramatisPersonaAsync(DramatisPersona dramatisPersona, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(dramatisPersona, languageCode);

        var previousPartnerId = dramatisPersona.Id == 0 ? null
            : (await _db.Connection.FindAsync<DramatisPersonaEntity>(dramatisPersona.Id))?.PairedWithDramatisPersonaId;
        var partnerChanged = dramatisPersona.PairedWithDramatisPersonaId != previousPartnerId;
        // Nouveau partenaire choisi ici : ce personnage devient la moitié principale (visible à la recherche) ; plus de
        // partenaire : il redevient un personnage seul, visible. Partenaire inchangé : rôles intacts (modifier la
        // moitié masquée ne doit pas inverser la paire).
        if (partnerChanged) dramatisPersona.IsHiddenFromSearchPicker = false;
        if (dramatisPersona.PairedWithDramatisPersonaId is null) dramatisPersona.PairDescription = null;

        if (dramatisPersona.Id == 0)
        {
            var entity = dramatisPersona.ToEntity();
            await _db.Connection.InsertAsync(entity);
            dramatisPersona.Id = entity.Id;
        }
        else
        {
            var existing = await _db.Connection.FindAsync<DramatisPersonaEntity>(dramatisPersona.Id);
            if (existing?.Source == ContentSource.Official) dramatisPersona.Source = ContentSource.Modified;
            await _db.Connection.UpdateAsync(dramatisPersona.ToEntity());
        }

        await SyncDramatisPersonaPartnerAsync(dramatisPersona.Id, dramatisPersona.PairedWithDramatisPersonaId, partnerChanged);
        await SaveDramatisPersonaRestrictionsAsync(dramatisPersona.Id, dramatisPersona.RestrictedToWarbandArchetypeIds);
        await SaveDramatisPersonaSpecialRulesAsync(dramatisPersona.Id, dramatisPersona.SpecialRules);
        await SaveDramatisPersonaEquipmentAsync(dramatisPersona.Id, dramatisPersona.StartingEquipmentIds);
        await SaveDramatisPersonaSkillsAsync(dramatisPersona.Id, dramatisPersona.Skills);
    }

    /// <summary>Lien de paire toujours symétrique (Ulli pointe vers Marquand et inversement) : le partenaire choisi pointe
    /// en retour vers ce personnage, et tout autre lien vers l'un ou l'autre est défait (un ancien partenaire redevient un
    /// personnage seul, visible à la recherche). Un nouveau partenaire est masqué de la recherche : il est recruté avec la
    /// moitié principale. Une ligne officielle touchée passe en Modifiée, comme toute édition.</summary>
    private async Task SyncDramatisPersonaPartnerAsync(int personaId, int? partnerId, bool partnerChanged)
    {
        var all = await _db.Connection.Table<DramatisPersonaEntity>().ToListAsync();
        foreach (var other in all.Where(o => o.Id != personaId))
        {
            var isPartner = other.Id == partnerId;
            var pointsHere = other.PairedWithDramatisPersonaId == personaId;
            var pointsToPartner = partnerId is not null && other.PairedWithDramatisPersonaId == partnerId;
            var changed = false;

            if (isPartner)
            {
                if (other.PairedWithDramatisPersonaId != personaId) { other.PairedWithDramatisPersonaId = personaId; changed = true; }
                if (partnerChanged && !other.IsHiddenFromSearchPicker) { other.IsHiddenFromSearchPicker = true; changed = true; }
                if (partnerChanged && other.PairDescriptionKey is not null) { other.PairDescriptionKey = null; changed = true; }
            }
            else if (pointsHere || pointsToPartner)
            {
                other.PairedWithDramatisPersonaId = null;
                other.IsHiddenFromSearchPicker = false;
                other.PairDescriptionKey = null;
                changed = true;
            }

            if (!changed) continue;
            if (other.Source == ContentSource.Official) other.Source = ContentSource.Modified;
            await _db.Connection.UpdateAsync(other);
        }
    }

    public async Task SaveInjuryAsync(Injury injury, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(injury, languageCode);

        if (injury.Id == 0)
        {
            var entity = injury.ToEntity();
            await _db.Connection.InsertAsync(entity);
            injury.Id = entity.Id;
            return;
        }

        var existing = await _db.Connection.FindAsync<InjuryEntity>(injury.Id);
        if (existing?.Source == ContentSource.Official) injury.Source = ContentSource.Modified;
        await _db.Connection.UpdateAsync(injury.ToEntity());
    }

    public async Task SaveSpellAsync(Spell spell, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(spell, languageCode);

        if (spell.Id == 0)
        {
            var entity = spell.ToEntity();
            await _db.Connection.InsertAsync(entity);
            spell.Id = entity.Id;
            return;
        }

        var existing = await _db.Connection.FindAsync<SpellEntity>(spell.Id);
        if (existing?.Source == ContentSource.Official) spell.Source = ContentSource.Modified;
        await _db.Connection.UpdateAsync(spell.ToEntity());
    }

    public async Task SaveSpecialRuleAsync(SpecialRule rule, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(rule, languageCode);

        if (rule.Id == 0)
        {
            var entity = rule.ToEntity();
            await _db.Connection.InsertAsync(entity);
            rule.Id = entity.Id;
            return;
        }

        var existing = await _db.Connection.FindAsync<SpecialRuleEntity>(rule.Id);
        if (existing?.Source == ContentSource.Official) rule.Source = ContentSource.Modified;
        await _db.Connection.UpdateAsync(rule.ToEntity());
    }

    public async Task SaveMutationAsync(Mutation mutation, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(mutation, languageCode);

        if (mutation.Id == 0)
        {
            var entity = mutation.ToEntity();
            await _db.Connection.InsertAsync(entity);
            mutation.Id = entity.Id;
        }
        else
        {
            var existing = await _db.Connection.FindAsync<MutationEntity>(mutation.Id);
            if (existing?.Source == ContentSource.Official) mutation.Source = ContentSource.Modified;
            await _db.Connection.UpdateAsync(mutation.ToEntity());
        }

        await SaveMutationRestrictionsAsync(mutation.Id, mutation.RestrictedToWarbandArchetypeIds);
    }

    public async Task SaveMagicSchoolAsync(MagicSchool school, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(school, languageCode);

        if (school.Id == 0)
        {
            var entity = school.ToEntity();
            await _db.Connection.InsertAsync(entity);
            school.Id = entity.Id;
            return;
        }

        var existing = await _db.Connection.FindAsync<MagicSchoolEntity>(school.Id);
        if (existing?.Source == ContentSource.Official) school.Source = ContentSource.Modified;
        await _db.Connection.UpdateAsync(school.ToEntity());
    }

    public async Task SaveRaceAsync(Race race, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(race, languageCode);

        if (race.Id == 0)
        {
            var entity = race.ToEntity();
            await _db.Connection.InsertAsync(entity);
            race.Id = entity.Id;
            return;
        }

        var existing = await _db.Connection.FindAsync<RaceEntity>(race.Id);
        if (existing?.Source == ContentSource.Official) race.Source = ContentSource.Modified;
        await _db.Connection.UpdateAsync(race.ToEntity());
    }

    public async Task SaveRacialProfileAsync(RacialProfile racialProfile, string languageCode)
    {
        await _db.Initialization;
        await ApplyTranslationsAsync(racialProfile, languageCode);

        if (racialProfile.Id == 0)
        {
            var entity = racialProfile.ToEntity();
            await _db.Connection.InsertAsync(entity);
            racialProfile.Id = entity.Id;
            return;
        }

        var existing = await _db.Connection.FindAsync<RacialProfileEntity>(racialProfile.Id);
        if (existing?.Source == ContentSource.Official) racialProfile.Source = ContentSource.Modified;
        await _db.Connection.UpdateAsync(racialProfile.ToEntity());
    }

    /// <summary>Writes Name (and Description, when non-blank) as the translation value for
    /// languageCode, allocating a key on first save - shared by all 5 Save*Async methods above since
    /// they otherwise only differ in entity type.</summary>
    private async Task ApplyTranslationsAsync(WarbandArchetype m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(WarriorArchetype m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(EquipmentItem m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(EquipmentList m, string languageCode) =>
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);

    private async Task ApplyTranslationsAsync(Skill m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(HiredSword m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(DramatisPersona m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
        // Description du duo (2026-11-14, éditable depuis le Codex) : portée par la moitié principale d'une paire.
        m.PairDescriptionKey = string.IsNullOrWhiteSpace(m.PairDescription)
            ? null
            : await SetTranslationAsync(m.PairDescriptionKey, languageCode, m.PairDescription);
    }

    private async Task ApplyTranslationsAsync(Injury m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(Spell m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(SpecialRule m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(Mutation m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(MagicSchool m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(Race m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    private async Task ApplyTranslationsAsync(RacialProfile m, string languageCode)
    {
        m.NameKey = await SetTranslationAsync(m.NameKey, languageCode, m.Name);
        m.DescriptionKey = string.IsNullOrWhiteSpace(m.Description)
            ? null
            : await SetTranslationAsync(m.DescriptionKey, languageCode, m.Description);
    }

    public async Task DeleteWarbandArchetypeAsync(int warbandArchetypeId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<WarbandArchetypeEntity>(warbandArchetypeId);
    }

    public async Task DeleteWarriorArchetypeAsync(int warriorArchetypeId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<WarriorArchetypeEntity>(warriorArchetypeId);
    }

    public async Task DeleteEquipmentItemAsync(int equipmentItemId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<EquipmentItemEntity>(equipmentItemId);
    }

    public async Task DeleteEquipmentListAsync(int equipmentListId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<EquipmentListEntity>(equipmentListId);
    }

    public async Task DeleteSkillAsync(int skillId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<SkillEntity>(skillId);
    }

    public async Task DeleteHiredSwordAsync(int hiredSwordId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<HiredSwordEntity>(hiredSwordId);
    }

    public async Task DeleteDramatisPersonaAsync(int dramatisPersonaId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<DramatisPersonaEntity>(dramatisPersonaId);
    }

    public async Task DeleteInjuryAsync(int injuryId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<InjuryEntity>(injuryId);
    }

    public async Task DeleteSpellAsync(int spellId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<SpellEntity>(spellId);
    }

    public async Task DeleteSpecialRuleAsync(int specialRuleId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<SpecialRuleEntity>(specialRuleId);
    }

    public async Task DeleteMutationAsync(int mutationId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<MutationEntity>(mutationId);
    }

    public async Task DeleteMagicSchoolAsync(int magicSchoolId)
    {
        await _db.Initialization;

        // Un Spell n'a pas de sens sans son école (Spell.MagicSchoolId non-nullable) - supprimer
        // l'école sans ses sorts laisserait des lignes SpellEntity orphelines.
        var orphanedSpells = (await _db.CachedTableAsync<SpellEntity>()).Where(s => s.MagicSchoolId == magicSchoolId).ToList();
        foreach (var spell in orphanedSpells)
            await _db.Connection.DeleteAsync<SpellEntity>(spell.Id);

        // Idem pour les octrois de bande (WarbandArchetypeMagicSchoolEntity) - une ligne orpheline ici
        // fait planter LoadWarbandMagicSchoolsAsync (KeyNotFoundException, l'école n'existe plus dans le
        // dictionnaire résolu depuis GetMagicSchoolsAsync).
        await ExecuteRawDeleteAsync<WarbandArchetypeMagicSchoolEntity>("DELETE FROM WarbandArchetypeMagicSchoolEntity WHERE MagicSchoolId = ?", magicSchoolId);

        await _db.Connection.DeleteAsync<MagicSchoolEntity>(magicSchoolId);
    }

    public async Task DeleteRaceAsync(int raceId)
    {
        await _db.Initialization;
        await _db.Connection.RunInTransactionAsync(connection =>
        {
            foreach (var warband in connection.Table<WarbandArchetypeEntity>().Where(w => w.RaceId == raceId).ToList())
            {
                warband.RaceId = 0;
                connection.Update(warband);
            }
            foreach (var warrior in connection.Table<WarriorArchetypeEntity>().Where(w => w.RaceId == raceId).ToList())
            {
                warrior.RaceId = null;
                connection.Update(warrior);
            }
            foreach (var hiredSword in connection.Table<HiredSwordEntity>().Where(h => h.RaceId == raceId).ToList())
            {
                hiredSword.RaceId = null;
                connection.Update(hiredSword);
            }
            foreach (var persona in connection.Table<DramatisPersonaEntity>().Where(p => p.RaceId == raceId).ToList())
            {
                persona.RaceId = null;
                connection.Update(persona);
            }
            foreach (var item in connection.Table<EquipmentItemEntity>().Where(i => i.NoEffectOnRaceIds != null).ToList())
            {
                var ids = Core.Rules.RaceRules.ParseIds(item.NoEffectOnRaceIds);
                if (!ids.Remove(raceId)) continue;
                item.NoEffectOnRaceIds = ids.Count == 0 ? null : string.Join(',', ids);
                connection.Update(item);
            }
            connection.Delete<RaceEntity>(raceId);
        });
    }

    public async Task<Core.Rules.RaceUsage> GetRaceUsageAsync(int raceId)
    {
        await _db.Initialization;
        return new Core.Rules.RaceUsage(
            (await _db.CachedTableAsync<WarbandArchetypeEntity>()).Count(w => w.RaceId == raceId),
            (await _db.CachedTableAsync<WarriorArchetypeEntity>()).Count(w => w.RaceId == raceId),
            (await _db.CachedTableAsync<HiredSwordEntity>()).Count(h => h.RaceId == raceId),
            (await _db.CachedTableAsync<DramatisPersonaEntity>()).Count(p => p.RaceId == raceId),
            (await _db.CachedTableAsync<EquipmentItemEntity>()).Count(i => Core.Rules.RaceRules.ParseIds(i.NoEffectOnRaceIds).Contains(raceId)));
    }

    public async Task DeleteRacialProfileAsync(int racialProfileId)
    {
        await _db.Initialization;
        await _db.Connection.DeleteAsync<RacialProfileEntity>(racialProfileId);
    }
}

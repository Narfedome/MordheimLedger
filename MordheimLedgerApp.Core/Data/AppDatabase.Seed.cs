// Stryker disable all : requêtes sqlite-net (arbres d'expression) - un mutant y empêche la traduction SQL et fausse les tests de mutation (voir MordheimLedgerApp.Tests/stryker-config.json).
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using MordheimLedgerApp.Core.Data.Entities;
using MordheimLedgerApp.Core.Data.Entities.Library;
using MordheimLedgerApp.Core.Models.Library;
using SQLite;

namespace MordheimLedgerApp.Core.Data;

/// <summary>Seed du contenu officiel depuis les JSON embarqués (Data/SeedData), empreinte du contenu.</summary>
public partial class AppDatabase
{
    /// <summary>The 15 warband seed file names - same list as SeedOfficialContentAsync's explicit
    /// SeedWarbandFromJsonAsync calls, duplicated here (rather than having that method iterate this
    /// array) so the ordered/commented call list there stays easy to scan on its own. Consumed by the
    /// official-id bridge (AppDatabase.OfficialIdBridge.cs), which needs to revisit every band file.</summary>
    internal static readonly string[] WarbandFileNames =
    [
        "Undead.json", "DwarfTreasureHunters.json", "Averlanders.json", "Ostlanders.json",
        "Reiklanders.json", "Middenheimers.json", "Marienburgers.json", "CarnivalOfChaos.json",
        "CultOfThePossessed.json", "OrcMob.json", "BeastmenRaiders.json", "WitchHunters.json",
        "SkavenOfClanEshin.json", "SistersOfSigmar.json", "Kislevites.json"
    ];

    /// <summary>Usage unique et « Sans effet sur » d'un objet de seed (catalogue commun ou fichier de bande).</summary>
    private void ApplySingleUse(EquipmentItem item, EquipmentSeedData eq)
    {
        item.SingleUse = eq.SingleUse;
        item.LostAfterOutOfActionOn = eq.LostAfterOutOfActionOn;
        item.LostAfterOutOfActionLeaderOnly = eq.LostAfterOutOfActionLeaderOnly;
        item.NoEffectOnRaceIds = eq.NoEffectOnRaceIds?.Select(id => _raceIdsByOfficialId[id]).ToList() ?? new List<int>();
    }

    /// <summary>Publication dont hérite ce que le seed crée sans source propre (voir PublishedSeedData) - posée par
    /// le propriétaire en cours (bande, objet, Franc-Tireur, Dramatis Persona, école, blessure) via
    /// InheritPublication.</summary>
    private PublicationRef _inheritedPublication;

    /// <summary>Donne à l'entrée sa publication (la sienne, sinon celle héritée) et la renvoie.</summary>
    private PublicationRef Publish(IPublished entry, PublishedSeedData seed)
    {
        var resolved = seed.ResolvePublication(_inheritedPublication);
        entry.Publication = resolved.Publication;
        entry.Grade = resolved.Grade;
        return resolved;
    }

    /// <summary>Ce que le seed crée jusqu'au Dispose hérite de cette publication ; le Dispose rétablit la précédente.</summary>
    private PublicationScope InheritPublication(PublicationRef publication)
    {
        var scope = new PublicationScope(this, _inheritedPublication);
        _inheritedPublication = publication;
        return scope;
    }

    private readonly struct PublicationScope(AppDatabase db, PublicationRef previous) : IDisposable
    {
        public void Dispose() => db._inheritedPublication = previous;
    }

    /// <summary>Objet du catalogue commun (Equipment.json) tel que le seed l'insère.</summary>
    private static EquipmentItem NewCommonEquipmentItem(EquipmentSeedData eq) => new()
    {
        OfficialId = eq.Id,
        Category = Enum.Parse<EquipmentCategory>(eq.Category),
        Cost = eq.Cost,
        Rarity = eq.Rarity,
        CostRandomMax = eq.CostRandomMax,
        Source = ContentSource.Official,
        IsFreeDagger = eq.IsFreeDagger,
        Movement = eq.Movement,
        WeaponSkill = eq.WeaponSkill,
        BallisticSkill = eq.BallisticSkill,
        Strength = eq.Strength,
        Toughness = eq.Toughness,
        Wounds = eq.Wounds,
        Initiative = eq.Initiative,
        Attacks = eq.Attacks,
        Leadership = eq.Leadership,
        GrantsSkillCategory = eq.GrantsSkillCategory is { } grantsSkillCategory ? Enum.Parse<SkillCategory>(grantsSkillCategory) : null,
        GrantsSpecificSkillOfficialId = eq.GrantsSpecificSkillId,
        GrantsRareItemSearchBonus = eq.GrantsRareItemSearchBonus,
        IsSellable = eq.IsSellable,
        GrantsBonusExplorationDice = eq.GrantsBonusExplorationDice,
        RaisesCharacteristicMax = eq.RaisesCharacteristicMax is { } raisedMax ? Enum.Parse<Rules.CharacteristicField>(raisedMax) : null,
        IsUniqueArtefact = eq.IsUniqueArtefact,
        IsExplorationOnly = eq.IsExplorationOnly
    };

    /// <summary>Caches find-or-create du seed : un id résolu contre d'anciennes tables n'a plus de sens après
    /// une réinitialisation ou une restauration.</summary>
    private void ClearSeedLookups()
    {
        _specialRuleIdsByOfficialId.Clear();
        _mutationIdsByOfficialId.Clear();
        _magicSchoolIdsByOfficialId.Clear();
        _equipmentIdsByOfficialId.Clear();
        _skillIdsByOfficialId.Clear();
        _racialProfileIdsByOfficialId.Clear();
        _raceIdsByOfficialId.Clear();
        _warbandArchetypeIdsByOfficialId.Clear();
        _pendingSharedRestrictions.Clear();
    }

    private async Task SeedOfficialContentAsync()
    {
        // The 7 common catalogs (Data/SeedData/SpecialRules.json, Equipment.json, Mutations.json,
        // Skills.json, Injuries.json, MagicSchools.json, ExplorationResults.json) must seed before any
        // warband file below - warband JSON files only declare rules/equipment/mutations/schools that
        // are genuinely THEIRS, and find-or-create-by-English-Name (SpecialRule/Mutation/MagicSchool) or
        // a plain unrestricted insert (Equipment/Skill/Injury) relies on the canonical row already
        // existing by the time a warband references it. Injuries.json/ExplorationResults.json aren't
        // referenced by any warband file at all (no per-band injury/exploration tables in the rulebook),
        // they just need to seed once. Equipment.json's core rulebook mounts (Cheval/Destrier/Chien de
        // guerre, EquipmentCategory.Animal) carry RestrictedToWarbandNames instead of a single-band flag
        // - band-only mounts (e.g. Orc Mob's Sanglier de guerre) stay declared directly in their own
        // warband file, same split as any other band-declared equipment.
        // Races en premier : objets (« Sans effet sur »), Francs-Tireurs, types de guerrier et Dramatis Personae en citent.
        await SeedRacesAsync();
        await SeedSpecialRulesAsync();
        await SeedEquipmentAsync();
        await SeedMutationsAsync();
        await SeedSkillsAsync();
        await SeedInjuriesAsync();
        // Avant SeedHiredSwordsAsync : le Sorcier ("Warlock") référence "Lesser Magic" par un stub
        // name-only (HiredSwordSeedData.MagicSchoolName, même idiome que les stubs SpecialRules/Mutations
        // d'un fichier de bande) résolu via le même cache find-or-create que celui-ci alimente - le
        // find-or-create renvoie l'id existant SANS jamais mettre à jour la Description si le nom a déjà
        // été créé par un stub, donc l'ordre importe ici comme pour les 15 fichiers de bande (voir la
        // note juste au-dessus) : school MagicSchools.json doit être LE créateur (avec sa vraie
        // Description), pas le stub. Bug réel trouvé le 2026-08-27 (DataServiceTests.
        // MagicSchools_AllHaveBilingualDescriptions) : Lesser Magic seedait sans description tant que
        // HiredSwords seedait en premier.
        await SeedMagicSchoolsAsync();
        await SeedHiredSwordsAsync();
        await SeedRacialProfilesAsync();
        // Pas ici : voir ResyncExplorationResultsAsync, appelée inconditionnellement depuis
        // InitializeAsync plutôt que gardée derrière le garde-fou "catalogue vide" de cette méthode.

        await SeedWarbandFromJsonAsync("Undead.json");
        await SeedWarbandFromJsonAsync("DwarfTreasureHunters.json");
        await SeedWarbandFromJsonAsync("Averlanders.json");
        await SeedWarbandFromJsonAsync("Ostlanders.json");
        await SeedWarbandFromJsonAsync("Reiklanders.json");
        await SeedWarbandFromJsonAsync("Middenheimers.json");
        await SeedWarbandFromJsonAsync("Marienburgers.json");
        await SeedWarbandFromJsonAsync("CarnivalOfChaos.json");
        await SeedWarbandFromJsonAsync("CultOfThePossessed.json");
        await SeedWarbandFromJsonAsync("OrcMob.json");
        await SeedWarbandFromJsonAsync("BeastmenRaiders.json");
        await SeedWarbandFromJsonAsync("WitchHunters.json");
        await SeedWarbandFromJsonAsync("SkavenOfClanEshin.json");
        await SeedWarbandFromJsonAsync("SistersOfSigmar.json");
        await SeedWarbandFromJsonAsync("Kislevites.json");

        // Après les 15 bandes (pas avant, contrairement à HiredSwords) : certains personnages référencent
        // par nom une Compétence propre à une bande (ex. Bertha/"Righteous Fury", propre aux Sœurs de
        // Sigmar - RestrictedToThisWarband dans SistersOfSigmar.json) via _skillIdsByOfficialId, qui
        // n'existe donc qu'une fois cette bande seedée. Conséquence positive : plus besoin de la passe de
        // résolution différée pour RestrictedToWarbandNames (voir SeedDramatisPersonaeAsync) - chaque
        // WarbandArchetypeId existe déjà, résolu directement via _warbandArchetypeIdsByOfficialId.
        await SeedDramatisPersonaeAsync();

        // Deferred resolution: common-catalog entries (Equipment/Skill/Mutation) that named several
        // bands via RestrictedToWarbandIds couldn't resolve a WarbandArchetypeId at seed time, since
        // none of the 15 warband files above had been seeded yet. Every band now exists, so resolve each
        // warband id against _warbandArchetypeIdsByOfficialId (throws on an unknown id - fail-fast,
        // surfaces a JSON typo at seed generation) and insert the matching join row.
        foreach (var pending in _pendingSharedRestrictions)
        {
            // SpecialRule's Hatred target isn't a join table (see SpecialRuleEntity.
            // HatredTargetWarbandArchetypeIds) - resolve every stem for this rule first, then write the
            // whole CSV list back in one update, rather than one join row per stem like the other 3 kinds.
            if (pending.Kind == SharedRestrictionKind.SpecialRule)
            {
                var targetIds = pending.WarbandOfficialIds.Select(id => _warbandArchetypeIdsByOfficialId[id]).ToList();
                var ruleEntity = await _db.Table<SpecialRuleEntity>().Where(r => r.Id == pending.ItemId).FirstAsync();
                ruleEntity.HatredTargetWarbandArchetypeIds = string.Join(',', targetIds);
                await _db.UpdateAsync(ruleEntity);
                continue;
            }

            // Skill's Hatred target mirrors SpecialRule's above - same CSV-write shape, same reason
            // (not a join table, see SkillEntity.HatredTargetWarbandArchetypeIds).
            if (pending.Kind == SharedRestrictionKind.SkillHatredTarget)
            {
                var targetIds = pending.WarbandOfficialIds.Select(id => _warbandArchetypeIdsByOfficialId[id]).ToList();
                var skillEntityForHatred = await _db.Table<SkillEntity>().Where(s => s.Id == pending.ItemId).FirstAsync();
                skillEntityForHatred.HatredTargetWarbandArchetypeIds = string.Join(',', targetIds);
                await _db.UpdateAsync(skillEntityForHatred);
                continue;
            }

            foreach (var warbandOfficialId in pending.WarbandOfficialIds)
            {
                var warbandArchetypeId = _warbandArchetypeIdsByOfficialId[warbandOfficialId];
                switch (pending.Kind)
                {
                    case SharedRestrictionKind.Equipment:
                        await _db.InsertAsync(new WarbandArchetypeEquipmentEntity { WarbandArchetypeId = warbandArchetypeId, EquipmentItemId = pending.ItemId });
                        break;
                    case SharedRestrictionKind.Skill:
                        await _db.InsertAsync(new WarbandArchetypeSkillEntity { WarbandArchetypeId = warbandArchetypeId, SkillId = pending.ItemId });
                        break;
                    case SharedRestrictionKind.Mutation:
                        await _db.InsertAsync(new WarbandArchetypeMutationEntity { WarbandArchetypeId = warbandArchetypeId, MutationId = pending.ItemId });
                        break;
                    case SharedRestrictionKind.HiredSword:
                        await _db.InsertAsync(new WarbandArchetypeHiredSwordEntity { WarbandArchetypeId = warbandArchetypeId, HiredSwordId = pending.ItemId });
                        break;
                }
            }
        }

        await _db.InsertOrReplaceAsync(new ContentMetaEntity { Key = SeedContent.FingerprintKey, Value = SeedContent.Fingerprint });
        await StoreOfficialContentHashesAsync();
    }

    /// <summary>Empreinte du contenu officiel reçu par cette base (voir SeedContent) - null pour une base
    /// installée avant ContentMetaEntity.</summary>
    public async Task<string?> GetContentFingerprintAsync()
    {
        await Initialization;
        return await ReadContentFingerprintAsync();
    }

    /// <summary>Le contenu officiel de cette base est-il celui embarqué dans l'appli ?</summary>
    public async Task<bool> IsOfficialContentUpToDateAsync() => await GetContentFingerprintAsync() == SeedContent.Fingerprint;

    private async Task<string?> ReadContentFingerprintAsync() =>
        (await _db.FindAsync<ContentMetaEntity>(SeedContent.FingerprintKey))?.Value;

    /// <summary>Deserializes an embedded Data/SeedData/*.json file and inserts its warband, warrior
    /// archetypes, band-specific equipment (with restriction rows where flagged) and spells - each
    /// translatable field gets a fresh key via SeedTranslationAsync, same as the Reiklander seed above.</summary>
    /// <summary>Deserializes one warband seed file into its full WarbandSeedData - shared by
    /// SeedWarbandFromJsonAsync (first-launch seeding) and BackfillWarriorArchetypeRacialProfileAsync
    /// (which re-reads all 15 files to resolve WarriorSeedData.RacialProfileName by English archetype
    /// name, since that's per-band JSON data rather than a shared lookup table).</summary>
    private static async Task<WarbandSeedData> LoadWarbandSeedDataAsync(string fileName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceName = assembly.GetManifestResourceNames().Single(n => n.EndsWith(fileName, StringComparison.Ordinal));
        await using var stream = assembly.GetManifestResourceStream(resourceName)!;
        return await JsonSerializer.DeserializeAsync<WarbandSeedData>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException($"Empty or invalid seed file: {fileName}");
    }

    private async Task SeedWarbandFromJsonAsync(string fileName)
    {
        var data = await LoadWarbandSeedDataAsync(fileName);

        var warband = new WarbandArchetype
        {
            OfficialId = data.Id,
            Source = ContentSource.Official,
            Grade = Enum.Parse<PublicationGrade>(data.Grade),
            StartingTreasury = data.StartingTreasury,
            SuccessorLearnsMagic = data.SuccessorLearnsMagic,
            MaxWarriors = data.MaxWarriors,
            MinWarriors = data.MinWarriors,
            ImagePath = data.ImagePath ?? string.Empty,
            // Indexeur direct (pas GetValueOrDefault) : une bande sans race reconnue dans Races.json
            // (typo, ou Races.json pas encore seedé avant celle-ci) doit planter à la génération plutôt
            // que silencieusement RaceId=0.
            RaceId = _raceIdsByOfficialId[data.RaceId],
            Publication = data.Publication
        };
        using var bandPublication = InheritPublication(new PublicationRef(warband.Publication, warband.Grade));
        warband.NameKey = await SeedTranslationAsync(data.Name.En, data.Name.Fr);
        warband.DescriptionKey = data.Description is null ? null : await SeedTranslationAsync(data.Description.En, data.Description.Fr);
        var warbandEntity = warband.ToEntity();
        await _db.InsertAsync(warbandEntity);
        _warbandArchetypeIdsByOfficialId[data.Id] = warbandEntity.Id;

        foreach (var sr in data.SpecialRules)
        {
            var ruleId = await FindOrCreateSpecialRuleAsync(sr);
            await _db.InsertAsync(new WarbandArchetypeSpecialRuleEntity { WarbandArchetypeId = warbandEntity.Id, SpecialRuleId = ruleId });
        }

        // Doit précéder le traitement de data.Spells plus bas : chaque Spell référence son école par
        // id (SpellSeedData.MagicSchoolId), résolu contre ce cache.
        foreach (var ms in data.MagicSchools)
        {
            var schoolId = await FindOrCreateMagicSchoolAsync(ms);
            await _db.InsertAsync(new WarbandArchetypeMagicSchoolEntity { WarbandArchetypeId = warbandEntity.Id, MagicSchoolId = schoolId });
        }

        // Doit précéder EquipmentLists (qui référence ces items par id) et Warriors (dont
        // EquipmentListId dépend des listes ci-dessous) - donc seedé avant les guerriers cette fois,
        // contrairement à SpecialRules/Skills qui restent après. RestrictedToWarriorIds ne peut pas
        // encore être résolu ici (les ids de guerrier n'existent pas), voir pendingEquipmentWarriorRestrictions.
        var pendingEquipmentWarriorRestrictions = new List<(int ItemId, List<string> WarriorOfficialIds)>();

        foreach (var eq in data.Equipment)
        {
            // Find-or-create par id (comme SpecialRule/Mutation/MagicSchool) - un objet Rare partagé par
            // plusieurs bandes avec des restrictions différentes (ex. Holy Tome : Warrior-Priest chez les
            // Répurgateurs, Héroïnes chez les Sœurs de Sigmar) garde le même id dans chaque fichier, donc
            // une seule ligne de catalogue, chaque bande n'ajoutant que SES propres lignes de restriction.
            int itemId;
            if (_equipmentIdsByOfficialId.TryGetValue(eq.Id, out var existingItemId))
            {
                itemId = existingItemId;
            }
            else
            {
                var item = new EquipmentItem
                {
                    OfficialId = eq.Id,
                    Category = Enum.Parse<EquipmentCategory>(eq.Category),
                    Cost = eq.Cost,
                    Rarity = eq.Rarity,
                    CostRandomMax = eq.CostRandomMax,
                    Source = ContentSource.Official
                };
                using var itemPublication = InheritPublication(Publish(item, eq));
                ApplySingleUse(item, eq);
                item.NameKey = await SeedTranslationAsync(eq.Name.En, eq.Name.Fr);
                item.DescriptionKey = eq.Description is null ? null : await SeedTranslationAsync(eq.Description.En, eq.Description.Fr);
                var itemEntity = item.ToEntity();
                await _db.InsertAsync(itemEntity);
                itemId = itemEntity.Id;
                _equipmentIdsByOfficialId[eq.Id] = itemId;

                foreach (var sr in eq.SpecialRules)
                {
                    var ruleId = await FindOrCreateSpecialRuleAsync(sr);
                    await _db.InsertAsync(new EquipmentItemSpecialRuleEntity { EquipmentItemId = itemId, SpecialRuleId = ruleId });
                }
            }

            if (eq.RestrictedToThisWarband)
                await _db.InsertAsync(new WarbandArchetypeEquipmentEntity { WarbandArchetypeId = warbandEntity.Id, EquipmentItemId = itemId });

            if (eq.RestrictedToWarriorIds is { Count: > 0 } eqWarriorIds)
                pendingEquipmentWarriorRestrictions.Add((itemId, eqWarriorIds));
        }

        // Résout EquipmentListSeedData.ItemIds contre tout le catalogue déjà seedé (Equipment.json +
        // les objets propres à cette bande ci-dessus) - construit equipmentListIdsByOfficialId, consommé
        // juste en dessous par WarriorSeedData.EquipmentListId.
        var equipmentListIdsByOfficialId = new Dictionary<string, int>();
        foreach (var el in data.EquipmentLists)
        {
            var list = new EquipmentList { OfficialId = el.Id, WarbandArchetypeId = warbandEntity.Id, Source = ContentSource.Official };
            list.NameKey = await SeedTranslationAsync(el.Name.En, el.Name.Fr);
            var listEntity = list.ToEntity();
            await _db.InsertAsync(listEntity);
            equipmentListIdsByOfficialId[el.Id] = listEntity.Id;

            foreach (var itemOfficialId in el.ItemIds)
                await _db.InsertAsync(new EquipmentListItemEntity { EquipmentListId = listEntity.Id, EquipmentItemId = _equipmentIdsByOfficialId[itemOfficialId] });
        }

        // Id officiel -> id en base, alimenté ci-dessous pour résoudre les RestrictedToWarriorIds de cette
        // même bande (équipement et compétences).
        var warriorIdsByOfficialId = new Dictionary<string, int>();

        foreach (var w in data.Warriors)
        {
            var warrior = new WarriorArchetype
            {
                OfficialId = w.Id,
                WarbandArchetypeId = warbandEntity.Id,
                IsHero = w.IsHero,
                Cost = w.Cost,
                MaxCount = w.MaxCount,
                MinCount = w.MinCount,
                StartingExperience = w.StartingExperience,
                Movement = w.Movement,
                MovementOverride = w.MovementOverride,
                WeaponSkill = w.WeaponSkill,
                BallisticSkill = w.BallisticSkill,
                Strength = w.Strength,
                Toughness = w.Toughness,
                Wounds = w.Wounds,
                Initiative = w.Initiative,
                Attacks = w.Attacks,
                Leadership = w.Leadership,
                Source = ContentSource.Official,
                IsSpellcaster = w.IsSpellcaster,
                CanBuyMutations = w.CanBuyMutations,
                MustStartWithMutation = w.MustStartWithMutation,
                EquipmentListId = w.EquipmentListId is null ? null : equipmentListIdsByOfficialId[w.EquipmentListId],
                CanUseEquipment = w.CanUseEquipment,
                AllowedSkillCategories = w.SkillCategories.Select(Enum.Parse<SkillCategory>).ToList(),
                IsLargeCreature = w.IsLargeCreature,
                GainsExperience = w.GainsExperience,
                IsLeader = w.IsLeader,
                IsDesignatedSuccessor = w.IsDesignatedSuccessor,
                CanBeRehiredAfterDeath = w.CanBeRehiredAfterDeath,
                // 0 (jamais fail-fast, contrairement à WarbandArchetype.RaceId ci-dessus) si : (a)
                // w.RacialProfileId est null (archétype qui ne gagne jamais d'Expérience - Zombie/
                // Loup Funeste/Chien de guerre/Squig des Cavernes/Troll/Rats géants - l'étape
                // Progression ne se déclenche jamais pour lui, voir WarriorOutcomeRow.
                // ShowsInExperienceStep, donc ses maximums raciaux ne sont jamais consultés) ; ou (b) le
                // profil référencé n'existe pas (encore) dans RacialProfiles.json - référence en avance
                // volontaire (ex. "profile.rat-ogre"). 0 se comporte comme "aucun maximum connu, ne
                // bloque jamais" (voir Warrior.MaxWeaponSkill etc., nullable) plutôt que "plafonné à 0" -
                // ajouter le profil manquant plus tard suffit à l'activer, aucun changement de code requis.
                RacialProfileId = w.RacialProfileId is { } racialProfileOfficialId
                    && _racialProfileIdsByOfficialId.TryGetValue(racialProfileOfficialId, out var racialProfileId)
                        ? racialProfileId
                        : 0,
                // Races.json est seedé avant les bandes : une race inconnue est une faute de frappe, fail-fast.
                RaceId = w.RaceId is { } warriorRaceOfficialId ? _raceIdsByOfficialId[warriorRaceOfficialId] : null
            };
            Publish(warrior, w);
            warrior.NameKey = await SeedTranslationAsync(w.Name.En, w.Name.Fr);
            warrior.DescriptionKey = w.Description is null ? null : await SeedTranslationAsync(w.Description.En, w.Description.Fr);
            var warriorEntity = warrior.ToEntity();
            await _db.InsertAsync(warriorEntity);
            warriorIdsByOfficialId[w.Id] = warriorEntity.Id;

            foreach (var sr in w.SpecialRules)
            {
                var ruleId = await FindOrCreateSpecialRuleAsync(sr);
                await _db.InsertAsync(new WarriorArchetypeSpecialRuleEntity { WarriorArchetypeId = warriorEntity.Id, SpecialRuleId = ruleId });
            }
        }

        // Différé depuis la boucle Equipment ci-dessus - les ids de guerrier n'existaient pas encore.
        foreach (var (itemId, warriorOfficialIds) in pendingEquipmentWarriorRestrictions)
        {
            foreach (var warriorOfficialId in warriorOfficialIds)
                await _db.InsertAsync(new WarriorArchetypeEquipmentEntity { EquipmentItemId = itemId, WarriorArchetypeId = warriorIdsByOfficialId[warriorOfficialId] });
        }

        foreach (var sk in data.Skills)
        {
            var skill = new Skill
            {
                OfficialId = sk.Id,
                Category = Enum.Parse<SkillCategory>(sk.Category),
                Source = ContentSource.Official,
                Effects = sk.Effects ?? new List<SkillEffect>()
            };
            Publish(skill, sk);
            skill.NameKey = await SeedTranslationAsync(sk.Name.En, sk.Name.Fr);
            skill.DescriptionKey = sk.Description is null ? null : await SeedTranslationAsync(sk.Description.En, sk.Description.Fr);
            var skillEntity = skill.ToEntity();
            await _db.InsertAsync(skillEntity);
            _skillIdsByOfficialId[sk.Id] = skillEntity.Id;

            if (sk.RestrictedToThisWarband)
                await _db.InsertAsync(new WarbandArchetypeSkillEntity { WarbandArchetypeId = warbandEntity.Id, SkillId = skillEntity.Id });

            if (sk.RestrictedToWarriorIds is { Count: > 0 } skWarriorIds)
            {
                foreach (var warriorOfficialId in skWarriorIds)
                    await _db.InsertAsync(new WarriorArchetypeSkillEntity { WarriorArchetypeId = warriorIdsByOfficialId[warriorOfficialId], SkillId = skillEntity.Id });
            }

            if (sk.HatredTargetWarbandIds is { Count: > 0 } hatredTargetIds)
                _pendingSharedRestrictions.Add(new PendingSharedRestriction(SharedRestrictionKind.SkillHatredTarget, skillEntity.Id, hatredTargetIds));
        }

        foreach (var sp in data.Spells)
        {
            var spell = new Spell
            {
                OfficialId = sp.Id,
                MagicSchoolId = _magicSchoolIdsByOfficialId[sp.MagicSchoolId],
                RollValue = sp.RollValue,
                Difficulty = sp.Difficulty,
                Source = ContentSource.Official
            };
            Publish(spell, sp);
            spell.NameKey = await SeedTranslationAsync(sp.Name.En, sp.Name.Fr);
            spell.DescriptionKey = sp.Description is null ? null : await SeedTranslationAsync(sp.Description.En, sp.Description.Fr);
            await _db.InsertAsync(spell.ToEntity());
        }

        foreach (var mu in data.Mutations)
            await FindOrCreateMutationAsync(mu, warbandEntity.Id);
    }

    /// <summary>Deserializes an embedded Data/SeedData/*.json file that is a bare top-level array (the 5
    /// common catalogs, as opposed to the warband files' single top-level object) - same embedded-
    /// resource lookup as SeedWarbandFromJsonAsync.</summary>
    private static async Task<List<T>> LoadSeedArrayAsync<T>(string fileName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceName = assembly.GetManifestResourceNames().Single(n => n.EndsWith(fileName, StringComparison.Ordinal));
        await using var stream = assembly.GetManifestResourceStream(resourceName)!;
        return await JsonSerializer.DeserializeAsync<List<T>>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException($"Empty or invalid seed file: {fileName}");
    }

    private async Task SeedSpecialRulesAsync()
    {
        foreach (var sr in await LoadSeedArrayAsync<SpecialRuleSeedData>("SpecialRules.json"))
            await FindOrCreateSpecialRuleAsync(sr);
    }

    /// <summary>Plain insert, no dedup lookup needed - Equipment.json is hand-authored to be duplicate-
    /// free internally, and after this runs no warband file declares any of these names anymore.</summary>
    private async Task SeedEquipmentAsync()
    {
        foreach (var eq in await LoadSeedArrayAsync<EquipmentSeedData>("Equipment.json"))
        {
            var item = NewCommonEquipmentItem(eq);
            using var itemPublication = InheritPublication(Publish(item, eq));
            ApplySingleUse(item, eq);
            item.NameKey = await SeedTranslationAsync(eq.Name.En, eq.Name.Fr);
            item.DescriptionKey = eq.Description is null ? null : await SeedTranslationAsync(eq.Description.En, eq.Description.Fr);
            var itemEntity = item.ToEntity();
            await _db.InsertAsync(itemEntity);
            _equipmentIdsByOfficialId[eq.Id] = itemEntity.Id;

            foreach (var sr in eq.SpecialRules)
            {
                var ruleId = await FindOrCreateSpecialRuleAsync(sr);
                await _db.InsertAsync(new EquipmentItemSpecialRuleEntity { EquipmentItemId = itemEntity.Id, SpecialRuleId = ruleId });
            }

            if (eq.RestrictedToWarbandIds is { Count: > 0 } eqWarbandIds)
                _pendingSharedRestrictions.Add(new PendingSharedRestriction(SharedRestrictionKind.Equipment, itemEntity.Id, eqWarbandIds));
        }
    }

    private async Task SeedMutationsAsync()
    {
        foreach (var mu in await LoadSeedArrayAsync<MutationSeedData>("Mutations.json"))
            await FindOrCreateMutationAsync(mu, warbandArchetypeId: null);
    }

    /// <summary>Plain insert, no dedup - first (and, for the standard 5 skill lists, only) source of
    /// Skill data in the whole seed pipeline.</summary>
    private async Task SeedSkillsAsync()
    {
        foreach (var sk in await LoadSeedArrayAsync<SkillSeedData>("Skills.json"))
        {
            var skill = new Skill
            {
                OfficialId = sk.Id,
                Category = Enum.Parse<SkillCategory>(sk.Category),
                Source = ContentSource.Official,
                Effects = sk.Effects ?? new List<SkillEffect>()
            };
            Publish(skill, sk);
            skill.NameKey = await SeedTranslationAsync(sk.Name.En, sk.Name.Fr);
            skill.DescriptionKey = sk.Description is null ? null : await SeedTranslationAsync(sk.Description.En, sk.Description.Fr);
            var skillEntity = skill.ToEntity();
            await _db.InsertAsync(skillEntity);
            _skillIdsByOfficialId[sk.Id] = skillEntity.Id;

            if (sk.RestrictedToWarbandIds is { Count: > 0 } skWarbandIds)
                _pendingSharedRestrictions.Add(new PendingSharedRestriction(SharedRestrictionKind.Skill, skillEntity.Id, skWarbandIds));

            if (sk.HatredTargetWarbandIds is { Count: > 0 } skHatredTargetIds)
                _pendingSharedRestrictions.Add(new PendingSharedRestriction(SharedRestrictionKind.SkillHatredTarget, skillEntity.Id, skHatredTargetIds));
        }
    }

    /// <summary>Plain insert, no dedup - the only source of HiredSword data in the seed pipeline. Runs
    /// after SeedEquipmentAsync (needs _equipmentIdsByOfficialId populated to resolve
    /// StartingEquipmentIds) and before any SeedWarbandFromJsonAsync call (its RestrictedToWarbandIds
    /// needs the same deferred-resolution pass as Equipment/Skill/Mutation, see SeedOfficialContentAsync).</summary>
    private async Task SeedHiredSwordsAsync()
    {
        foreach (var hs in await LoadSeedArrayAsync<HiredSwordSeedData>("HiredSwords.json"))
        {
            var hiredSword = new HiredSword
            {
                OfficialId = hs.Id,
                HireCost = hs.HireCost,
                Upkeep = hs.Upkeep,
                BaseRating = hs.BaseRating,
                Movement = hs.Movement,
                WeaponSkill = hs.WeaponSkill,
                BallisticSkill = hs.BallisticSkill,
                Strength = hs.Strength,
                Toughness = hs.Toughness,
                Wounds = hs.Wounds,
                Initiative = hs.Initiative,
                Attacks = hs.Attacks,
                Leadership = hs.Leadership,
                AllowedSkillCategories = hs.AllowedSkillCategories.Select(Enum.Parse<SkillCategory>).ToList(),
                Source = ContentSource.Official
            };
            // MagicSchools.json est seedé juste avant (voir SeedOfficialContentAsync) - une école inconnue
            // est une faute de frappe dans le JSON, fail-fast.
            if (hs.MagicSchoolId is { } magicSchoolOfficialId)
                hiredSword.MagicSchoolId = _magicSchoolIdsByOfficialId[magicSchoolOfficialId];
            if (hs.RaceId is { } hiredSwordRaceOfficialId)
                hiredSword.RaceId = _raceIdsByOfficialId[hiredSwordRaceOfficialId];
            using var hiredSwordPublication = InheritPublication(Publish(hiredSword, hs));
            hiredSword.NameKey = await SeedTranslationAsync(hs.Name.En, hs.Name.Fr);
            hiredSword.DescriptionKey = hs.Description is null ? null : await SeedTranslationAsync(hs.Description.En, hs.Description.Fr);
            var entity = hiredSword.ToEntity();
            await _db.InsertAsync(entity);

            foreach (var itemOfficialId in hs.StartingEquipmentIds)
                await _db.InsertAsync(new HiredSwordEquipmentEntity { HiredSwordId = entity.Id, EquipmentItemId = HiredSwordEquipmentId(itemOfficialId) });
            for (var choiceIndex = 0; choiceIndex < hs.StartingEquipmentChoices.Count; choiceIndex++)
                foreach (var itemOfficialId in hs.StartingEquipmentChoices[choiceIndex])
                    await _db.InsertAsync(new HiredSwordEquipmentEntity { HiredSwordId = entity.Id, EquipmentItemId = HiredSwordEquipmentId(itemOfficialId), ChoiceIndex = choiceIndex });

            foreach (var sr in hs.SpecialRules)
            {
                var ruleId = await FindOrCreateSpecialRuleAsync(sr);
                await _db.InsertAsync(new HiredSwordSpecialRuleEntity { HiredSwordId = entity.Id, SpecialRuleId = ruleId });
            }

            if (hs.RestrictedToWarbandIds is { Count: > 0 } hsWarbandIds)
                _pendingSharedRestrictions.Add(new PendingSharedRestriction(SharedRestrictionKind.HiredSword, entity.Id, hsWarbandIds));
        }
    }

    private int HiredSwordEquipmentId(string itemOfficialId) =>
        _equipmentIdsByOfficialId.TryGetValue(itemOfficialId, out var itemId)
            ? itemId
            : throw new InvalidOperationException($"HiredSwords.json references unknown equipment '{itemOfficialId}'");

    /// <summary>Plain insert, no dedup - the only source of DramatisPersona data in the seed pipeline.
    /// Runs AFTER all 15 SeedWarbandFromJsonAsync calls (unlike SeedHiredSwordsAsync, which runs before
    /// them) - some characters reference a band-exclusive Skill (e.g. Bertha/"Righteous Fury",
    /// RestrictedToThisWarband in SistersOfSigmar.json), which only exists in _skillIdsByOfficialId once
    /// that band has seeded. Side benefit: every WarbandArchetypeId already exists by this point, so
    /// RestrictedToWarbandIds resolves directly via _warbandArchetypeIdsByOfficialId - no deferred-
    /// resolution pass needed here, unlike Equipment/Skill/Mutation/HiredSword (see
    /// SeedOfficialContentAsync).</summary>
    private async Task SeedDramatisPersonaeAsync()
    {
        // Résolution différée du pairage Ulli/Marquand (2026-09-01, "vous devez les recruter tous les
        // deux") - Marquand référence Ulli AVANT qu'elle n'existe (elle vient après lui dans le fichier).
        // Peuplé pendant la boucle, résolu juste après (les deux entrées existent alors forcément).
        var personaIdsByOfficialId = new Dictionary<string, int>();
        var pendingPairings = new List<(int EntityId, string PairedWithOfficialId)>();

        foreach (var dp in await LoadSeedArrayAsync<DramatisPersonaSeedData>("DramatisPersonae.json"))
        {
            var persona = new DramatisPersona
            {
                OfficialId = dp.Id,
                Movement = dp.Movement,
                WeaponSkill = dp.WeaponSkill,
                BallisticSkill = dp.BallisticSkill,
                Strength = dp.Strength,
                Toughness = dp.Toughness,
                Wounds = dp.Wounds,
                Initiative = dp.Initiative,
                Attacks = dp.Attacks,
                Leadership = dp.Leadership,
                FeeKind = Enum.Parse<DramatisPersonaHireFeeKind>(dp.FeeKind),
                HireCost = dp.HireCost,
                Upkeep = dp.Upkeep,
                RatingBonus = dp.RatingBonus,
                IsWanderer = dp.IsWanderer,
                RequiresRatingDisadvantage = dp.RequiresRatingDisadvantage,
                RequiresCooldownBeforeResearch = dp.RequiresCooldownBeforeResearch,
                IsHiddenFromSearchPicker = dp.HiddenFromSearchPicker,
                Source = ContentSource.Official
            };
            if (dp.MagicSchoolId is { } magicSchoolOfficialId)
                persona.MagicSchoolId = _magicSchoolIdsByOfficialId[magicSchoolOfficialId];
            if (dp.RaceId is { } personaRaceOfficialId)
                persona.RaceId = _raceIdsByOfficialId[personaRaceOfficialId];
            if (dp.AlternativePaymentItemId is { } alternativePaymentItemOfficialId)
            {
                if (!_equipmentIdsByOfficialId.TryGetValue(alternativePaymentItemOfficialId, out var alternativePaymentItemId))
                    throw new InvalidOperationException($"DramatisPersonae.json references unknown equipment '{alternativePaymentItemOfficialId}'");
                persona.AlternativePaymentItemId = alternativePaymentItemId;
            }
            using var personaPublication = InheritPublication(Publish(persona, dp));
            persona.NameKey = await SeedTranslationAsync(dp.Name.En, dp.Name.Fr);
            persona.DescriptionKey = dp.Description is null ? null : await SeedTranslationAsync(dp.Description.En, dp.Description.Fr);
            persona.PairDescriptionKey = dp.PairDescription is null ? null : await SeedTranslationAsync(dp.PairDescription.En, dp.PairDescription.Fr);
            var entity = persona.ToEntity();
            await _db.InsertAsync(entity);
            personaIdsByOfficialId[dp.Id] = entity.Id;
            if (dp.PairedWithPersonaId is { } pairedWithOfficialId)
                pendingPairings.Add((entity.Id, pairedWithOfficialId));

            foreach (var sr in dp.SpecialRules)
            {
                var ruleId = await FindOrCreateSpecialRuleAsync(sr);
                await _db.InsertAsync(new DramatisPersonaSpecialRuleEntity { DramatisPersonaId = entity.Id, SpecialRuleId = ruleId });
            }

            foreach (var itemOfficialId in dp.StartingEquipmentIds)
            {
                if (!_equipmentIdsByOfficialId.TryGetValue(itemOfficialId, out var itemId))
                    throw new InvalidOperationException($"DramatisPersonae.json references unknown equipment '{itemOfficialId}'");
                await _db.InsertAsync(new DramatisPersonaEquipmentEntity { DramatisPersonaId = entity.Id, EquipmentItemId = itemId });
            }

            foreach (var skillOfficialId in dp.SkillIds)
            {
                if (!_skillIdsByOfficialId.TryGetValue(skillOfficialId, out var skillId))
                    throw new InvalidOperationException($"DramatisPersonae.json references unknown skill '{skillOfficialId}'");
                await _db.InsertAsync(new DramatisPersonaSkillEntity { DramatisPersonaId = entity.Id, SkillId = skillId });
            }

            if (dp.RestrictedToWarbandIds is { Count: > 0 } dpWarbandIds)
            {
                foreach (var warbandOfficialId in dpWarbandIds)
                    await _db.InsertAsync(new WarbandArchetypeDramatisPersonaEntity { DramatisPersonaId = entity.Id, WarbandArchetypeId = _warbandArchetypeIdsByOfficialId[warbandOfficialId] });
            }
        }

        foreach (var (entityId, pairedWithOfficialId) in pendingPairings)
        {
            if (!personaIdsByOfficialId.TryGetValue(pairedWithOfficialId, out var pairedWithId))
                throw new InvalidOperationException($"DramatisPersonae.json references unknown persona '{pairedWithOfficialId}' for pairedWithPersonaId");
            var entity = await _db.Table<DramatisPersonaEntity>().Where(e => e.Id == entityId).FirstAsync();
            entity.PairedWithDramatisPersonaId = pairedWithId;
            await _db.UpdateAsync(entity);
        }
    }

    /// <summary>Plain insert, no dedup - the rulebook's Serious Injuries charts (Heroes' D66 + Henchmen's
    /// D6), common to every warband. Purely a browsable/editable reference catalog - see Injury's doc
    /// comment for why this is deliberately not wired into SeriousInjuryTable/HenchmanInjuryTable.</summary>
    private async Task SeedInjuriesAsync()
    {
        foreach (var inj in await LoadSeedArrayAsync<InjurySeedData>("Injuries.json"))
        {
            var injury = new Injury
            {
                OfficialId = inj.Id,
                Category = Enum.Parse<InjuryCategory>(inj.Category),
                RollRange = inj.RollRange,
                BranchRange = inj.BranchRange,
                Source = ContentSource.Official
            };
            using var injuryPublication = InheritPublication(Publish(injury, inj));
            injury.NameKey = await SeedTranslationAsync(inj.Name.En, inj.Name.Fr);
            injury.DescriptionKey = inj.Description is null ? null : await SeedTranslationAsync(inj.Description.En, inj.Description.Fr);
            var entity = injury.ToEntity();
            await _db.InsertAsync(entity);

            foreach (var sr in inj.SpecialRules)
            {
                var ruleId = await FindOrCreateSpecialRuleAsync(sr);
                await _db.InsertAsync(new InjurySpecialRuleEntity { InjuryId = entity.Id, SpecialRuleId = ruleId });
            }
        }
    }

    /// <summary>Plain insert, no dedup - the rulebook's Exploration chart (doubles through
    /// six-of-a-kind), common to every warband. EquipmentOutcome.EquipmentItemOfficialId is stored as-is (a
    /// plain name, not an id): it's resolved by lookup against the Trading Post catalog by the End of
    /// Game wizard at roll time, not at seed time - see Models.Library.ExplorationOutcome.</summary>
    private async Task SeedExplorationResultsAsync()
    {
        foreach (var res in await LoadSeedArrayAsync<ExplorationResultSeedData>("ExplorationResults.json"))
        {
            var result = new ExplorationResult
            {
                OfficialId = res.Id,
                DiceCount = res.DiceCount,
                Value = res.Value,
                RollsIndependently = res.RollsIndependently,
                StatTestField = res.StatTestField is { } field ? Enum.Parse<ExplorationStatField>(field) : null,
                StatTestTargetsLeader = res.StatTestTargetsLeader,
                AutoPassStatTestWarbandArchetypeOfficialIds = res.AutoPassStatTestWarbandArchetypeIds ?? new(),
                RequiresDoubleRoll = res.RequiresDoubleRoll,
                BonusStatTestField = res.BonusStatTestField is { } bonusField ? Enum.Parse<ExplorationStatField>(bonusField) : null,
                RequiresSentHero = res.RequiresSentHero,
                Source = ContentSource.Official
            };
            result.NameKey = await SeedTranslationAsync(res.Name.En, res.Name.Fr);
            result.DescriptionKey = await SeedTranslationAsync(res.Description.En, res.Description.Fr);
            if (res.ShortDescription is { } shortDescription)
                result.ShortDescriptionKey = await SeedTranslationAsync(shortDescription.En, shortDescription.Fr);
            var resultEntity = result.ToEntity();
            await _db.InsertAsync(resultEntity);

            foreach (var outcome in res.Outcomes)
            {
                var branchTextKey = outcome.BranchText is { } branchText
                    ? await SeedTranslationAsync(branchText.En, branchText.Fr) : null;
                var nextGameNoteTextKey = outcome.NextGameNoteText is { } nextGameNoteText
                    ? await SeedTranslationAsync(nextGameNoteText.En, nextGameNoteText.Fr) : null;
                await _db.InsertAsync(new ExplorationOutcomeEntity
                {
                    ExplorationResultId = resultEntity.Id,
                    SubRollMin = outcome.SubRollMin,
                    SubRollMax = outcome.SubRollMax,
                    Kind = Enum.Parse<ExplorationOutcomeKind>(outcome.Kind),
                    GoldFormula = outcome.GoldFormula,
                    EquipmentItemOfficialId = outcome.EquipmentItemId,
                    ItemQuantityFormula = outcome.ItemQuantityFormula,
                    FoundValueFormula = outcome.FoundValueFormula,
                    MaterialRuleOfficialId = outcome.MaterialRuleId,
                    SecondaryEquipmentItemOfficialId = outcome.SecondaryEquipmentItemId,
                    AlternativeEquipmentItemOfficialId = outcome.AlternativeEquipmentItemId,
                    Note = outcome.Note,
                    BranchTextKey = branchTextKey,
                    StatTestPass = outcome.StatTestPass,
                    CausesSickness = outcome.CausesSickness,
                    RequiresDoubleRoll = outcome.RequiresDoubleRoll,
                    CausesDeath = outcome.CausesDeath,
                    TriggersArtefactRoll = outcome.TriggersArtefactRoll,
                    RestrictedToWarbandArchetypeOfficialIdsCsv = outcome.RestrictedToWarbandArchetypeIds is { Count: > 0 } warbandIds
                        ? string.Join(",", warbandIds) : null,
                    GrantsNextExplorationBonusDie = outcome.GrantsNextExplorationBonusDie,
                    GrantsLeaderExperience = outcome.GrantsLeaderExperience,
                    GrantsDistributedHeroExperienceFormula = outcome.GrantsDistributedHeroExperienceFormula,
                    GrantsFreeHenchmanArchetypeOfficialId = outcome.GrantsFreeHenchmanArchetypeId,
                    GrantsOptionalEquippedHenchman = outcome.GrantsOptionalEquippedHenchman,
                    NextGameNoteTextKey = nextGameNoteTextKey,
                    GrantsWeaponBlessing = outcome.GrantsWeaponBlessing,
                    GrantsCatacombReroll = outcome.GrantsCatacombReroll,
                    GrantsFreeHiredSword = outcome.GrantsFreeHiredSword
                });
            }
        }
    }

    private async Task SeedMagicSchoolsAsync()
    {
        foreach (var school in await LoadSeedArrayAsync<MagicSchoolWithSpellsSeedData>("MagicSchools.json"))
        {
            var schoolSeed = new MagicSchoolSeedData { Id = school.Id, Name = school.Name, Description = school.Description, Publication = school.Publication, Grade = school.Grade };
            var schoolId = await FindOrCreateMagicSchoolAsync(schoolSeed);
            using var schoolPublication = InheritPublication(schoolSeed.ResolvePublication(_inheritedPublication));

            foreach (var sp in school.Spells)
            {
                var spell = new Spell
                {
                    OfficialId = sp.Id,
                    MagicSchoolId = schoolId,
                    RollValue = sp.RollValue,
                    Difficulty = sp.Difficulty,
                    Source = ContentSource.Official
                };
                Publish(spell, sp);
                spell.NameKey = await SeedTranslationAsync(sp.Name.En, sp.Name.Fr);
                spell.DescriptionKey = sp.Description is null ? null : await SeedTranslationAsync(sp.Description.En, sp.Description.Fr);
                await _db.InsertAsync(spell.ToEntity());
            }
        }
    }

    /// <summary>Allocates a fresh translation key and writes the English (seed data's authoring
    /// language) and, when supplied, French values for it directly - bypasses LibraryService (which
    /// also does the Official-&gt;Modified flip check, irrelevant for a brand new insert).</summary>
    private async Task<string> SeedTranslationAsync(string en, string? fr)
    {
        var key = Guid.NewGuid().ToString("N");
        await _db.InsertAsync(new TranslationEntity { Key = key, LanguageCode = "en", Value = en });
        if (!string.IsNullOrEmpty(fr))
            await _db.InsertAsync(new TranslationEntity { Key = key, LanguageCode = "fr", Value = fr });
        return key;
    }

    /// <summary>English Name -> already-created SpecialRuleEntity id, for this seeding pass only (the
    /// whole SeedOfficialContentAsync run happens once, gated by "catalog empty" - no need to also check
    /// the DB for pre-existing rows). Lets e.g. "Leader" attached from 4 different warbands' JSON files
    /// resolve to the SAME catalog row instead of 4 duplicates - a rule meant to be shared keeps the same
    /// id ("rule.leader") in every file.</summary>
    private readonly Dictionary<string, int> _specialRuleIdsByOfficialId = new();

    private async Task<int> FindOrCreateSpecialRuleAsync(SpecialRuleSeedData seed)
    {
        if (_specialRuleIdsByOfficialId.TryGetValue(seed.Id, out var existingId))
            return existingId;

        var rule = new SpecialRule { OfficialId = seed.Id, Source = ContentSource.Official, CostMultiplier = seed.CostMultiplier, Abbreviation = seed.Abbreviation, Rarity = seed.Rarity, IsResaleUpgrade = seed.IsResaleUpgrade, HatredTargetsSpellcasters = seed.HatredTargetsSpellcasters };
        Publish(rule, seed);
        rule.NameKey = await SeedTranslationAsync(seed.Name.En, seed.Name.Fr);
        rule.DescriptionKey = seed.Description is null ? null : await SeedTranslationAsync(seed.Description.En, seed.Description.Fr);
        var entity = rule.ToEntity();
        await _db.InsertAsync(entity);

        // Target WarbandArchetypes may not be seeded yet (this rule can attach from a band-level array
        // that seeds before the target band's own file) - resolved in the same deferred pass as
        // Equipment/Skill/Mutation's RestrictedToWarbandIds, see SeedOfficialContentAsync.
        if (seed.HatredTargetWarbandIds is { Count: > 0 } hatredTargets)
            _pendingSharedRestrictions.Add(new PendingSharedRestriction(SharedRestrictionKind.SpecialRule, entity.Id, hatredTargets));

        _specialRuleIdsByOfficialId[seed.Id] = entity.Id;
        return entity.Id;
    }

    /// <summary>Official id -> already-created MutationEntity id, same rationale/scope as
    /// _specialRuleIdsByOfficialId - lets the identical rulebook Mutations list (p.76), reused verbatim
    /// across every Chaos-adjacent warband's JSON, resolve to one shared catalog row.</summary>
    private readonly Dictionary<string, int> _mutationIdsByOfficialId = new();

    private async Task<int> FindOrCreateMutationAsync(MutationSeedData seed, int? warbandArchetypeId)
    {
        if (_mutationIdsByOfficialId.TryGetValue(seed.Id, out var existingId))
            return existingId;

        var mutation = new Mutation { OfficialId = seed.Id, Source = ContentSource.Official, Cost = seed.Cost };
        Publish(mutation, seed);
        mutation.NameKey = await SeedTranslationAsync(seed.Name.En, seed.Name.Fr);
        mutation.DescriptionKey = seed.Description is null ? null : await SeedTranslationAsync(seed.Description.En, seed.Description.Fr);
        var entity = mutation.ToEntity();
        await _db.InsertAsync(entity);

        if (seed.RestrictedToThisWarband && warbandArchetypeId is not null)
            await _db.InsertAsync(new WarbandArchetypeMutationEntity { WarbandArchetypeId = warbandArchetypeId.Value, MutationId = entity.Id });

        if (seed.RestrictedToWarbandIds is { Count: > 0 } muWarbandIds)
            _pendingSharedRestrictions.Add(new PendingSharedRestriction(SharedRestrictionKind.Mutation, entity.Id, muWarbandIds));

        _mutationIdsByOfficialId[seed.Id] = entity.Id;
        return entity.Id;
    }

    /// <summary>Official id -> already-created MagicSchoolEntity id, same rationale/scope as
    /// _specialRuleIdsByOfficialId - a school like "Necromancy" is declared once per warband's
    /// WarbandSeedData.MagicSchools and then referenced by its Spell entries via
    /// SpellSeedData.MagicSchoolId.</summary>
    private readonly Dictionary<string, int> _magicSchoolIdsByOfficialId = new();

    private async Task<int> FindOrCreateMagicSchoolAsync(MagicSchoolSeedData seed)
    {
        if (_magicSchoolIdsByOfficialId.TryGetValue(seed.Id, out var existingId))
            return existingId;

        var school = new MagicSchool { OfficialId = seed.Id, Source = ContentSource.Official };
        Publish(school, seed);
        school.NameKey = await SeedTranslationAsync(seed.Name.En, seed.Name.Fr);
        school.DescriptionKey = seed.Description is null ? null : await SeedTranslationAsync(seed.Description.En, seed.Description.Fr);
        var entity = school.ToEntity();
        await _db.InsertAsync(entity);

        _magicSchoolIdsByOfficialId[seed.Id] = entity.Id;
        return entity.Id;
    }

    /// <summary>Id officiel -> RaceEntity id, pour le seed des bandes (WarbandSeedData.RaceId).</summary>
    private readonly Dictionary<string, int> _raceIdsByOfficialId = new();

    private async Task SeedRacesAsync()
    {
        // Filet pour une base abîmée par une réinitialisation interrompue (voir DropAllTablesAsync) : le
        // catalogue y est vide mais les races survivent - les réutiliser par id plutôt que les dupliquer.
        foreach (var existing in await _db.Table<RaceEntity>().Where(r => r.OfficialId != null).ToListAsync())
            _raceIdsByOfficialId.TryAdd(existing.OfficialId!, existing.Id);

        foreach (var seed in await LoadSeedArrayAsync<RaceSeedData>("Races.json"))
        {
            if (_raceIdsByOfficialId.ContainsKey(seed.Id)) continue;
            var race = new Race { OfficialId = seed.Id, Source = ContentSource.Official };
            race.NameKey = await SeedTranslationAsync(seed.Name.En, seed.Name.Fr);
            race.DescriptionKey = seed.Description is null ? null : await SeedTranslationAsync(seed.Description.En, seed.Description.Fr);
            var entity = race.ToEntity();
            await _db.InsertAsync(entity);
            _raceIdsByOfficialId[seed.Id] = entity.Id;
        }
    }

    /// <summary>Id officiel -> RacialProfileEntity id, pour le seed des guerriers (WarriorSeedData.RacialProfileId).</summary>
    private readonly Dictionary<string, int> _racialProfileIdsByOfficialId = new();

    private async Task SeedRacialProfilesAsync()
    {
        foreach (var seed in await LoadSeedArrayAsync<RacialProfileSeedData>("RacialProfiles.json"))
        {
            var profile = new RacialProfile
            {
                OfficialId = seed.Id,
                Source = ContentSource.Official,
                Movement = seed.Movement,
                MovementOverride = seed.MovementOverride,
                WeaponSkill = seed.WeaponSkill,
                BallisticSkill = seed.BallisticSkill,
                Strength = seed.Strength,
                Toughness = seed.Toughness,
                Wounds = seed.Wounds,
                Initiative = seed.Initiative,
                Attacks = seed.Attacks,
                Leadership = seed.Leadership
            };
            profile.NameKey = await SeedTranslationAsync(seed.Name.En, seed.Name.Fr);
            profile.DescriptionKey = seed.Description is null ? null : await SeedTranslationAsync(seed.Description.En, seed.Description.Fr);
            var entity = profile.ToEntity();
            await _db.InsertAsync(entity);
            _racialProfileIdsByOfficialId[seed.Id] = entity.Id;
        }
    }

    /// <summary>English Name -> already-created EquipmentItemEntity id - populated by both the common
    /// pool (SeedEquipmentAsync, plain insert, no dedup needed since Equipment.json is hand-authored
    /// duplicate-free) and by SeedWarbandFromJsonAsync's own find-or-create Equipment loop (needed for
    /// Rare items shared by exactly a couple of bands with different restrictions, e.g. Holy Tome -
    /// Warrior-Priest for Witch Hunters, Heroines for Sisters of Sigmar - one catalog row, two sets of
    /// restriction rows). Also consumed when resolving EquipmentListSeedData.ItemNames.</summary>
    private readonly Dictionary<string, int> _equipmentIdsByOfficialId = new();

    /// <summary>English Name -> SkillEntity id, populated by SeedSkillsAsync - same purpose as
    /// _equipmentIdsByOfficialId, needed to resolve DramatisPersonaSeedData.SkillNames (a Dramatis
    /// Persona's fixed known-skills list, not a WarriorArchetype pick-from-category Advance table).</summary>
    private readonly Dictionary<string, int> _skillIdsByOfficialId = new();

    /// <summary>Warband JSON file stem (e.g. "Reiklanders", from SeedWarbandFromJsonAsync's fileName
    /// without extension) -> WarbandArchetypeEntity id, populated as each of the 15 warband files seeds.
    /// Lets a common-catalog entry (Equipment/Skill/Mutation) declared BEFORE any warband exists still
    /// name several bands via RestrictedToWarbandNames - see _pendingSharedRestrictions.</summary>
    private readonly Dictionary<string, int> _warbandArchetypeIdsByOfficialId = new();

    private enum SharedRestrictionKind { Equipment, Skill, Mutation, SpecialRule, HiredSword, SkillHatredTarget }

    private record struct PendingSharedRestriction(SharedRestrictionKind Kind, int ItemId, List<string> WarbandOfficialIds);

    /// <summary>Common-catalog restrictions naming several bands (RestrictedToWarbandNames) can't resolve
    /// a WarbandArchetypeId at the point they're seeded (SeedEquipmentAsync/SeedSkillsAsync/
    /// FindOrCreateMutationAsync all run before any warband file) - collected here and resolved in one
    /// pass at the end of SeedOfficialContentAsync, once every band exists.</summary>
    private readonly List<PendingSharedRestriction> _pendingSharedRestrictions = new();
}

// Stryker disable all : requêtes sqlite-net (arbres d'expression) - un mutant y empêche la traduction SQL et fausse les tests de mutation (voir MordheimLedgerApp.Tests/stryker-config.json).
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using MordheimLedgerApp.Core.Data.Entities;
using MordheimLedgerApp.Core.Data.Entities.Library;
using MordheimLedgerApp.Core.Models.Library;
using SQLite;

namespace MordheimLedgerApp.Core.Data;

/// <summary>Réparations des parties jouées au lancement (RepairPlayedDataAsync) : la synchro du contenu officiel ne touche
/// jamais aux guerriers déjà recrutés.</summary>
public partial class AppDatabase
{
    /// <summary>Réparations des parties jouées (Warrior...) - jamais concernées par la synchro du contenu
    /// officiel, qui ne touche que le catalogue. No-op dès que tout est réparé.</summary>
    private async Task RepairPlayedDataAsync()
    {
        await BackfillNeverGainsExperienceAsync();
        await BackfillWarriorRacialMaxesAsync();
        await BackfillWarriorStartingStatsAsync();
        await RemoveHenchmanInjuryChipsAsync();
        await RemoveOrphanedPlayedDataAsync();

        // Contrairement au reste du catalogue, reconstruite à chaque lancement (voir sa doc) - n'a pas de
        // meilleur endroit que celui-ci depuis que la synchro a remplacé les Backfill* du catalogue.
        await ResyncExplorationResultsAsync();
    }

    /// <summary>Tables rattachées à une bande jouée par WarbandId (hors WarriorEntity, supprimée guerrier par
    /// guerrier pour emporter aussi ses lignes et sa photo).</summary>
    internal static readonly string[] WarbandChildTables =
        [nameof(HistoryEntryEntity), nameof(WarbandEquipmentEntity), nameof(WarbandDramatisPersonaCooldownEntity), nameof(GameItemUseEntity)];

    /// <summary>Tables rattachées à un guerrier par WarriorId (voir WarbandService.DeleteWarriorAsync).</summary>
    internal static readonly string[] WarriorChildTables =
        [nameof(WarriorEquipmentEntity), nameof(WarriorSkillEntity), nameof(WarriorInjuryEntity),
         nameof(WarriorHatredEntity), nameof(WarriorSpellEntity), nameof(WarriorMutationEntity), nameof(GameItemUseEntity)];

    /// <summary>Jusqu'au 2026-11-14, supprimer une bande laissait son Historique, sa Réserve et ses délais de
    /// Dramatis Personae en base (WarbandService.DeleteWarbandAsync ne supprimait que les guerriers). Sans effet
    /// visible (les id ne sont jamais réutilisés), juste des lignes mortes : retirées ici, ainsi que d'éventuelles
    /// lignes de guerrier sans guerrier ; no-op ensuite.</summary>
    internal async Task RemoveOrphanedPlayedDataAsync()
    {
        foreach (var table in WarbandChildTables)
            await _db.ExecuteAsync($"DELETE FROM {table} WHERE WarbandId NOT IN (SELECT Id FROM {nameof(WarbandEntity)})");
        foreach (var table in WarriorChildTables)
            await _db.ExecuteAsync($"DELETE FROM {table} WHERE WarriorId NOT IN (SELECT Id FROM {nameof(WarriorEntity)})");
    }

    /// <summary>Jusqu'au 2026-11-11, chaque figurine d'un groupe d'Hommes de main hors de combat laissait une
    /// puce « Perdu » ou « Rétablissement complet » sur le groupe (InjuryService.RemoveDeadFigures n'en pose
    /// plus) : sans effet de jeu, elles encombraient la fiche. Retirées ici ; no-op ensuite.</summary>
    internal async Task RemoveHenchmanInjuryChipsAsync()
    {
        var injuryIds = (await _db.Table<InjuryEntity>().Where(i => i.Category == InjuryCategory.Henchman).ToListAsync())
            .Where(i => i.OfficialId is OfficialIds.HenchmanLostInjury or OfficialIds.HenchmanFullRecoveryInjury)
            .Select(i => i.Id)
            .ToList();
        foreach (var injuryId in injuryIds)
            await _db.ExecuteAsync("DELETE FROM WarriorInjuryEntity WHERE InjuryId = ?", injuryId);
    }

    /// <summary>One-time-per-row data fix for campaigns that started before WarriorArchetype/
    /// Warrior.GainsExperience existed (2026-08-17): the new column's SQLite-added default is `true`
    /// even for archetypes (Zombie, etc.) that already carry the "Never Gains Experience" special rule -
    /// so the flag would silently disagree with the rule already shown on the warrior's sheet until
    /// something corrects it. Unlike the "editing an archetype doesn't retroactively change
    /// already-recruited warriors" rule elsewhere in this app (a deliberate design choice about future
    /// edits), this is a missing-initial-value bug, not an edit - so any already-recruited Warrior
    /// snapshot gets corrected here, once (the archetype itself is also fixed by the official content
    /// sync, but only for an Official row - a Modified one still needs it). Cheap no-op every run after
    /// the first since the filters (GainsExperience still true) then match nothing.</summary>
    private async Task BackfillNeverGainsExperienceAsync()
    {
        var ruleIds = (await _db.Table<SpecialRuleEntity>().Where(r => r.OfficialId == OfficialIds.NeverGainsExperienceRule).ToListAsync())
            .Select(r => r.Id)
            .ToHashSet();
        if (ruleIds.Count == 0) return;

        var archetypeIds = (await _db.Table<WarriorArchetypeSpecialRuleEntity>().ToListAsync())
            .Where(j => ruleIds.Contains(j.SpecialRuleId))
            .Select(j => j.WarriorArchetypeId)
            .ToHashSet();
        if (archetypeIds.Count == 0) return;

        var staleArchetypes = (await _db.Table<WarriorArchetypeEntity>().ToListAsync())
            .Where(a => archetypeIds.Contains(a.Id) && a.GainsExperience)
            .ToList();
        foreach (var archetype in staleArchetypes)
        {
            archetype.GainsExperience = false;
            await _db.UpdateAsync(archetype);
        }

        var staleWarriors = (await _db.Table<WarriorEntity>().ToListAsync())
            .Where(w => w.WarriorArchetypeId is { } waId && archetypeIds.Contains(waId) && w.GainsExperience)
            .ToList();
        foreach (var warrior in staleWarriors)
        {
            warrior.GainsExperience = false;
            await _db.UpdateAsync(warrior);
        }
    }

    /// <summary>One-time-per-row data fix for Warriors recruited before the racial-maximum snapshot
    /// fields (MaxWeaponSkill etc.) existed - unlike the RaceId/RacialProfileId backfills above, this
    /// doesn't need seed data or English-name lookups: every WarriorEntity already carries a real
    /// WarriorArchetypeId - if that archetype's own RacialProfileId resolves to a real profile (0 =
    /// genuinely none, see SeedWarbandFromJsonAsync/RacialProfiles.json's own doc - stays null forever,
    /// nothing to backfill), copy its 9 maximums across. Filters on MaxWeaponSkill == null rather than
    /// all 9 fields at once, same cheap-no-op-after-first-run idiom as the other backfills - re-scans
    /// (harmlessly, a no-op via the profilesById lookup below) every launch for warriors whose archetype
    /// has no profile, since null is otherwise indistinguishable from "not yet backfilled".</summary>
    private async Task BackfillWarriorRacialMaxesAsync()
    {
        var staleWarriors = (await _db.Table<WarriorEntity>().ToListAsync())
            .Where(w => w.MaxWeaponSkill == null)
            .ToList();
        if (staleWarriors.Count == 0) return;

        var archetypesById = (await _db.Table<WarriorArchetypeEntity>().ToListAsync()).ToDictionary(a => a.Id);
        var profilesById = (await _db.Table<RacialProfileEntity>().ToListAsync()).ToDictionary(p => p.Id);

        foreach (var warrior in staleWarriors)
        {
            if (warrior.WarriorArchetypeId is not { } warriorArchetypeId) continue;
            if (!archetypesById.TryGetValue(warriorArchetypeId, out var archetype)) continue;
            if (!profilesById.TryGetValue(archetype.RacialProfileId, out var profile)) continue;

            warrior.MaxMovement = profile.MovementOverride is null ? profile.Movement : null;
            warrior.MaxWeaponSkill = profile.WeaponSkill;
            warrior.MaxBallisticSkill = profile.BallisticSkill;
            warrior.MaxStrength = profile.Strength;
            warrior.MaxToughness = profile.Toughness;
            warrior.MaxWounds = profile.Wounds;
            warrior.MaxInitiative = profile.Initiative;
            warrior.MaxAttacks = profile.Attacks;
            warrior.MaxLeadership = profile.Leadership;
            await _db.UpdateAsync(warrior);
        }
    }

    /// <summary>One-time-per-row data fix for warriors recruited before Warrior.StartingMovement/etc
    /// existed (2026-08-25) - the new columns default to 0 for pre-existing rows, which would make the
    /// stat-changed color code (StatRowView's DataTriggers) show every single one of a warrior's
    /// current stats as "increased" the moment this ships. All 9 fields being exactly 0 is used as the
    /// "never set" marker (safe in practice: no real profile has Wounds/Attacks/Leadership all at 0 -
    /// that would mean an unfieldable model) - baseline resets to whatever each warrior's CURRENT stats
    /// happen to be right now (their true recruitment-time values aren't recoverable retroactively), so
    /// no false delta shows up today and tracking is accurate from this point forward.</summary>
    private async Task BackfillWarriorStartingStatsAsync()
    {
        var staleWarriors = (await _db.Table<WarriorEntity>().ToListAsync())
            .Where(w => w.StartingMovement == 0 && w.StartingWeaponSkill == 0 && w.StartingBallisticSkill == 0 &&
                        w.StartingStrength == 0 && w.StartingToughness == 0 && w.StartingWounds == 0 &&
                        w.StartingInitiative == 0 && w.StartingAttacks == 0 && w.StartingLeadership == 0)
            .ToList();

        foreach (var warrior in staleWarriors)
        {
            warrior.StartingMovement = warrior.Movement;
            warrior.StartingWeaponSkill = warrior.WeaponSkill;
            warrior.StartingBallisticSkill = warrior.BallisticSkill;
            warrior.StartingStrength = warrior.Strength;
            warrior.StartingToughness = warrior.Toughness;
            warrior.StartingWounds = warrior.Wounds;
            warrior.StartingInitiative = warrior.Initiative;
            warrior.StartingAttacks = warrior.Attacks;
            warrior.StartingLeadership = warrior.Leadership;
            await _db.UpdateAsync(warrior);
        }
    }

    /// <summary>Wipes and re-seeds the Exploration chart from Data/SeedData/ExplorationResults.json on
    /// EVERY launch, unconditionally - not gated behind InitializeAsync's "catalog empty" check like the
    /// rest of SeedOfficialContentAsync. Two problems this solves at once:
    /// (1) Found 2026-08-17: SeedExplorationResultsAsync got invoked a second time against a live dev
    ///     database outside the normal single-pass seed, silently doubling every row (no dedup guard of
    ///     its own, same "plain insert" precedent as Injury/EquipmentItem).
    /// (2) Found 2026-08-18, the more fundamental issue: an ALREADY-SEEDED database never re-seeds
    ///     anything (the empty-catalog gate only fires once, ever), so an edit to ExplorationResults.json
    ///     - like adding Puits/StatTestField - silently never reached a machine that had already run the
    ///     seed once before that edit existed. Every other Library catalog has a real CRUD editor and a
    ///     "no rules engine" boundary that makes this a non-issue; Exploration is pure reference content
    ///     with no editor and, critically, no other table holding a foreign key into
    ///     ExplorationResultEntity/ExplorationOutcomeEntity (History entries are plain strings, not
    ///     references) - nothing is lost by deleting and recreating it wholesale every launch. Cheap
    ///     (30 rows) compared to re-running the ~22-pass full catalog+warband seed this replaces having
    ///     to trigger manually.</summary>
    private async Task ResyncExplorationResultsAsync()
    {
        var staleResults = await _db.Table<ExplorationResultEntity>().ToListAsync();
        if (staleResults.Count > 0)
        {
            var staleOutcomes = await _db.Table<ExplorationOutcomeEntity>().ToListAsync();
            foreach (var outcome in staleOutcomes)
                await _db.DeleteAsync<ExplorationOutcomeEntity>(outcome.Id);

            var staleKeys = staleResults.SelectMany(r => new[] { r.NameKey, r.DescriptionKey }).ToHashSet();
            var staleTranslations = (await _db.Table<TranslationEntity>().ToListAsync())
                .Where(t => staleKeys.Contains(t.Key));
            foreach (var translation in staleTranslations)
                await _db.DeleteAsync<TranslationEntity>(translation.Id);

            foreach (var result in staleResults)
                await _db.DeleteAsync<ExplorationResultEntity>(result.Id);
        }

        await SeedExplorationResultsAsync();
    }
}

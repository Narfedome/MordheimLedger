// Stryker disable all : requêtes sqlite-net (arbres d'expression) - un mutant y empêche la traduction SQL et fausse les tests de mutation (voir MordheimLedgerApp.Tests/stryker-config.json).
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using MordheimLedgerApp.Core.Data.Entities;
using MordheimLedgerApp.Core.Data.Entities.Library;
using MordheimLedgerApp.Core.Models.Library;
using SQLite;

namespace MordheimLedgerApp.Core.Data;

/// <summary>Schéma : création et suppression de toutes les tables.</summary>
public partial class AppDatabase
{
    private async Task CreateAllTablesAsync()
    {
        await _db.CreateTableAsync<CampaignEntity>();
        await _db.CreateTableAsync<WarbandArchetypeEntity>();
        await _db.CreateTableAsync<WarbandEntity>();
        await _db.CreateTableAsync<WarriorArchetypeEntity>();
        await _db.CreateTableAsync<WarriorEntity>();
        await _db.CreateTableAsync<EquipmentItemEntity>();
        await _db.CreateTableAsync<SkillEntity>();
        await _db.CreateTableAsync<InjuryEntity>();
        await _db.CreateTableAsync<InjurySpecialRuleEntity>();
        await _db.CreateTableAsync<WarriorEquipmentEntity>();
        await _db.CreateTableAsync<WarbandEquipmentEntity>();
        await _db.CreateTableAsync<WarriorSkillEntity>();
        await _db.CreateTableAsync<WarriorInjuryEntity>();
        await _db.CreateTableAsync<WarriorHatredEntity>();
        await _db.CreateTableAsync<WarriorSpellEntity>();
        await _db.CreateTableAsync<HistoryEntryEntity>();
        await _db.CreateTableAsync<TranslationEntity>();
        await _db.CreateTableAsync<SpellEntity>();
        await _db.CreateTableAsync<WarbandArchetypeEquipmentEntity>();
        await _db.CreateTableAsync<WarbandArchetypeSkillEntity>();
        await _db.CreateTableAsync<WarriorArchetypeSkillEntity>();
        await _db.CreateTableAsync<SpecialRuleEntity>();
        await _db.CreateTableAsync<WarbandArchetypeSpecialRuleEntity>();
        await _db.CreateTableAsync<WarriorArchetypeSpecialRuleEntity>();
        await _db.CreateTableAsync<MutationEntity>();
        await _db.CreateTableAsync<WarriorMutationEntity>();
        await _db.CreateTableAsync<MagicSchoolEntity>();
        await _db.CreateTableAsync<WarbandArchetypeMagicSchoolEntity>();
        await _db.CreateTableAsync<RaceEntity>();
        await _db.CreateTableAsync<RacialProfileEntity>();
        await _db.CreateTableAsync<WarbandArchetypeMutationEntity>();
        await _db.CreateTableAsync<EquipmentListEntity>();
        await _db.CreateTableAsync<EquipmentListItemEntity>();
        await _db.CreateTableAsync<WarriorArchetypeEquipmentEntity>();
        await _db.CreateTableAsync<EquipmentItemSpecialRuleEntity>();
        await _db.CreateTableAsync<ExplorationResultEntity>();
        await _db.CreateTableAsync<ExplorationOutcomeEntity>();
        await _db.CreateTableAsync<HiredSwordEntity>();
        await _db.CreateTableAsync<HiredSwordEquipmentEntity>();
        await _db.CreateTableAsync<WarbandArchetypeHiredSwordEntity>();
        await _db.CreateTableAsync<HiredSwordSpecialRuleEntity>();
        await _db.CreateTableAsync<DramatisPersonaEntity>();
        await _db.CreateTableAsync<DramatisPersonaSpecialRuleEntity>();
        await _db.CreateTableAsync<WarbandArchetypeDramatisPersonaEntity>();
        await _db.CreateTableAsync<DramatisPersonaEquipmentEntity>();
        await _db.CreateTableAsync<DramatisPersonaSkillEntity>();
        await _db.CreateTableAsync<WarbandDramatisPersonaCooldownEntity>();
        await _db.CreateTableAsync<GameItemUseEntity>();
        await _db.CreateTableAsync<ContentMetaEntity>();
        await _db.CreateTableAsync<OfficialContentHashEntity>();
        await _db.CreateTableAsync<ContentConflictEntity>();
        await _db.CreateTableAsync<ShareIdentityEntity>();
    }

    private async Task DropAllTablesAsync()
    {
        await _db.DropTableAsync<CampaignEntity>();
        await _db.DropTableAsync<WarbandArchetypeEntity>();
        await _db.DropTableAsync<WarbandEntity>();
        await _db.DropTableAsync<WarriorArchetypeEntity>();
        await _db.DropTableAsync<WarriorEntity>();
        await _db.DropTableAsync<EquipmentItemEntity>();
        await _db.DropTableAsync<SkillEntity>();
        await _db.DropTableAsync<InjuryEntity>();
        await _db.DropTableAsync<InjurySpecialRuleEntity>();
        await _db.DropTableAsync<WarriorEquipmentEntity>();
        await _db.DropTableAsync<WarriorSkillEntity>();
        await _db.DropTableAsync<WarriorInjuryEntity>();
        await _db.DropTableAsync<WarriorHatredEntity>();
        await _db.DropTableAsync<WarriorSpellEntity>();
        await _db.DropTableAsync<HistoryEntryEntity>();
        await _db.DropTableAsync<TranslationEntity>();
        await _db.DropTableAsync<SpellEntity>();
        await _db.DropTableAsync<WarbandArchetypeEquipmentEntity>();
        await _db.DropTableAsync<WarbandArchetypeSkillEntity>();
        await _db.DropTableAsync<WarriorArchetypeSkillEntity>();
        await _db.DropTableAsync<SpecialRuleEntity>();
        await _db.DropTableAsync<WarbandArchetypeSpecialRuleEntity>();
        await _db.DropTableAsync<WarriorArchetypeSpecialRuleEntity>();
        await _db.DropTableAsync<MutationEntity>();
        await _db.DropTableAsync<WarriorMutationEntity>();
        await _db.DropTableAsync<MagicSchoolEntity>();
        await _db.DropTableAsync<WarbandArchetypeMagicSchoolEntity>();
        await _db.DropTableAsync<WarbandArchetypeMutationEntity>();
        await _db.DropTableAsync<RacialProfileEntity>();
        await _db.DropTableAsync<EquipmentListEntity>();
        await _db.DropTableAsync<EquipmentListItemEntity>();
        await _db.DropTableAsync<WarriorArchetypeEquipmentEntity>();
        await _db.DropTableAsync<EquipmentItemSpecialRuleEntity>();
        await _db.DropTableAsync<ExplorationResultEntity>();
        await _db.DropTableAsync<ExplorationOutcomeEntity>();
        await _db.DropTableAsync<WarbandEquipmentEntity>();
        await _db.DropTableAsync<HiredSwordEntity>();
        await _db.DropTableAsync<HiredSwordEquipmentEntity>();
        await _db.DropTableAsync<WarbandArchetypeHiredSwordEntity>();
        await _db.DropTableAsync<HiredSwordSpecialRuleEntity>();
        await _db.DropTableAsync<DramatisPersonaEntity>();
        await _db.DropTableAsync<DramatisPersonaSpecialRuleEntity>();
        await _db.DropTableAsync<WarbandArchetypeDramatisPersonaEntity>();
        await _db.DropTableAsync<DramatisPersonaEquipmentEntity>();
        await _db.DropTableAsync<DramatisPersonaSkillEntity>();
        await _db.DropTableAsync<WarbandDramatisPersonaCooldownEntity>();
        await _db.DropTableAsync<GameItemUseEntity>();
        await _db.DropTableAsync<ContentMetaEntity>();
        await _db.DropTableAsync<OfficialContentHashEntity>();
        await _db.DropTableAsync<ContentConflictEntity>();
        await _db.DropTableAsync<ShareIdentityEntity>();
        // Oubliée jusqu'au 2026-09-28 (masqué par l'ancien seed des races, qui réutilisait une race existante
        // par nom) - une réinitialisation dupliquait alors chaque race et échouait.
        await _db.DropTableAsync<RaceEntity>();
    }
}

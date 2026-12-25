using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Warbands;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Fiches en lecture seule ouvertes par les puces des étapes.</summary>
public sealed partial class EndOfGameWizardViewModel
{
    // --- Guerriers ----------------------------------------------------------------------------------------------------

    [RelayCommand]
    private Task ShowWarriorRecap(WarriorOutcomeRow row) => _dialogs.ShowWarriorDetailAsync(row.Warrior, row.ArchetypeName, row.SpecialRules);

    [RelayCommand]
    private Task ShowWarriorSpecialRuleDetail(SpecialRuleChip chip) => _dialogs.ShowSpecialRuleDetailAsync(chip.Item);

    // --- Récompenses du scénario et Exploration -----------------------------------------------------------------------

    [RelayCommand]
    private Task ShowScenarioItemDetail(EquipmentPick pick) => _dialogs.ShowEquipmentDetailAsync(pick.Item, pick.MaterialRule);

    [RelayCommand]
    private Task ShowExplorationItemDetail(WarbandEquipment item) =>
        _dialogs.ShowEquipmentDetailAsync(item.Item, item.MaterialRule, item.FoundValueOverride, blessingRule: null);

    [RelayCommand]
    private Task ShowBlessedWeaponDetail(WarriorEquipment item) =>
        _dialogs.ShowEquipmentDetailAsync(item.Item, item.MaterialRule, foundValueOverride: null, item.BlessingRule);

    [RelayCommand]
    private Task ShowFreeHenchmanDetail(WarriorArchetype archetype) => _dialogs.ShowWarriorArchetypeDetailAsync(archetype);

    [RelayCommand]
    private Task ShowFreeHiredSwordDetail(HiredSword hiredSword) => _dialogs.ShowHiredSwordDetailAsync(hiredSword);

    // --- Blessures et combat de gladiateur ----------------------------------------------------------------------------

    [RelayCommand]
    private Task ShowHatredArchetypeDetail(WarbandArchetype archetype) => _dialogs.ShowWarbandArchetypeDetailAsync(archetype);

    [RelayCommand]
    private Task ShowInjuryBranchSpecialRuleDetail(SpecialRule rule) => _dialogs.ShowSpecialRuleDetailAsync(rule);

    [RelayCommand]
    private Task ShowInjuryEquipmentDetail(WarriorEquipment item) =>
        _dialogs.ShowEquipmentDetailAsync(item.Item, item.MaterialRule, item.FoundValueOverride, item.BlessingRule);

    [RelayCommand]
    private Task ShowInjurySkillDetail(WarriorSkill skill) => _dialogs.ShowSkillDetailAsync(skill.Item);

    [RelayCommand]
    private Task ShowPitFighterEquipmentDetail(EquipmentItem item) => _dialogs.ShowEquipmentDetailAsync(item, materialRule: null);

    [RelayCommand]
    private Task ShowPitFighterSpecialRuleDetail(SpecialRule rule) => _dialogs.ShowSpecialRuleDetailAsync(rule);

    // --- Progression --------------------------------------------------------------------------------------------------

    [RelayCommand]
    private Task ShowSkillDetail(Skill skill) => _dialogs.ShowSkillDetailAsync(skill);

    [RelayCommand]
    private Task ShowSpellDetail(Spell spell) => _dialogs.ShowSpellDetailAsync(spell);

    // --- Duel de « Une Poignée d'Or » ---------------------------------------------------------------------------------

    [RelayCommand]
    private Task ShowDuelEquipmentDetail(EquipmentQuantityChip chip) => _dialogs.ShowEquipmentDetailAsync(chip.Item, materialRule: null);

    [RelayCommand]
    private Task ShowDuelSkillDetail(Skill skill) => _dialogs.ShowSkillDetailAsync(skill);

    [RelayCommand]
    private Task ShowDuelSpecialRuleDetail(SpecialRule rule) => _dialogs.ShowSpecialRuleDetailAsync(rule);
}

using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Tests;

/// <summary>Tests for the rule-decision logic moved into Core.Rules (see D:\Dev\MordheimLedger
/// CLAUDE.md's rules-to-Core migration note) - previously untestable because it lived in the MAUI
/// head, which MordheimLedgerApp.Tests doesn't reference. Covers what the game mechanics audit found
/// unenforced by no automated test: weapon limits, recruitment caps, and the D66/2D6 roll tables.</summary>
public class RulesTests
{
    private static EquipmentItem Weapon(EquipmentCategory category, int id = 1, bool isFreeDagger = false) =>
        new() { Id = id, Category = category, IsFreeDagger = isFreeDagger };

    // --- WeaponLimits -------------------------------------------------------------------------

    [Fact]
    public void WeaponLimits_TwoMeleeWeapons_DoesNotExceed()
    {
        var items = new[] { Weapon(EquipmentCategory.MeleeWeapon), Weapon(EquipmentCategory.MeleeWeapon, 2) };
        Assert.False(WeaponLimits.ExceedsLimits(items));
    }

    [Fact]
    public void WeaponLimits_ThreeMeleeWeapons_Exceeds()
    {
        var items = new[]
        {
            Weapon(EquipmentCategory.MeleeWeapon, 1), Weapon(EquipmentCategory.MeleeWeapon, 2),
            Weapon(EquipmentCategory.MeleeWeapon, 3)
        };
        Assert.True(WeaponLimits.ExceedsLimits(items));
    }

    [Fact]
    public void WeaponLimits_FreeDagger_IsExemptFromMeleeCount()
    {
        // Free dagger + 2 bought melee weapons = 2 counted (dagger exempted), not 3.
        var items = new[]
        {
            Weapon(EquipmentCategory.MeleeWeapon, 1, isFreeDagger: true),
            Weapon(EquipmentCategory.MeleeWeapon, 2), Weapon(EquipmentCategory.MeleeWeapon, 3)
        };
        Assert.False(WeaponLimits.ExceedsLimits(items));
    }

    [Fact]
    public void WeaponLimits_ThreeDistinctMissileTypes_Exceeds()
    {
        var items = new[]
        {
            Weapon(EquipmentCategory.MissileWeapon, 1), Weapon(EquipmentCategory.MissileWeapon, 2),
            Weapon(EquipmentCategory.BlackPowderWeapon, 3)
        };
        Assert.True(WeaponLimits.ExceedsLimits(items));
    }

    [Fact]
    public void WeaponLimits_SameMissileTypeTwice_CountsOnce()
    {
        // Same EquipmentItem.Id twice (e.g. two crossbows bought separately) is one distinct type.
        var items = new[] { Weapon(EquipmentCategory.MissileWeapon, 1), Weapon(EquipmentCategory.MissileWeapon, 1) };
        Assert.False(WeaponLimits.ExceedsLimits(items));
    }

    // --- ExperienceMilestones ------------------------------------------------------------------

    [Fact]
    public void ExperienceMilestones_HeroMilestones_Has21MilestonesEndingAt90()
    {
        // 21 thick-border boxes total (4+4+4+3+3+3 per tier) - not the 90 total boxes on the printed
        // track (ExperienceTrackView.HeroBoxCount), just the milestone positions among them.
        var milestones = ExperienceMilestones.HeroMilestones();
        Assert.Equal(21, milestones.Count);
        Assert.Equal(90, milestones[^1]);
    }

    [Fact]
    public void ExperienceMilestones_HeroMilestones_FirstFewGapsMatchSheet()
    {
        // Heroes: gap-1 x4 (boxes 2,4,6,8), then gap-2 x4 starts at 11...
        var milestones = ExperienceMilestones.HeroMilestones();
        Assert.Equal(new[] { 2, 4, 6, 8 }, milestones.Take(4));
    }

    [Fact]
    public void ExperienceMilestones_HenchmanMilestones_GapWidensEachTime()
    {
        // Henchmen: gap widens by 1 each time - 2, 5, 9, 14, 20...
        var milestones = ExperienceMilestones.HenchmanMilestones(30);
        Assert.Equal(new[] { 2, 5, 9, 14, 20, 27 }, milestones);
    }

    [Fact]
    public void ExperienceMilestones_MilestonesCrossedCount_CountsMultipleAtOnce()
    {
        // Hero from 0 to 8 XP crosses milestones at 2, 4, 6, 8 - four at once.
        Assert.Equal(4, ExperienceMilestones.MilestonesCrossedCount(isHero: true, from: 0, to: 8));
    }

    [Fact]
    public void ExperienceMilestones_MilestonesCrossedCount_ZeroWhenNoGain()
    {
        Assert.Equal(0, ExperienceMilestones.MilestonesCrossedCount(isHero: true, from: 5, to: 5));
    }

    // --- SeriousInjuryTable (Heroes, D66) -------------------------------------------------------

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    [InlineData(15)]
    public void SeriousInjuryTable_11To15_IsDeath(int roll)
    {
        Assert.True(SeriousInjuryTable.IsDeath(roll));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(21)]
    [InlineData(66)]
    public void SeriousInjuryTable_OtherResults_IsNotDeath(int roll)
    {
        Assert.False(SeriousInjuryTable.IsDeath(roll));
    }

    [Fact]
    public void SeriousInjuryTable_ValidRoll_ReturnsKey()
    {
        Assert.True(SeriousInjuryTable.TryGetTextKey(34, out var key));
        Assert.Equal("InjurySerious34", key);
    }

    [Theory]
    [InlineData(17)] // no die shows 7 on a D66's units digit representation used here
    [InlineData(10)]
    [InlineData(0)]
    public void SeriousInjuryTable_InvalidRoll_ReturnsFalse(int roll)
    {
        Assert.False(SeriousInjuryTable.TryGetTextKey(roll, out _));
    }

    [Fact]
    public void SeriousInjuryTable_RollDice_AlwaysProducesAValidRoll()
    {
        for (var i = 0; i < 200; i++)
            Assert.True(SeriousInjuryTable.TryGetTextKey(SeriousInjuryTable.RollDice(), out _));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(21)]
    public void SeriousInjuryTable_16And21_IsMultipleInjuries(int roll)
    {
        Assert.True(SeriousInjuryTable.IsMultipleInjuries(roll));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(61)]
    [InlineData(66)]
    public void SeriousInjuryTable_OtherResults_IsNotMultipleInjuries(int roll)
    {
        Assert.False(SeriousInjuryTable.IsMultipleInjuries(roll));
    }

    [Fact]
    public void SeriousInjuryTable_56_IsBitterEnmity()
    {
        Assert.True(SeriousInjuryTable.IsBitterEnmity(56));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(55)]
    [InlineData(66)]
    public void SeriousInjuryTable_OtherResults_IsNotBitterEnmity(int roll)
    {
        Assert.False(SeriousInjuryTable.IsBitterEnmity(roll));
    }

    [Theory]
    [InlineData(36)]
    [InlineData(56)]
    [InlineData(61)]
    public void SeriousInjuryTable_HidesRosterChip(int roll)
    {
        Assert.True(SeriousInjuryTable.HidesRosterChip(roll));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(22)]
    [InlineData(35)]
    [InlineData(66)]
    public void SeriousInjuryTable_OtherResults_DoNotHideRosterChip(int roll)
    {
        Assert.False(SeriousInjuryTable.HidesRosterChip(roll));
    }

    // Capturé (61) : plus de table Core dédiée depuis la revue de portée du 2026-08-27 - la logique
    // (racheté contre rançon avec un montant saisi/déduit de la trésorerie, ou perdu/considéré mort
    // sinon) est trop simple pour justifier une abstraction Core.Rules, voir WarbandDetailViewModel.
    // EndOfGame.ApplyWarriorOutcomesAsync.

    // --- SeriousInjuryEffectTable (Palier 1 mechanized subset) -----------------------------------

    // --- Blessure du catalogue -> malus permanent (création libre, 2026-09-24) -------------------------

    [Theory]
    [InlineData("22", CharacteristicField.Movement)]
    [InlineData("26", CharacteristicField.Toughness)]
    [InlineData("31", CharacteristicField.BallisticSkill)]
    [InlineData("33", CharacteristicField.Initiative)]
    [InlineData(" 34 ", CharacteristicField.WeaponSkill)]
    public void SeriousInjuryEffectTable_TryGetPermanentPenalty_HeroInjuryWithPenalty(string rollRange, CharacteristicField expected)
    {
        Assert.True(SeriousInjuryEffectTable.TryGetPermanentPenalty(InjuryCategory.Hero, rollRange, out var field));
        Assert.Equal(expected, field);
    }

    [Theory]
    [InlineData("35")]      // Blessure profonde - parties manquées, pas un malus permanent
    [InlineData("36")]      // Dépouillé
    [InlineData("66")]      // +1 XP
    [InlineData("11-15")]   // plage, jamais un malus
    [InlineData("23")]      // à embranchement, pas un malus permanent
    [InlineData(null)]      // blessure personnalisée sans jet
    public void SeriousInjuryEffectTable_TryGetPermanentPenalty_FalseWithoutPermanentPenalty(string? rollRange)
    {
        Assert.False(SeriousInjuryEffectTable.TryGetPermanentPenalty(InjuryCategory.Hero, rollRange, out _));
    }

    [Fact]
    public void SeriousInjuryEffectTable_TryGetPermanentPenalty_FalseForHenchmanInjury()
    {
        Assert.False(SeriousInjuryEffectTable.TryGetPermanentPenalty(InjuryCategory.Henchman, "22", out _));
    }

    [Fact]
    public void CharacteristicModifier_Apply_AddsDeltaToTheRightCharacteristicOnly()
    {
        var warrior = new Warrior { WeaponSkill = 4, BallisticSkill = 3, Movement = 4 };

        CharacteristicModifier.Apply(warrior, CharacteristicField.WeaponSkill, -1);
        CharacteristicModifier.Apply(warrior, CharacteristicField.Movement, 1);

        Assert.Equal(3, warrior.WeaponSkill);
        Assert.Equal(5, warrior.Movement);
        Assert.Equal(3, warrior.BallisticSkill);
    }

    [Fact]
    public void SeriousInjuryEffectTable_22_IsMovementPenalty()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(22, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.CharacteristicPenalty, outcome.Kind);
        Assert.Equal(CharacteristicField.Movement, outcome.Field);
    }

    [Fact]
    public void SeriousInjuryEffectTable_26_IsToughnessPenalty()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(26, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.CharacteristicPenalty, outcome.Kind);
        Assert.Equal(CharacteristicField.Toughness, outcome.Field);
    }

    [Fact]
    public void SeriousInjuryEffectTable_31_IsBallisticSkillPenalty()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(31, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.CharacteristicPenalty, outcome.Kind);
        Assert.Equal(CharacteristicField.BallisticSkill, outcome.Field);
    }

    /// <summary>The 2-arg overload always behaves as if the warrior had never been blinded before -
    /// existing callers (RulesTests above, the Henchman D6 chart which never reaches 31) keep getting
    /// the ordinary -1 Ballistic Skill.</summary>
    [Fact]
    public void SeriousInjuryEffectTable_31_TwoArgOverload_NeverForcesRetirement()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(31, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.CharacteristicPenalty, outcome.Kind);
    }

    [Fact]
    public void SeriousInjuryEffectTable_31_AlreadyBlinded_IsForcedRetirement()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(31, alreadyBlindedInOneEye: true, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.ForcedRetirement, outcome.Kind);
        Assert.Null(outcome.Field);
    }

    [Fact]
    public void SeriousInjuryEffectTable_31_NotYetBlinded_StillBallisticSkillPenalty()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(31, alreadyBlindedInOneEye: false, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.CharacteristicPenalty, outcome.Kind);
        Assert.Equal(CharacteristicField.BallisticSkill, outcome.Field);
    }

    /// <summary>alreadyBlindedInOneEye only affects roll 31 - every other roll's outcome is unchanged
    /// regardless of the flag.</summary>
    [Theory]
    [InlineData(22)]
    [InlineData(26)]
    [InlineData(33)]
    [InlineData(34)]
    [InlineData(35)]
    [InlineData(36)]
    [InlineData(66)]
    public void SeriousInjuryEffectTable_AlreadyBlindedFlag_DoesNotAffectOtherRolls(int roll)
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(roll, out var withoutFlag));
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(roll, alreadyBlindedInOneEye: true, out var withFlag));
        Assert.Equal(withoutFlag, withFlag);
    }

    [Fact]
    public void SeriousInjuryEffectTable_33_IsInitiativePenalty()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(33, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.CharacteristicPenalty, outcome.Kind);
        Assert.Equal(CharacteristicField.Initiative, outcome.Field);
    }

    [Fact]
    public void SeriousInjuryEffectTable_34_IsWeaponSkillPenalty()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(34, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.CharacteristicPenalty, outcome.Kind);
        Assert.Equal(CharacteristicField.WeaponSkill, outcome.Field);
    }

    [Fact]
    public void SeriousInjuryEffectTable_35_IsMissGamesRollD3()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(35, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.MissGamesRollD3, outcome.Kind);
    }

    [Fact]
    public void SeriousInjuryEffectTable_36_IsLoseAllEquipment()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(36, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.LoseAllEquipment, outcome.Kind);
    }

    [Fact]
    public void SeriousInjuryEffectTable_66_IsGainExperience()
    {
        Assert.True(SeriousInjuryEffectTable.TryGetOutcome(66, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.GainExperience, outcome.Kind);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(23)]
    [InlineData(24)]
    [InlineData(25)]
    [InlineData(32)]
    [InlineData(41)]
    [InlineData(56)]
    [InlineData(61)]
    [InlineData(65)]
    public void SeriousInjuryEffectTable_UnmechanizedRolls_ReturnsFalse(int roll)
    {
        Assert.False(SeriousInjuryEffectTable.TryGetOutcome(roll, out _));
    }

    [Theory]
    [InlineData(23)]
    [InlineData(25)]
    [InlineData(24)]
    public void SeriousInjuryEffectTable_23And25And24_RequireBranchSubRoll(int roll)
    {
        Assert.True(SeriousInjuryEffectTable.RequiresBranchSubRoll(roll));
    }

    [Theory]
    [InlineData(24, 1)]
    [InlineData(24, 3)]
    [InlineData(24, 4)]
    [InlineData(24, 6)]
    public void SeriousInjuryEffectTable_24_NeverProducesBranchOutcome(int roll, int subRoll)
    {
        // Madness (24) still needs the branch sub-roll (RequiresBranchSubRoll above) to pick which
        // catalog Injury/SpecialRule gets attached (see SeriousInjuryTable.TryGetBranchTextKey), but
        // neither branch is a mechanized SeriousInjuryOutcome - the chip/rule reminder IS the effect.
        Assert.False(SeriousInjuryEffectTable.TryGetBranchSubRollOutcome(roll, subRoll, out _));
    }

    [Theory]
    [InlineData(22)]
    [InlineData(56)]
    public void SeriousInjuryEffectTable_OtherRolls_DoNotRequireBranchSubRoll(int roll)
    {
        Assert.False(SeriousInjuryEffectTable.RequiresBranchSubRoll(roll));
    }

    [Theory]
    [InlineData(23, 1)]
    [InlineData(25, 1)]
    public void SeriousInjuryEffectTable_SeverBranch_ReturnsFalse(int roll, int subRoll)
    {
        Assert.False(SeriousInjuryEffectTable.TryGetBranchSubRollOutcome(roll, subRoll, out _));
    }

    [Theory]
    [InlineData(23, 2)]
    [InlineData(23, 6)]
    [InlineData(25, 2)]
    [InlineData(25, 6)]
    public void SeriousInjuryEffectTable_LightBranch_IsMissNextGame(int roll, int subRoll)
    {
        Assert.True(SeriousInjuryEffectTable.TryGetBranchSubRollOutcome(roll, subRoll, out var outcome));
        Assert.Equal(SeriousInjuryEffectKind.MissNextGame, outcome.Kind);
    }

    [Fact]
    public void SeriousInjuryEffectTable_RollSubDie_AlwaysInRange()
    {
        for (var i = 0; i < 200; i++)
        {
            var roll = SeriousInjuryEffectTable.RollSubDie();
            Assert.InRange(roll, 1, 6);
        }
    }

    [Fact]
    public void SeriousInjuryEffectTable_RollD3_AlwaysInRange()
    {
        for (var i = 0; i < 200; i++)
        {
            var roll = SeriousInjuryEffectTable.RollD3();
            Assert.InRange(roll, 1, 3);
        }
    }

    // --- SeriousInjuryTable.TryGetBranchTextKey (23/24/25 branch-specific text) --------------------

    [Theory]
    [InlineData(23, 1, "InjurySerious23Severe")]
    [InlineData(23, 2, "InjurySerious23Light")]
    [InlineData(23, 6, "InjurySerious23Light")]
    [InlineData(25, 1, "InjurySerious25Severe")]
    [InlineData(25, 6, "InjurySerious25Light")]
    [InlineData(24, 1, "InjurySerious24Stupidity")]
    [InlineData(24, 3, "InjurySerious24Stupidity")]
    [InlineData(24, 4, "InjurySerious24Frenzy")]
    [InlineData(24, 6, "InjurySerious24Frenzy")]
    public void SeriousInjuryTable_TryGetBranchTextKey_ResolvesExpectedKey(int roll, int subRoll, string expectedKey)
    {
        Assert.True(SeriousInjuryTable.TryGetBranchTextKey(roll, subRoll, out var key));
        Assert.Equal(expectedKey, key);
    }

    [Theory]
    [InlineData(22, 1)]
    [InlineData(56, 3)]
    public void SeriousInjuryTable_TryGetBranchTextKey_OtherRolls_ReturnsFalse(int roll, int subRoll)
    {
        Assert.False(SeriousInjuryTable.TryGetBranchTextKey(roll, subRoll, out _));
    }

    // --- HatredTargetTable (D6, Rancune sub-roll) ------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void HatredTargetTable_1To4_IsSpecificWarrior(int roll)
    {
        Assert.True(HatredTargetTable.TryGetOutcome(roll, out var kind));
        Assert.Equal(HatredTargetKind.SpecificWarrior, kind);
    }

    [Fact]
    public void HatredTargetTable_5_IsSpecificWarband()
    {
        Assert.True(HatredTargetTable.TryGetOutcome(5, out var kind));
        Assert.Equal(HatredTargetKind.SpecificWarband, kind);
    }

    [Fact]
    public void HatredTargetTable_6_IsWarbandArchetype()
    {
        Assert.True(HatredTargetTable.TryGetOutcome(6, out var kind));
        Assert.Equal(HatredTargetKind.WarbandArchetype, kind);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-1)]
    public void HatredTargetTable_InvalidRoll_ReturnsFalse(int roll)
    {
        Assert.False(HatredTargetTable.TryGetOutcome(roll, out _));
    }

    [Fact]
    public void HatredTargetTable_RollDice_AlwaysProducesAValidRoll()
    {
        for (var i = 0; i < 200; i++)
            Assert.True(HatredTargetTable.TryGetOutcome(HatredTargetTable.RollDice(), out _));
    }

    // --- HenchmanInjuryTable (D6) ---------------------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void HenchmanInjuryTable_1And2_IsDeath(int roll)
    {
        Assert.True(HenchmanInjuryTable.IsDeath(roll));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void HenchmanInjuryTable_3To6_IsNotDeath(int roll)
    {
        Assert.False(HenchmanInjuryTable.IsDeath(roll));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void HenchmanInjuryTable_OutOfRange_ReturnsFalse(int roll)
    {
        Assert.False(HenchmanInjuryTable.TryGetTextKey(roll, out _));
    }

    // --- HeroAdvanceTable / HenchmanAdvanceTable (2D6) ------------------------------------------

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    public void HeroAdvanceTable_SkillRolls_IsSkillTrue(int roll)
    {
        Assert.True(HeroAdvanceTable.IsSkill(roll));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void HeroAdvanceTable_StatOrChoiceRolls_IsSkillFalse(int roll)
    {
        Assert.False(HeroAdvanceTable.IsSkill(roll));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(13)]
    public void HeroAdvanceTable_OutOfRange_ReturnsFalse(int roll)
    {
        Assert.False(HeroAdvanceTable.TryGetTextKey(roll, out _));
    }

    [Fact]
    public void HenchmanAdvanceTable_ValidRoll_ReturnsKey()
    {
        Assert.True(HenchmanAdvanceTable.TryGetTextKey(10, out var key));
        Assert.Equal("AdvanceHenchman10", key);
    }

    [Fact]
    public void HenchmanAdvanceTable_RollDice_AlwaysBetween2And12()
    {
        for (var i = 0; i < 200; i++)
        {
            var roll = HenchmanAdvanceTable.RollDice();
            Assert.InRange(roll, 2, 12);
        }
    }

    // --- HeroAdvanceTable/HenchmanAdvanceTable.TryGetOutcome (structured, see AdvanceOutcome) --------
    // Transcribed directly against the AdvanceHero{roll}/AdvanceHenchman{roll} flavor text already in
    // AppStrings.resx (itself already verified against the rulebook) - the highest-value test in this
    // whole feature, since a transcription error here would silently misapply every future Advance.

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    public void HeroAdvanceTable_TryGetOutcome_SkillRolls_ReturnSkillKind(int roll)
    {
        Assert.True(HeroAdvanceTable.TryGetOutcome(roll, out var outcome));
        Assert.Equal(AdvanceKind.Skill, outcome.Kind);
    }

    [Fact]
    public void HeroAdvanceTable_TryGetOutcome_Roll6_IsStrengthOrAttacksSubRoll()
    {
        Assert.True(HeroAdvanceTable.TryGetOutcome(6, out var outcome));
        Assert.Equal(AdvanceKind.CharacteristicIncrease, outcome.Kind);
        Assert.Equal(CharacteristicChoiceMode.SubRoll1D6, outcome.ChoiceMode);
        Assert.Equal(CharacteristicField.Strength, outcome.OptionA);
        Assert.Equal(CharacteristicField.Attacks, outcome.OptionB);
    }

    [Fact]
    public void HeroAdvanceTable_TryGetOutcome_Roll7_IsWeaponSkillOrBallisticSkillChoice()
    {
        Assert.True(HeroAdvanceTable.TryGetOutcome(7, out var outcome));
        Assert.Equal(AdvanceKind.CharacteristicIncrease, outcome.Kind);
        Assert.Equal(CharacteristicChoiceMode.BinaryChoice, outcome.ChoiceMode);
        Assert.Equal(CharacteristicField.WeaponSkill, outcome.OptionA);
        Assert.Equal(CharacteristicField.BallisticSkill, outcome.OptionB);
    }

    [Fact]
    public void HeroAdvanceTable_TryGetOutcome_Roll8_IsInitiativeOrLeadershipSubRoll()
    {
        Assert.True(HeroAdvanceTable.TryGetOutcome(8, out var outcome));
        Assert.Equal(CharacteristicChoiceMode.SubRoll1D6, outcome.ChoiceMode);
        Assert.Equal(CharacteristicField.Initiative, outcome.OptionA);
        Assert.Equal(CharacteristicField.Leadership, outcome.OptionB);
    }

    [Fact]
    public void HeroAdvanceTable_TryGetOutcome_Roll9_IsWoundsOrToughnessSubRoll()
    {
        Assert.True(HeroAdvanceTable.TryGetOutcome(9, out var outcome));
        Assert.Equal(CharacteristicChoiceMode.SubRoll1D6, outcome.ChoiceMode);
        Assert.Equal(CharacteristicField.Wounds, outcome.OptionA);
        Assert.Equal(CharacteristicField.Toughness, outcome.OptionB);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(13)]
    public void HeroAdvanceTable_TryGetOutcome_OutOfRange_ReturnsFalse(int roll)
    {
        Assert.False(HeroAdvanceTable.TryGetOutcome(roll, out _));
    }

    [Theory]
    [InlineData(2, CharacteristicField.Initiative)]
    [InlineData(3, CharacteristicField.Initiative)]
    [InlineData(4, CharacteristicField.Initiative)]
    [InlineData(5, CharacteristicField.Strength)]
    [InlineData(8, CharacteristicField.Attacks)]
    [InlineData(9, CharacteristicField.Leadership)]
    public void HenchmanAdvanceTable_TryGetOutcome_FixedRolls_ReturnExpectedField(int roll, CharacteristicField expected)
    {
        Assert.True(HenchmanAdvanceTable.TryGetOutcome(roll, out var outcome));
        Assert.Equal(AdvanceKind.CharacteristicIncrease, outcome.Kind);
        Assert.Equal(CharacteristicChoiceMode.FixedSingle, outcome.ChoiceMode);
        Assert.Equal(expected, outcome.FixedField);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    public void HenchmanAdvanceTable_TryGetOutcome_ChoiceRolls_AreWeaponSkillOrBallisticSkill(int roll)
    {
        Assert.True(HenchmanAdvanceTable.TryGetOutcome(roll, out var outcome));
        Assert.Equal(CharacteristicChoiceMode.BinaryChoice, outcome.ChoiceMode);
        Assert.Equal(CharacteristicField.WeaponSkill, outcome.OptionA);
        Assert.Equal(CharacteristicField.BallisticSkill, outcome.OptionB);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    public void HenchmanAdvanceTable_TryGetOutcome_PromotionRolls_ReturnPromotionKind(int roll)
    {
        Assert.True(HenchmanAdvanceTable.IsPromotion(roll));
        Assert.True(HenchmanAdvanceTable.TryGetOutcome(roll, out var outcome));
        Assert.Equal(AdvanceKind.Promotion, outcome.Kind);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(9)]
    public void HenchmanAdvanceTable_IsPromotion_NonPromotionRolls_ReturnsFalse(int roll)
    {
        Assert.False(HenchmanAdvanceTable.IsPromotion(roll));
    }

    // --- CharacteristicIncreaseRules --------------------------------------------------------------

    private static readonly CharacteristicValues DefaultValues = new(
        Movement: 4, WeaponSkill: 3, BallisticSkill: 3, Strength: 3, Toughness: 3,
        Wounds: 1, Initiative: 3, Attacks: 1, Leadership: 7);

    private static readonly CharacteristicMaxes DefaultMaxes = new(
        Movement: 4, WeaponSkill: 6, BallisticSkill: 6, Strength: 4, Toughness: 4,
        Wounds: 3, Initiative: 6, Attacks: 4, Leadership: 9);

    [Fact]
    public void CharacteristicValues_Increment_AddsOneToTargetFieldOnly()
    {
        var incremented = DefaultValues.Increment(CharacteristicField.Strength);
        Assert.Equal(DefaultValues.Strength + 1, incremented.Strength);
        Assert.Equal(DefaultValues.Toughness, incremented.Toughness);
    }

    [Fact]
    public void CharacteristicIncreaseRules_IsAtMax_BelowMax_ReturnsFalse()
    {
        Assert.False(CharacteristicIncreaseRules.IsAtMax(CharacteristicField.Strength, DefaultValues, DefaultMaxes));
    }

    [Fact]
    public void CharacteristicIncreaseRules_IsAtMax_AtMax_ReturnsTrue()
    {
        var atMax = DefaultValues with { Strength = 4 };
        Assert.True(CharacteristicIncreaseRules.IsAtMax(CharacteristicField.Strength, atMax, DefaultMaxes));
    }

    [Fact]
    public void CharacteristicIncreaseRules_IsAtMax_NullMax_NeverAtMax()
    {
        var freeTextMaxes = DefaultMaxes with { Movement = null };
        Assert.False(CharacteristicIncreaseRules.IsAtMax(CharacteristicField.Movement, DefaultValues with { Movement = 999 }, freeTextMaxes));
    }

    [Fact]
    public void CharacteristicIncreaseRules_ResolveBinaryChoice_BothEligible_RequiresFreeChoice()
    {
        var result = CharacteristicIncreaseRules.ResolveBinaryChoice(
            CharacteristicField.WeaponSkill, CharacteristicField.BallisticSkill, DefaultValues, DefaultMaxes);
        Assert.True(result.RequiresFreeChoice);
        Assert.Null(result.ForcedField);
        Assert.Null(result.FallbackOptions);
    }

    [Fact]
    public void CharacteristicIncreaseRules_ResolveBinaryChoice_OneMaxed_ForcesTheOther()
    {
        var values = DefaultValues with { WeaponSkill = 6 };
        var result = CharacteristicIncreaseRules.ResolveBinaryChoice(
            CharacteristicField.WeaponSkill, CharacteristicField.BallisticSkill, values, DefaultMaxes);
        Assert.Equal(CharacteristicField.BallisticSkill, result.ForcedField);
    }

    [Fact]
    public void CharacteristicIncreaseRules_ResolveBinaryChoice_BothMaxed_ReturnsFallbackOptions()
    {
        var values = DefaultValues with { WeaponSkill = 6, BallisticSkill = 6 };
        var result = CharacteristicIncreaseRules.ResolveBinaryChoice(
            CharacteristicField.WeaponSkill, CharacteristicField.BallisticSkill, values, DefaultMaxes);
        Assert.NotNull(result.FallbackOptions);
        Assert.DoesNotContain(CharacteristicField.WeaponSkill, result.FallbackOptions);
        Assert.DoesNotContain(CharacteristicField.BallisticSkill, result.FallbackOptions);
        Assert.Contains(CharacteristicField.Strength, result.FallbackOptions);
    }

    [Fact]
    public void CharacteristicIncreaseRules_ResolveBinaryChoice_HenchmanAlreadyIncreased_TreatedAsIneligible()
    {
        var alreadyIncreased = new[] { CharacteristicField.WeaponSkill };
        var result = CharacteristicIncreaseRules.ResolveBinaryChoice(
            CharacteristicField.WeaponSkill, CharacteristicField.BallisticSkill, DefaultValues, DefaultMaxes, alreadyIncreased);
        Assert.Equal(CharacteristicField.BallisticSkill, result.ForcedField);
    }

    [Fact]
    public void CharacteristicIncreaseRules_IsEligibleForHenchmanIncrease_AlreadyIncreased_ReturnsFalse()
    {
        var alreadyIncreased = new[] { CharacteristicField.Strength };
        Assert.False(CharacteristicIncreaseRules.IsEligibleForHenchmanIncrease(
            CharacteristicField.Strength, alreadyIncreased, DefaultValues, DefaultMaxes));
    }

    [Fact]
    public void CharacteristicIncreaseRules_IsEligibleForHenchmanIncrease_NotIncreasedNorMaxed_ReturnsTrue()
    {
        Assert.True(CharacteristicIncreaseRules.IsEligibleForHenchmanIncrease(
            CharacteristicField.Strength, Array.Empty<CharacteristicField>(), DefaultValues, DefaultMaxes));
    }

    // --- PromotionRules -----------------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void PromotionRules_BelowCap_CanPromote(int currentHeroCount)
    {
        Assert.True(PromotionRules.CanPromoteToHero(currentHeroCount));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    public void PromotionRules_AtOrAboveCap_CannotPromote(int currentHeroCount)
    {
        Assert.False(PromotionRules.CanPromoteToHero(currentHeroCount));
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(7, true)]
    public void PromotionRules_ExceedsHeroLimit(int heroCount, bool expected) =>
        Assert.Equal(expected, PromotionRules.ExceedsHeroLimit(heroCount));

    /// <summary>Ni Franc-Tireur, ni Dramatis Persona, ni guerrier passé à l'adversaire, ni Homme de main.</summary>
    [Fact]
    public void PromotionRules_WarbandHero()
    {
        Assert.True(PromotionRules.IsWarbandHero(new Warrior { IsHero = true }));
        Assert.False(PromotionRules.IsWarbandHero(new Warrior { IsHero = false }));
        Assert.False(PromotionRules.IsWarbandHero(new Warrior { IsHero = true, HiredSwordId = 3 }));
        Assert.False(PromotionRules.IsWarbandHero(new Warrior { IsHero = true, DramatisPersonaId = 3 }));
        Assert.False(PromotionRules.IsWarbandHero(new Warrior { IsHero = true, IsHostileThisBattle = true }));
    }

    [Theory]
    [InlineData(true, WarriorStatus.Active, true)]
    [InlineData(true, WarriorStatus.Sick, true)]
    [InlineData(true, WarriorStatus.Dead, false)]
    [InlineData(true, WarriorStatus.Retired, false)]
    [InlineData(false, WarriorStatus.Active, false)]
    public void PromotionRules_CountsTowardHeroLimit(bool isWarbandHero, WarriorStatus status, bool expected) =>
        Assert.Equal(expected, PromotionRules.CountsTowardHeroLimit(isWarbandHero, status));

    // --- SpellRules -------------------------------------------------------------------------------

    [Fact]
    public void SpellRules_RollDice_AlwaysBetween1And6()
    {
        for (var i = 0; i < 200; i++)
        {
            var roll = SpellRules.RollDice();
            Assert.InRange(roll, 1, 6);
        }
    }

    // --- RecruitmentRules -----------------------------------------------------------------------

    [Fact]
    public void RecruitmentRules_CanRecruit_TrueWhenUnderAllCaps()
    {
        Assert.True(RecruitmentRules.CanRecruit(currentCountForType: 0, maxCountForType: 1,
            currentTotalWarriors: 3, maxWarriors: 15, isExistingWarband: false, remainingTreasury: 100, cost: 20));
    }

    [Fact]
    public void RecruitmentRules_CanRecruit_FalseAtPerTypeMax()
    {
        Assert.False(RecruitmentRules.CanRecruit(currentCountForType: 1, maxCountForType: 1,
            currentTotalWarriors: 3, maxWarriors: 15, isExistingWarband: false, remainingTreasury: 100, cost: 20));
    }

    [Fact]
    public void RecruitmentRules_CanRecruit_FalseAtRosterCap()
    {
        Assert.False(RecruitmentRules.CanRecruit(currentCountForType: 0, maxCountForType: null,
            currentTotalWarriors: 15, maxWarriors: 15, isExistingWarband: false, remainingTreasury: 100, cost: 20));
    }

    [Fact]
    public void RecruitmentRules_CanRecruit_FalseWhenTreasuryTooLowOnNewWarband()
    {
        Assert.False(RecruitmentRules.CanRecruit(currentCountForType: 0, maxCountForType: null,
            currentTotalWarriors: 3, maxWarriors: null, isExistingWarband: false, remainingTreasury: 10, cost: 20));
    }

    [Fact]
    public void RecruitmentRules_CanRecruit_IgnoresTreasuryOnExistingWarband()
    {
        // Editing an already-created warband's roster doesn't spend from a starting budget.
        Assert.True(RecruitmentRules.CanRecruit(currentCountForType: 0, maxCountForType: null,
            currentTotalWarriors: 3, maxWarriors: null, isExistingWarband: true, remainingTreasury: 0, cost: 20));
    }

    [Fact]
    public void RecruitmentRules_MeetsMinWarriors_TrueWhenNoMinimumSet()
    {
        Assert.True(RecruitmentRules.MeetsMinWarriors(0, null));
    }

    [Fact]
    public void RecruitmentRules_MeetsMinWarriors_FalseWhenBelowMinimum()
    {
        Assert.False(RecruitmentRules.MeetsMinWarriors(2, 3));
    }

    [Fact]
    public void RecruitmentRules_MeetsMinCount_TrueWhenNoMinimumSet()
    {
        Assert.True(RecruitmentRules.MeetsMinCount(0, null));
        Assert.True(RecruitmentRules.MeetsMinCount(0, 0));
    }

    [Fact]
    public void RecruitmentRules_MeetsMinCount_FalseWhenMandatoryLeaderMissing()
    {
        // e.g. the unique leader archetype (MinCount 1) with none recruited yet.
        Assert.False(RecruitmentRules.MeetsMinCount(0, 1));
        Assert.True(RecruitmentRules.MeetsMinCount(1, 1));
    }

    [Fact]
    public void RecruitmentRules_CalculateRemainingTreasury_NewWarband_SubtractsSpent()
    {
        Assert.Equal(400, RecruitmentRules.CalculateRemainingTreasury(startingTreasury: 500, totalSpent: 100,
            isExistingWarband: false, treasuryOverride: 0));
    }

    [Fact]
    public void RecruitmentRules_CalculateRemainingTreasury_ExistingWarband_IgnoresSpentUsesOverride()
    {
        Assert.Equal(250, RecruitmentRules.CalculateRemainingTreasury(startingTreasury: 500, totalSpent: 100,
            isExistingWarband: true, treasuryOverride: 250));
    }

    // Prisoners' "escort" catch-all branch (see Models.Library.ExplorationOutcome.
    // GrantsOptionalEquippedHenchman) - the recruit itself is free, only the replicated equipment cost
    // is checked against the treasury.
    [Fact]
    public void RecruitmentRules_CanAffordEquippedHenchman_TrueWhenTreasuryCoversCost()
    {
        Assert.True(RecruitmentRules.CanAffordEquippedHenchman(availableTreasury: 50, equipmentCost: 32));
        Assert.True(RecruitmentRules.CanAffordEquippedHenchman(availableTreasury: 32, equipmentCost: 32));
    }

    [Fact]
    public void RecruitmentRules_CanAffordEquippedHenchman_FalseWhenTreasuryTooLow()
    {
        Assert.False(RecruitmentRules.CanAffordEquippedHenchman(availableTreasury: 31, equipmentCost: 32));
    }

    // Hired Sword recruitment (rulebook: "only one of each type") - deliberately no MaxWarriors/MaxCount
    // check, unlike CanRecruit above.
    [Fact]
    public void RecruitmentRules_CanRecruitHiredSword_TrueWhenNotAlreadyEngagedAndAffordable()
    {
        Assert.True(RecruitmentRules.CanRecruitHiredSword(alreadyHasThisType: false, remainingTreasury: 30, hireCost: 30));
    }

    [Fact]
    public void RecruitmentRules_CanRecruitHiredSword_FalseWhenAlreadyEngaged()
    {
        Assert.False(RecruitmentRules.CanRecruitHiredSword(alreadyHasThisType: true, remainingTreasury: 1000, hireCost: 30));
    }

    [Fact]
    public void RecruitmentRules_CanRecruitHiredSword_FalseWhenTreasuryTooLow()
    {
        Assert.False(RecruitmentRules.CanRecruitHiredSword(alreadyHasThisType: false, remainingTreasury: 29, hireCost: 30));
    }

    // "Mutants must start the game with one or more mutations each" vs the Possessed, who only "may".
    [Fact]
    public void RecruitmentRules_IsMissingMandatoryMutation_TrueForMandatoryTypeWithoutMutation()
    {
        Assert.True(RecruitmentRules.IsMissingMandatoryMutation(mustStartWithMutation: true, mutationCount: 0));
    }

    [Fact]
    public void RecruitmentRules_IsMissingMandatoryMutation_FalseOnceOneMutationBought()
    {
        Assert.False(RecruitmentRules.IsMissingMandatoryMutation(mustStartWithMutation: true, mutationCount: 1));
    }

    [Fact]
    public void RecruitmentRules_IsMissingMandatoryMutation_FalseForOptionalType()
    {
        Assert.False(RecruitmentRules.IsMissingMandatoryMutation(mustStartWithMutation: false, mutationCount: 0));
    }

    // --- WarbandRatingRules -----------------------------------------------------------------------
    //
    // Single source of truth replacing two previously-disagreeing inline formulas (WarbandDetailViewModel
    // vs WarbandService.GetWarbandRatingAsync) - unified behaviour: multiplies by HeadCount, and
    // substitutes HiredSwordBaseRating + Experience for a Hired Sword instead of (IsLargeCreature ? 20 : 5) + Experience.

    [Fact]
    public void WarbandRatingRules_WarriorContribution_OrdinaryHero()
    {
        Assert.Equal(5 + 8, WarbandRatingRules.WarriorContribution(isLargeCreature: false, experience: 8, headCount: 1, hiredSwordBaseRating: null));
    }

    [Fact]
    public void WarbandRatingRules_WarriorContribution_LargeCreatureUsesTwentyBase()
    {
        Assert.Equal(20 + 3, WarbandRatingRules.WarriorContribution(isLargeCreature: true, experience: 3, headCount: 1, hiredSwordBaseRating: null));
    }

    [Fact]
    public void WarbandRatingRules_WarriorContribution_MultipliesByHeadCount()
    {
        Assert.Equal((5 + 2) * 4, WarbandRatingRules.WarriorContribution(isLargeCreature: false, experience: 2, headCount: 4, hiredSwordBaseRating: null));
    }

    [Fact]
    public void WarbandRatingRules_WarriorContribution_HiredSwordUsesBaseRatingInsteadOfFlatFive()
    {
        Assert.Equal(22 + 6, WarbandRatingRules.WarriorContribution(isLargeCreature: false, experience: 6, headCount: 1, hiredSwordBaseRating: 22));
    }

    // --- FistfulOfCrownsRules (qui porte « Une Poignée d'Or ») ---------------------------------------------

    private static DramatisPersona Persona(int id, string name, bool carriesRule, int? partnerId = null, bool hidden = false) => new()
    {
        Id = id,
        Name = name,
        PairedWithDramatisPersonaId = partnerId,
        IsHiddenFromSearchPicker = hidden,
        SpecialRules = carriesRule ? new List<SpecialRule> { new() { Id = 99, Name = "A Fistful of Crowns" } } : new(),
    };

    [Fact]
    public void FistfulOfCrowns_Groups_DuoIsListedOnce_VisibleHalfFirst()
    {
        // Ulli (moitié masquée) avant Marquand dans le catalogue : le duo reste mené par Marquand.
        var catalog = new[] { Persona(2, "Ulli", true, partnerId: 1, hidden: true), Persona(1, "Marquand", true, partnerId: 2) };

        var group = Assert.Single(FistfulOfCrownsRules.Groups(catalog, 99));

        Assert.Equal(1, group.Primary.Id);
        Assert.Equal(2, group.Partner?.Id);
        Assert.Equal("Marquand & Ulli", group.DisplayName);
    }

    [Fact]
    public void FistfulOfCrowns_Groups_DuoWhereOnlyOneHalfCarriesTheRule_StillHasBoth()
    {
        var catalog = new[] { Persona(1, "Marquand", false, partnerId: 2), Persona(2, "Ulli", true, partnerId: 1, hidden: true) };

        var group = Assert.Single(FistfulOfCrownsRules.Groups(catalog, 99));

        Assert.Equal(1, group.Primary.Id);
        Assert.Equal(2, group.Partner?.Id);
    }

    [Fact]
    public void FistfulOfCrowns_Groups_LonePersonae_AreEachTheirOwnGroup_OthersIgnored()
    {
        var catalog = new[]
        {
            Persona(1, "Marquand", true, partnerId: 2), Persona(2, "Ulli", true, partnerId: 1, hidden: true),
            Persona(3, "Johann", false), Persona(4, "Bertha", true), Persona(5, "Aenur", true),
        };

        var groups = FistfulOfCrownsRules.Groups(catalog, 99);

        Assert.Equal(new[] { 1, 4, 5 }, groups.Select(g => g.Primary.Id));
        Assert.All(groups.Skip(1), g => Assert.Null(g.Partner));
        Assert.Equal("Bertha", groups[1].DisplayName);
        Assert.True(groups[0].Contains(2));
        Assert.False(groups[1].Contains(3));
    }

    [Fact]
    public void FistfulOfCrowns_Groups_RuleMissingFromCatalog_NoGroup() =>
        Assert.Empty(FistfulOfCrownsRules.Groups(new[] { Persona(1, "Marquand", true) }, null));

    // --- PairDebtRules.SettleInOrder (plusieurs paiements la même partie) ------------------------------------

    [Fact]
    public void PairDebt_SettleInOrder_LonePayment_PaidInGoldWhenAffordable()
    {
        var outcome = Assert.Single(PairDebtRules.SettleInOrder(new[] { 40 }, 40, new[] { ("Épée", 10) }, l => l.Item2));

        Assert.Equal(PairDebtPayment.Gold, outcome.Payment);
        Assert.Empty(outcome.SeizedLines);
    }

    [Fact]
    public void PairDebt_SettleInOrder_GoldPaidFirst_LeavesLessForTheNext()
    {
        // 100 CO : 70 payés en or pour le premier, il en reste 30 pour les 50 du second -> la réserve (60) paie.
        var outcomes = PairDebtRules.SettleInOrder(new[] { 70, 50 }, 100, new[] { ("Épée en Gromril", 60) }, l => l.Item2);

        Assert.Equal(PairDebtPayment.Gold, outcomes[0].Payment);
        Assert.Equal(PairDebtPayment.SeizeEquipment, outcomes[1].Payment);
        Assert.Equal(new[] { ("Épée en Gromril", 60) }, outcomes[1].SeizedLines);
    }

    [Fact]
    public void PairDebt_SettleInOrder_TwoSeizures_NeverTakeTheSameLine()
    {
        var reserve = new[] { ("Arc", 30), ("Épée", 30), ("Hache", 10) };

        var outcomes = PairDebtRules.SettleInOrder(new[] { 30, 30 }, 0, reserve, l => l.Item2);

        Assert.Equal(new[] { ("Arc", 30) }, outcomes[0].SeizedLines);
        Assert.Equal(new[] { ("Épée", 30) }, outcomes[1].SeizedLines);
    }

    [Fact]
    public void PairDebt_SettleInOrder_ReserveEmptiedByTheFirst_SecondIsADuel()
    {
        var outcomes = PairDebtRules.SettleInOrder(new[] { 30, 20 }, 0, new[] { ("Arc", 30), ("Hache", 10) }, l => l.Item2);

        Assert.Equal(PairDebtPayment.SeizeEquipment, outcomes[0].Payment);
        Assert.Equal(PairDebtPayment.Duel, outcomes[1].Payment);
        Assert.Empty(outcomes[1].SeizedLines);
    }

    [Fact]
    public void PairDebt_SettleInOrder_NothingDue_TouchesNeitherGoldNorReserve()
    {
        var outcomes = PairDebtRules.SettleInOrder(new[] { 0, 50 }, 50, new[] { ("Arc", 30) }, l => l.Item2);

        Assert.Equal(PairDebtPayment.None, outcomes[0].Payment);
        Assert.Equal(PairDebtPayment.Gold, outcomes[1].Payment);
    }

    [Fact]
    public void PairDebt_SettleInOrder_LonePersonaTooExpensive_DuelWhenNoReserve()
    {
        var outcome = Assert.Single(PairDebtRules.SettleInOrder(new[] { 80 }, 20, Array.Empty<(string, int)>(), l => l.Item2));

        Assert.Equal(PairDebtPayment.Duel, outcome.Payment);
    }

    // --- PairDebtRules (« Où est l'Argent ? ») ----------------------------------------------------

    [Theory]
    [InlineData(0, 100, PairDebtSettlement.None)]
    [InlineData(50, 60, PairDebtSettlement.SeizeEquipment)]
    [InlineData(50, 50, PairDebtSettlement.SeizeEquipment)]
    [InlineData(50, 49, PairDebtSettlement.Duel)]
    [InlineData(50, 0, PairDebtSettlement.Duel)]
    public void PairDebt_Settle_ReserveCoversTheDebtOrItIsADuel(int due, int reserveValue, PairDebtSettlement expected) =>
        Assert.Equal(expected, PairDebtRules.Settle(due, reserveValue));

    [Fact]
    public void PairDebt_Seizure_TakesTheMostValuableFirst_AndStopsOnceCovered()
    {
        // Rançon de 50 CO : l'Épée en Gromril (60) suffit, les trois épées à 10 CO restent.
        var reserve = new[] { ("Épée", 10), ("Épée", 10), ("Épée en Gromril", 60), ("Épée", 10) };

        var seized = PairDebtRules.SelectSeizedLines(reserve, l => l.Item2, 50);

        Assert.Equal(new[] { ("Épée en Gromril", 60) }, seized);
    }

    [Fact]
    public void PairDebt_Seizure_KeepsAddingWholeLinesUntilReached()
    {
        var reserve = new[] { ("Hache", 5), ("Arc", 10), ("Bouclier", 5), ("Épée", 10) };

        var seized = PairDebtRules.SelectSeizedLines(reserve, l => l.Item2, 22);

        // 10 + 10 = 20 < 22 : une ligne de plus, la première à 5 dans l'ordre de la réserve.
        Assert.Equal(new[] { ("Arc", 10), ("Épée", 10), ("Hache", 5) }, seized);
    }

    [Fact]
    public void PairDebt_Seizure_NothingDue_TakesNothing() =>
        Assert.Empty(PairDebtRules.SelectSeizedLines(new[] { 10, 20 }, v => v, 0));

    // --- EquipmentPricing -----------------------------------------------------------------------

    [Fact]
    public void EquipmentPricing_FirstDagger_IsEligibleWhenNoneCarriedYet()
    {
        Assert.True(EquipmentPricing.IsFreeDaggerEligible(isFreeDaggerItem: true, alreadyCarriesFreeDagger: false));
    }

    [Fact]
    public void EquipmentPricing_SecondDagger_NotEligible()
    {
        Assert.False(EquipmentPricing.IsFreeDaggerEligible(isFreeDaggerItem: true, alreadyCarriesFreeDagger: true));
    }

    [Fact]
    public void EquipmentPricing_NonDaggerItem_NeverEligible()
    {
        Assert.False(EquipmentPricing.IsFreeDaggerEligible(isFreeDaggerItem: false, alreadyCarriesFreeDagger: false));
    }

    /// <summary>Support #6 : 3 renforts à deux dagues chacun = 3 gratuites, 3 à payer ; des dagues prises dans la
    /// réserve ne retirent rien à la gratuité.</summary>
    [Theory]
    [InlineData(3, 3, 0)]
    [InlineData(6, 3, 3)]
    [InlineData(4, 3, 1)]
    [InlineData(2, 3, 0)]
    public void DaggersToPay_OneFreeDaggerPerNewModel(int bought, int newModels, int expected) =>
        Assert.Equal(expected, EquipmentPricing.DaggersToPay(bought, newModels));

    [Fact]
    public void EquipmentPricing_CalculateCost_FreeIsAlwaysZero()
    {
        Assert.Equal(0, EquipmentPricing.CalculateCost(baseCost: 30, materialCostMultiplier: 11, isFree: true));
    }

    [Fact]
    public void EquipmentPricing_CalculateCost_NoMaterial_IsBaseCost()
    {
        Assert.Equal(30, EquipmentPricing.CalculateCost(baseCost: 30, materialCostMultiplier: null, isFree: false));
    }

    [Fact]
    public void EquipmentPricing_CalculateCost_Gromril_MultipliesBaseCost()
    {
        // Gromril = ×11 per CLAUDE.md (Gromril 11, Ithilmar 9).
        Assert.Equal(330, EquipmentPricing.CalculateCost(baseCost: 30, materialCostMultiplier: 11, isFree: false));
    }

    // --- DiceFormula -----------------------------------------------------------------------------

    [Fact]
    public void DiceFormula_FlatInteger_ReturnsItself()
    {
        Assert.Equal(100, DiceFormula.Roll("100"));
    }

    [Fact]
    public void DiceFormula_D6_IsWithinRange()
    {
        for (var i = 0; i < 50; i++)
        {
            var roll = DiceFormula.Roll("D6");
            Assert.InRange(roll, 1, 6);
        }
    }

    [Fact]
    public void DiceFormula_2D6_IsWithinRange()
    {
        for (var i = 0; i < 50; i++)
        {
            var roll = DiceFormula.Roll("2D6");
            Assert.InRange(roll, 2, 12);
        }
    }

    [Fact]
    public void DiceFormula_D3_IsWithinRange()
    {
        for (var i = 0; i < 50; i++)
        {
            var roll = DiceFormula.Roll("D3");
            Assert.InRange(roll, 1, 3);
        }
    }

    [Fact]
    public void DiceFormula_D6PlusFlat_AddsAfterSum()
    {
        for (var i = 0; i < 50; i++)
        {
            var roll = DiceFormula.Roll("D6+1");
            Assert.InRange(roll, 2, 7);
        }
    }

    [Fact]
    public void DiceFormula_D6TimesFlat_MultipliesSum()
    {
        for (var i = 0; i < 50; i++)
        {
            var roll = DiceFormula.Roll("D6x10");
            Assert.InRange(roll, 10, 60);
            Assert.Equal(0, roll % 10);
        }
    }

    [Fact]
    public void DiceFormula_2D6TimesFlat_MultipliesSum()
    {
        for (var i = 0; i < 50; i++)
        {
            var roll = DiceFormula.Roll("2D6x5");
            Assert.InRange(roll, 10, 60);
            Assert.Equal(0, roll % 5);
        }
    }

    [Fact]
    public void DiceFormula_InvalidFormula_Throws()
    {
        Assert.Throws<FormatException>(() => DiceFormula.Roll("banana"));
    }

    [Fact]
    public void DiceFormula_Apply_2D6x5_MultipliesGivenSum()
    {
        Assert.Equal(30, DiceFormula.Apply("2D6x5", [3, 3]));
    }

    [Fact]
    public void DiceFormula_Apply_D6Plus1_AddsAfterGivenSum()
    {
        Assert.Equal(5, DiceFormula.Apply("D6+1", [4]));
    }

    [Fact]
    public void DiceFormula_Apply_FlatInteger_IgnoresGivenDice()
    {
        Assert.Equal(100, DiceFormula.Apply("100", [3, 3]));
    }

    /// <summary>Une formule reçue par fichier ou QR n'est jamais sûre : hors bornes, elle est refusée comme
    /// une formule illisible au lieu de lancer deux milliards de dés ou de déborder d'un int.</summary>
    [Theory]
    [InlineData("2000000000D6")]
    [InlineData("101D6")]
    [InlineData("0D6")]
    [InlineData("D0")]
    [InlineData("D101")]
    [InlineData("D2147483647")]
    [InlineData("D6x10001")]
    [InlineData("D6+10001")]
    [InlineData("10001")]
    [InlineData("99999999999D6")]
    [InlineData("D99999999999")]
    [InlineData("D6x99999999999")]
    [InlineData("99999999999")]
    public void DiceFormula_OutOfBounds_IsRefused(string formula)
    {
        Assert.Throws<FormatException>(() => DiceFormula.Roll(formula));
        Assert.Throws<FormatException>(() => DiceFormula.Apply(formula, [1]));
        Assert.Null(DiceFormula.TryRoll(formula));
        Assert.Null(DiceFormula.TryApply(formula, [1]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("banana")]
    public void DiceFormula_TryRoll_UnreadableFormula_IsNull(string? formula) => Assert.Null(DiceFormula.TryRoll(formula));

    /// <summary>Les deux dés de la Maison du Marchand sont tapés par le joueur, sans borne de saisie.</summary>
    [Fact]
    public void DiceFormula_TryApply_TypedDiceTooLarge_IsNull()
    {
        Assert.Equal(30, DiceFormula.TryApply("2D6x5", [3, 3]));
        Assert.Null(DiceFormula.TryApply("2D6x5", [2_000_000_000, 2_000_000_000]));
    }

    [Theory]
    [InlineData("100D100x10000", 1_000_000, 100_000_000)]
    [InlineData("D6+10000", 10_001, 10_006)]
    [InlineData("10000", 10_000, 10_000)]
    public void DiceFormula_AtTheBounds_StillRolls(string formula, int min, int max) =>
        Assert.InRange(DiceFormula.Roll(formula), min, max);

    /// <summary>Les bornes ne doivent refuser aucune formule du contenu officiel.</summary>
    [Fact]
    public void DiceFormula_EveryFormulaOfTheSeed_IsAccepted()
    {
        var assembly = typeof(DiceFormula).Assembly;
        var formulas = assembly.GetManifestResourceNames()
            .Where(n => n.Contains(".SeedData.") && n.EndsWith(".json"))
            .SelectMany(n =>
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(n)!);
                return System.Text.RegularExpressions.Regex
                    .Matches(reader.ReadToEnd(), """
                        "(?:\w*Formula|value)"\s*:\s*"(\d*D?\d+(?:[x+]\d+)?)"
                        """, System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                    .Select(m => m.Groups[1].Value).ToList();
            })
            .Distinct().ToList();

        Assert.Contains("5D6x5", formulas);
        Assert.Contains("2D6", formulas);
        Assert.All(formulas, f => Assert.True(DiceFormula.Roll(f) > 0, f));
    }

    // --- ExplorationChart --------------------------------------------------------------------------

    [Theory]
    [InlineData(3, false, 0, 3)]
    [InlineData(3, true, 0, 4)]
    [InlineData(4, true, 1, 6)]
    [InlineData(6, true, 2, 6)] // hard-capped at 6 even though sources would allow 9
    [InlineData(4, true, int.MaxValue, 6)]
    [InlineData(4, true, -50, 0)] // jamais négatif : la liste de dés de l'étape se vide, sans planter
    public void ExplorationChart_ComputeDiceCount_CapsAtSix(int heroes, bool won, int bonus, int expected)
    {
        Assert.Equal(expected, ExplorationChart.ComputeDiceCount(heroes, won, bonus));
    }

    [Fact]
    public void ExplorationChart_DetectMultiples_NoRepeat_ReturnsNull()
    {
        Assert.Null(ExplorationChart.DetectMultiples([1, 2, 3, 4]));
    }

    [Fact]
    public void ExplorationChart_DetectMultiples_SimpleDouble()
    {
        Assert.Equal((2, 3), ExplorationChart.DetectMultiples([3, 3, 1, 2]));
    }

    [Fact]
    public void ExplorationChart_DetectMultiples_TripleBeatsDouble_RegardlessOfFace()
    {
        // Rulebook example: double 3 and triple 5 -> only the triple 5 counts.
        Assert.Equal((3, 5), ExplorationChart.DetectMultiples([3, 3, 5, 5, 5]));
    }

    [Fact]
    public void ExplorationChart_DetectMultiples_TieOnCount_HighestFaceWins()
    {
        // Rulebook example: double 1 and double 3 -> the double 3 counts.
        Assert.Equal((2, 3), ExplorationChart.DetectMultiples([1, 1, 3, 3]));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(11, 2)]
    [InlineData(12, 3)]
    [InlineData(17, 3)]
    [InlineData(18, 4)]
    [InlineData(24, 4)]
    [InlineData(25, 5)]
    [InlineData(30, 5)]
    [InlineData(31, 6)]
    [InlineData(35, 6)]
    [InlineData(36, 7)]
    [InlineData(50, 7)]
    public void ExplorationChart_ShardsFound_MatchesTable(int diceSum, int expectedShards)
    {
        Assert.Equal(expectedShards, ExplorationChart.ShardsFound(diceSum));
    }

    [Fact]
    public void ExplorationChart_RollStatTest_Toughness_IsWithinD6Range()
    {
        for (var i = 0; i < 50; i++)
            Assert.InRange(ExplorationChart.RollStatTest(ExplorationStatField.Toughness), 1, 6);
    }

    [Fact]
    public void ExplorationChart_RollStatTest_Leadership_IsWithin2D6Range()
    {
        for (var i = 0; i < 50; i++)
            Assert.InRange(ExplorationChart.RollStatTest(ExplorationStatField.Leadership), 2, 12);
    }

    [Fact]
    public void ExplorationChart_PassesStatTest_RollOfSix_AlwaysFailsRegardlessOfStat()
    {
        // RulesReference "Tests de caractéristiques": a roll of 6 is always a failure, even if the
        // tested stat is 6 or higher (e.g. a Toughness of 6 would otherwise pass 6 <= 6).
        Assert.False(ExplorationChart.PassesStatTest(ExplorationStatField.Toughness, roll: 6, statValue: 6));
        Assert.False(ExplorationChart.PassesStatTest(ExplorationStatField.Toughness, roll: 6, statValue: 10));
    }

    [Fact]
    public void ExplorationChart_PassesStatTest_Leadership_RollOfSix_ComparesNormally()
    {
        // The roll-of-6 auto-fail is specific to the general 1D6 rule - Commandement tests (2D6) have no
        // such stated exception, so a 6 (a perfectly ordinary 2D6 sum) is just compared to Cd as usual.
        Assert.True(ExplorationChart.PassesStatTest(ExplorationStatField.Leadership, roll: 6, statValue: 6));
        Assert.False(ExplorationChart.PassesStatTest(ExplorationStatField.Leadership, roll: 6, statValue: 5));
    }

    [Fact]
    public void ExplorationChart_PassesStatTest_NormalRoll_ComparesToStat()
    {
        Assert.True(ExplorationChart.PassesStatTest(ExplorationStatField.Toughness, roll: 3, statValue: 3));
        Assert.False(ExplorationChart.PassesStatTest(ExplorationStatField.Toughness, roll: 4, statValue: 3));
    }

    // --- ExplorationOutcomeResolver -----------------------------------------------------------------
    //
    // Fixtures mirror the real seed shapes (see Data/SeedData/ExplorationResults.json) rather than
    // minimal synthetic ones, so a fixture drifting out of sync with the actual JSON would be obvious.

    private static ExplorationOutcome Outcome(ExplorationOutcomeKind kind, int? subRollMin = null, int? subRollMax = null, bool? statTestPass = null,
        bool requiresDoubleRoll = false, List<string>? restrictedToWarbandArchetypeNames = null, bool grantsNextExplorationBonusDie = false) =>
        new()
        {
            Kind = kind,
            SubRollMin = subRollMin,
            SubRollMax = subRollMax,
            StatTestPass = statTestPass,
            RequiresDoubleRoll = requiresDoubleRoll,
            RestrictedToWarbandArchetypeOfficialIds = restrictedToWarbandArchetypeNames ?? [],
            GrantsNextExplorationBonusDie = grantsNextExplorationBonusDie
        };

    // Straggler (2,4): Groupe B "conditionné par la bande" - une branche par bande spécifique, une
    // branche catch-all (sans restriction) pour toutes les autres.
    private static ExplorationResult Straggler() => new()
    {
        DiceCount = 2,
        Value = 4,
        RollsIndependently = true,
        Outcomes =
        [
            Outcome(ExplorationOutcomeKind.Gold, restrictedToWarbandArchetypeNames: ["Skaven of Clan Eshin"]),
            Outcome(ExplorationOutcomeKind.None, restrictedToWarbandArchetypeNames: ["Cult of the Possessed"]),
            Outcome(ExplorationOutcomeKind.None, restrictedToWarbandArchetypeNames: ["Undead"]),
            Outcome(ExplorationOutcomeKind.None, grantsNextExplorationBonusDie: true)
        ]
    };

    // Corpse (2,3): five mutually exclusive sub-roll branches, no Auto branch at all.
    private static ExplorationResult Corpse() => new()
    {
        DiceCount = 2,
        Value = 3,
        Outcomes =
        [
            Outcome(ExplorationOutcomeKind.Gold, 1, 2),
            Outcome(ExplorationOutcomeKind.Item, 3, 3),
            Outcome(ExplorationOutcomeKind.Item, 4, 4),
            Outcome(ExplorationOutcomeKind.Item, 5, 5),
            Outcome(ExplorationOutcomeKind.Item, 6, 6)
        ]
    };

    // Shop (2,2): Auto gold branch + a sub-roll-gated bonus item on the SAME die (roll of 1).
    private static ExplorationResult Shop() => new()
    {
        DiceCount = 2,
        Value = 2,
        Outcomes = [Outcome(ExplorationOutcomeKind.Gold), Outcome(ExplorationOutcomeKind.Item, 1, 1)]
    };

    // Well (2,1): stat test, Pass = wyrdstone, Fail = sickness (no sub-roll at all).
    private static ExplorationResult Well() => new()
    {
        DiceCount = 2,
        Value = 1,
        StatTestField = ExplorationStatField.Toughness,
        Outcomes = [Outcome(ExplorationOutcomeKind.Wyrdstone, statTestPass: true), Outcome(ExplorationOutcomeKind.None, statTestPass: false)]
    };

    // Merchant's House (5,4): paired 2D6 double check, normal roll = gold, a double = the item instead.
    private static ExplorationResult MerchantsHouse() => new()
    {
        DiceCount = 5,
        Value = 4,
        RequiresDoubleRoll = true,
        Outcomes = [Outcome(ExplorationOutcomeKind.Gold), Outcome(ExplorationOutcomeKind.Item, requiresDoubleRoll: true)]
    };

    // Shattered Building (5,5): Auto wyrdstone (always found) + an ADDITIONAL Leadership test for a
    // bonus item (Wardog) - only a Pass branch exists, Fail resolves to nothing.
    private static ExplorationResult ShatteredBuilding() => new()
    {
        DiceCount = 5,
        Value = 5,
        BonusStatTestField = ExplorationStatField.Leadership,
        Outcomes = [Outcome(ExplorationOutcomeKind.Wyrdstone), Outcome(ExplorationOutcomeKind.Item, statTestPass: true)]
    };

    [Fact]
    public void ExplorationOutcomeResolver_ResolveAutoOutcome_SingleFlatBranch()
    {
        var ruinedHovels = new ExplorationResult { Outcomes = [Outcome(ExplorationOutcomeKind.Gold)] };
        Assert.Equal(ExplorationOutcomeKind.Gold, ExplorationOutcomeResolver.ResolveAutoOutcome(ruinedHovels)?.Kind);
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveAutoOutcome_NullForSubRollOnlyResult()
    {
        Assert.Null(ExplorationOutcomeResolver.ResolveAutoOutcome(Corpse()));
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveAutoOutcome_NullWhenStatTestGated()
    {
        // Well's branches are Auto-shaped (no sub-roll) but must never resolve before the stat test.
        Assert.Null(ExplorationOutcomeResolver.ResolveAutoOutcome(Well()));
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveSubRollOutcome_PicksMatchingRange()
    {
        var outcome = ExplorationOutcomeResolver.ResolveSubRollOutcome(Corpse(), 4);
        Assert.Equal(ExplorationOutcomeKind.Item, outcome?.Kind);
        Assert.Equal(4, outcome?.SubRollMin);
    }

    [Theory]
    [InlineData(3, true)]  // roll == stat: still a pass ("equal to or lower than")
    [InlineData(4, false)] // roll one above stat: fails
    public void ExplorationOutcomeResolver_ResolveStatTestOutcome_ComparesRollToStat(int roll, bool expectedPass)
    {
        var outcome = ExplorationOutcomeResolver.ResolveStatTestOutcome(Well(), roll, statValue: 3);
        Assert.Equal(expectedPass, outcome?.StatTestPass);
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveStatTestOutcome_RollOfSix_FailsEvenIfStatIsHighEnough()
    {
        var outcome = ExplorationOutcomeResolver.ResolveStatTestOutcome(Well(), roll: 6, statValue: 6);
        Assert.Equal(false, outcome?.StatTestPass);
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveBonusItemOutcome_Shop_MatchesOnSameDie()
    {
        var shop = Shop();
        var goldOutcome = ExplorationOutcomeResolver.ResolveAutoOutcome(shop);
        var bonus = ExplorationOutcomeResolver.ResolveBonusItemOutcome(shop, goldOutcome, roll: 1);
        Assert.Equal(ExplorationOutcomeKind.Item, bonus?.Kind);
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveBonusItemOutcome_Shop_NoBonusOutsideRange()
    {
        var shop = Shop();
        var goldOutcome = ExplorationOutcomeResolver.ResolveAutoOutcome(shop);
        Assert.Null(ExplorationOutcomeResolver.ResolveBonusItemOutcome(shop, goldOutcome, roll: 4));
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveBonusItemOutcome_Regression_CorpseGoldNeverTriggersBonus()
    {
        // Bug found 2026-08-18: a Corpse gold roll of "4" spuriously matched Corpse's own sub-roll-4
        // Axe branch, because the original check never verified the resolved Gold outcome was itself
        // an Auto branch. Corpse's Gold branch is sub-roll-selected (1-2), never Auto - so no bonus
        // should ever resolve for it, regardless of the roll value passed in.
        var corpse = Corpse();
        var goldOutcome = ExplorationOutcomeResolver.ResolveSubRollOutcome(corpse, 1); // picks the 1-2 Gold branch
        Assert.Equal(ExplorationOutcomeKind.Gold, goldOutcome?.Kind);
        Assert.Null(ExplorationOutcomeResolver.ResolveBonusItemOutcome(corpse, goldOutcome, roll: 4));
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveAutoOutcome_NullForDoubleRollGatedResult()
    {
        Assert.Null(ExplorationOutcomeResolver.ResolveAutoOutcome(MerchantsHouse()));
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveAutoOutcome_NullForRollsIndependentlyResult()
    {
        // Regression (2026-08-20): every Straggler Outcome has SubRollMin null (they're picked by
        // warband identity, not a sub-roll) - without the RollsIndependently guard, ResolveAutoOutcome
        // would silently grab the FIRST one (Skaven gold) regardless of who's actually playing.
        Assert.Null(ExplorationOutcomeResolver.ResolveAutoOutcome(Straggler()));
    }

    [Theory]
    [InlineData("Skaven of Clan Eshin", ExplorationOutcomeKind.Gold)]
    [InlineData("Cult of the Possessed", ExplorationOutcomeKind.None)]
    [InlineData("Undead", ExplorationOutcomeKind.None)]
    public void ExplorationOutcomeResolver_ResolveWarbandOutcome_MatchesRestrictedBranch(string warbandName, ExplorationOutcomeKind expectedKind)
    {
        var outcome = ExplorationOutcomeResolver.ResolveWarbandOutcome(Straggler(), warbandName);
        Assert.Equal(expectedKind, outcome?.Kind);
        Assert.Contains(warbandName, outcome!.RestrictedToWarbandArchetypeOfficialIds);
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveWarbandOutcome_FallsBackToCatchAllForUnlistedWarband()
    {
        var outcome = ExplorationOutcomeResolver.ResolveWarbandOutcome(Straggler(), "Witch Hunters");
        Assert.NotNull(outcome);
        Assert.Empty(outcome!.RestrictedToWarbandArchetypeOfficialIds);
        Assert.True(outcome.GrantsNextExplorationBonusDie);
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveWarbandOutcome_NullWhenResultNotThisShape()
    {
        // Corpse is a normal sub-roll result, not a "conditioned by warband identity" one - no Outcome
        // carries a restriction, so ResolveWarbandOutcome must not claim it (even though Corpse isn't
        // RollsIndependently either, both guards matter independently).
        Assert.Null(ExplorationOutcomeResolver.ResolveWarbandOutcome(Corpse(), "Skaven of Clan Eshin"));
    }

    [Fact]
    public void CharacteristicIncreaseRules_WithEquipmentBonuses_RaisesOnlyTheGrantedMax()
    {
        var maxes = new CharacteristicMaxes(4, 6, 6, 4, 4, 3, 6, 4, 9);
        var manual = new EquipmentItem { Id = 1, RaisesCharacteristicMax = CharacteristicField.WeaponSkill };
        var raised = CharacteristicIncreaseRules.WithEquipmentBonuses(maxes, new[] { manual, new EquipmentItem { Id = 2 } });
        Assert.Equal(7, raised.WeaponSkill);
        Assert.Equal(6, raised.BallisticSkill);
    }

    [Fact]
    public void CharacteristicIncreaseRules_WithEquipmentBonuses_UnknownMaxStaysUnknown()
    {
        var maxes = new CharacteristicMaxes(null, null, null, null, null, null, null, null, null);
        var manual = new EquipmentItem { Id = 1, RaisesCharacteristicMax = CharacteristicField.WeaponSkill };
        Assert.Null(CharacteristicIncreaseRules.WithEquipmentBonuses(maxes, new[] { manual }).WeaponSkill);
    }

    [Fact]
    public void CharacteristicIncreaseRules_TrainingManual_LetsWeaponSkillPassRacialMax()
    {
        var current = new CharacteristicValues(4, 6, 3, 3, 3, 1, 3, 1, 7);
        var maxes = new CharacteristicMaxes(4, 6, 6, 4, 4, 3, 6, 4, 9);
        var manual = new EquipmentItem { Id = 1, RaisesCharacteristicMax = CharacteristicField.WeaponSkill };
        Assert.True(CharacteristicIncreaseRules.IsAtMax(CharacteristicField.WeaponSkill, current, maxes));
        Assert.False(CharacteristicIncreaseRules.IsAtMax(CharacteristicField.WeaponSkill, current,
            CharacteristicIncreaseRules.WithEquipmentBonuses(maxes, new[] { manual })));
    }

    [Fact]
    public void ExplorationOutcomeResolver_IsOutsideWarbandRestriction_FalseForSuggestedBranch()
    {
        var straggler = Straggler();
        var suggested = ExplorationOutcomeResolver.ResolveWarbandOutcome(straggler, "Skaven of Clan Eshin")!;
        Assert.False(ExplorationOutcomeResolver.IsOutsideWarbandRestriction(straggler, suggested, "Skaven of Clan Eshin"));
    }

    [Fact]
    public void ExplorationOutcomeResolver_IsOutsideWarbandRestriction_TrueForAnotherWarbandsBranch()
    {
        var straggler = Straggler();
        var undeadBranch = ExplorationOutcomeResolver.ResolveWarbandOutcome(straggler, "Undead")!;
        Assert.True(ExplorationOutcomeResolver.IsOutsideWarbandRestriction(straggler, undeadBranch, "Witch Hunters"));
    }

    [Fact]
    public void ExplorationOutcomeResolver_IsOutsideWarbandRestriction_TrueForCatchAllWhenWarbandHasItsOwn()
    {
        // A Skaven warband picking the "any other warband" branch is outside the rulebook too.
        var straggler = Straggler();
        var catchAll = straggler.Outcomes.Single(o => o.RestrictedToWarbandArchetypeOfficialIds.Count == 0);
        Assert.True(ExplorationOutcomeResolver.IsOutsideWarbandRestriction(straggler, catchAll, "Skaven of Clan Eshin"));
    }

    [Fact]
    public void ExplorationOutcomeResolver_IsOutsideWarbandRestriction_FalseWhenResultNotThisShape()
    {
        var corpse = Corpse();
        Assert.False(ExplorationOutcomeResolver.IsOutsideWarbandRestriction(corpse, corpse.Outcomes[0], "Skaven of Clan Eshin"));
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveDoubleRollOutcome_NoDouble_ReturnsGold()
    {
        Assert.Equal(ExplorationOutcomeKind.Gold, ExplorationOutcomeResolver.ResolveDoubleRollOutcome(MerchantsHouse(), 2, 5)?.Kind);
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveDoubleRollOutcome_Double_ReturnsItem()
    {
        Assert.Equal(ExplorationOutcomeKind.Item, ExplorationOutcomeResolver.ResolveDoubleRollOutcome(MerchantsHouse(), 3, 3)?.Kind);
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveDoubleRollOutcome_NullWhenResultNotGated()
    {
        Assert.Null(ExplorationOutcomeResolver.ResolveDoubleRollOutcome(Corpse(), 3, 3));
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveAutoOutcome_ResolvesEvenWithBonusStatTestField()
    {
        // Contrast StatTestField (gates everything, ResolveAutoOutcome returns null) - BonusStatTestField
        // is additive, the Auto wyrdstone branch must resolve immediately regardless.
        Assert.Equal(ExplorationOutcomeKind.Wyrdstone, ExplorationOutcomeResolver.ResolveAutoOutcome(ShatteredBuilding())?.Kind);
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveBonusStatTestOutcome_Pass_ReturnsItem()
    {
        Assert.Equal(ExplorationOutcomeKind.Item, ExplorationOutcomeResolver.ResolveBonusStatTestOutcome(ShatteredBuilding(), roll: 3, statValue: 8)?.Kind);
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveBonusStatTestOutcome_Fail_ReturnsNull()
    {
        Assert.Null(ExplorationOutcomeResolver.ResolveBonusStatTestOutcome(ShatteredBuilding(), roll: 9, statValue: 8));
    }

    [Fact]
    public void ExplorationOutcomeResolver_ResolveBonusStatTestOutcome_NullWhenResultHasNoBonusTest()
    {
        Assert.Null(ExplorationOutcomeResolver.ResolveBonusStatTestOutcome(Corpse(), roll: 1, statValue: 8));
    }

    // Hidden Treasure (6,2): RollsIndependently like Straggler, but NO Outcome carries a warband
    // restriction - every item on the list is checked on its own D6 against its own threshold instead.
    private static ExplorationResult HiddenTreasure() => new()
    {
        DiceCount = 6,
        Value = 2,
        RollsIndependently = true,
        Outcomes =
        [
            Outcome(ExplorationOutcomeKind.Wyrdstone, 4),
            Outcome(ExplorationOutcomeKind.Gold),
            Outcome(ExplorationOutcomeKind.Item, 5),
            Outcome(ExplorationOutcomeKind.Gold, 4)
        ]
    };

    [Fact]
    public void ExplorationOutcomeResolver_IsIndependentThresholdResult_TrueForHiddenTreasure()
    {
        Assert.True(ExplorationOutcomeResolver.IsIndependentThresholdResult(HiddenTreasure()));
    }

    [Fact]
    public void ExplorationOutcomeResolver_IsIndependentThresholdResult_FalseForWarbandConditionedShape()
    {
        // Straggler is RollsIndependently too, but its Outcomes carry warband restrictions - the OTHER
        // RollsIndependently shape (see ResolveWarbandOutcome), not this one.
        Assert.False(ExplorationOutcomeResolver.IsIndependentThresholdResult(Straggler()));
    }

    [Fact]
    public void ExplorationOutcomeResolver_IsIndependentThresholdResult_FalseForSubRollShape()
    {
        Assert.False(ExplorationOutcomeResolver.IsIndependentThresholdResult(Corpse()));
    }

    [Theory]
    [InlineData(4, 4, true)]
    [InlineData(6, 4, true)]
    [InlineData(3, 4, false)]
    public void ExplorationOutcomeResolver_MeetsIndependentThreshold_ComparesRollToThreshold(int roll, int threshold, bool expected)
    {
        Assert.Equal(expected, ExplorationOutcomeResolver.MeetsIndependentThreshold(roll, threshold));
    }

    // --- SkillEligibility -----------------------------------------------------------------------

    private static Warrior WarriorWith(List<SkillCategory> allowedCategories, params EquipmentItem[] carriedItems) =>
        new()
        {
            AllowedSkillCategories = allowedCategories,
            Equipment = carriedItems.Select(item => new WarriorEquipment { Item = item }).ToList()
        };

    [Fact]
    public void SkillEligibility_NoGrantingItem_ReturnsWarriorsOwnCategoriesOnly()
    {
        var warrior = WarriorWith([SkillCategory.Combat, SkillCategory.Strength], new EquipmentItem { Id = 1 });
        Assert.Equal([SkillCategory.Combat, SkillCategory.Strength], SkillEligibility.EffectiveAllowedCategories(warrior));
    }

    [Fact]
    public void SkillEligibility_CarriedNotebook_AddsAcademic()
    {
        var notebook = new EquipmentItem { Id = 1, GrantsSkillCategory = SkillCategory.Academic };
        var warrior = WarriorWith([SkillCategory.Combat], notebook);
        Assert.Equal([SkillCategory.Combat, SkillCategory.Academic], SkillEligibility.EffectiveAllowedCategories(warrior));
    }

    [Fact]
    public void SkillEligibility_AlreadyHasGrantedCategory_NoDuplicate()
    {
        var notebook = new EquipmentItem { Id = 1, GrantsSkillCategory = SkillCategory.Academic };
        var warrior = WarriorWith([SkillCategory.Academic], notebook);
        Assert.Equal([SkillCategory.Academic], SkillEligibility.EffectiveAllowedCategories(warrior));
    }

    [Fact]
    public void SkillEligibility_NoGrantingItem_NoExtraSkillNames()
    {
        var warrior = WarriorWith([], new EquipmentItem { Id = 1 });
        Assert.Empty(SkillEligibility.EffectiveExtraSkillOfficialIds(warrior));
    }

    [Fact]
    public void SkillEligibility_CarriedSymbol_GrantsSpecificSkillName()
    {
        var symbol = new EquipmentItem { Id = 1, GrantsSpecificSkillOfficialId = "Haggle" };
        var warrior = WarriorWith([SkillCategory.Combat], symbol);
        Assert.Equal(["Haggle"], SkillEligibility.EffectiveExtraSkillOfficialIds(warrior));
    }

    // --- RareItemSearchBonus -------------------------------------------------------------------

    [Fact]
    public void RareItemSearchBonus_NoGrantingItem_IsZero()
    {
        var warrior = WarriorWith([], new EquipmentItem { Id = 1 });
        Assert.Equal(0, RareItemSearchBonus.EffectiveBonus(warrior));
    }

    [Fact]
    public void RareItemSearchBonus_OneGrantingItem_ReturnsItsBonus()
    {
        var ruby = new EquipmentItem { Id = 1, GrantsRareItemSearchBonus = 1 };
        var warrior = WarriorWith([], new EquipmentItem { Id = 2 }, ruby);
        Assert.Equal(1, RareItemSearchBonus.EffectiveBonus(warrior));
    }

    [Fact]
    public void RareItemSearchBonus_MultipleGrantingItems_Sums()
    {
        var ruby = new EquipmentItem { Id = 1, GrantsRareItemSearchBonus = 1 };
        var necklace = new EquipmentItem { Id = 2, GrantsRareItemSearchBonus = 1 };
        var warrior = WarriorWith([], ruby, necklace);
        Assert.Equal(2, RareItemSearchBonus.EffectiveBonus(warrior));
    }

    /// <summary>Un bonus aberrant (fichier ou QR reçu) est ignoré au lieu de faire déborder la somme.</summary>
    [Fact]
    public void RareItemSearchBonus_AberrantValues_AreIgnored()
    {
        EquipmentItem Gem(int bonus) => new() { GrantsRareItemSearchBonus = bonus };
        Assert.Equal(1, RareItemSearchBonus.EffectiveBonus(WarriorWith([], Gem(int.MaxValue), Gem(int.MaxValue), Gem(1))));
        Assert.Equal(1, RareItemSearchBonus.EffectiveBonus(WarriorWith([], Gem(int.MinValue), Gem(int.MinValue), Gem(1))));
        Assert.Equal(100, RareItemSearchBonus.EffectiveBonus(WarriorWith([], Gem(100), Gem(101))));
        Assert.Equal(-100, RareItemSearchBonus.EffectiveBonus(WarriorWith([], Gem(-100), Gem(-101))));
    }

    // --- ExplorationDiceBonus --------------------------------------------------------------------

    [Fact]
    public void ExplorationDiceBonus_NoGrantingItem_IsZero()
    {
        var warrior = WarriorWith([], new EquipmentItem { Id = 1 });
        Assert.Equal(0, ExplorationDiceBonus.EffectiveBonusDice([warrior]));
    }

    [Fact]
    public void ExplorationDiceBonus_CarriedEyeOfNumas_ReturnsItsBonus()
    {
        var eye = new EquipmentItem { Id = 1, GrantsBonusExplorationDice = 1 };
        var warrior = WarriorWith([], eye);
        Assert.Equal(1, ExplorationDiceBonus.EffectiveBonusDice([warrior]));
    }

    [Fact]
    public void ExplorationDiceBonus_SumsAcrossMultipleWarriors()
    {
        var eye = new EquipmentItem { Id = 1, GrantsBonusExplorationDice = 1 };
        var bearer = WarriorWith([], eye);
        var other = WarriorWith([], new EquipmentItem { Id = 2 });
        Assert.Equal(1, ExplorationDiceBonus.EffectiveBonusDice([bearer, other]));
    }

    [Fact]
    public void ExplorationDiceBonus_AberrantValues_AreIgnored()
    {
        EquipmentItem Eye(int dice) => new() { GrantsBonusExplorationDice = dice };
        Assert.Equal(1, ExplorationDiceBonus.EffectiveBonusDice(
            [WarriorWith([], Eye(int.MaxValue), Eye(1)), WarriorWith([], Eye(int.MaxValue))]));
        Assert.Equal(1, ExplorationDiceBonus.EffectiveBonusDice([WarriorWith([], Eye(int.MinValue), Eye(int.MinValue), Eye(1))]));
    }

    // --- MagicalArtefactTable ---------------------------------------------------------------------

    [Theory]
    [InlineData(1, "equipment.boots-and-rope-of-pieter")]
    [InlineData(2, "equipment.the-count-of-ventimiglia-s-misericordia")]
    [InlineData(3, "equipment.att-la-s-plate-mail")]
    [InlineData(4, "equipment.bow-of-seeking")]
    [InlineData(5, "equipment.executioner-s-hood")]
    [InlineData(6, "equipment.all-seeing-eye-of-numas")]
    public void MagicalArtefactTable_RollForItemId_MatchesRulebookTable(int roll, string expectedId)
    {
        Assert.Equal(expectedId, MagicalArtefactTable.RollForItemId(roll));
    }

    [Fact]
    public void MagicalArtefactTable_RollForItemId_OutOfRange_ReturnsNull()
    {
        Assert.Null(MagicalArtefactTable.RollForItemId(0));
        Assert.Null(MagicalArtefactTable.RollForItemId(7));
    }

    // --- WyrdstoneSaleTable ---------------------------------------------------------------------

    [Theory]
    [InlineData(1, 1, 45)]
    [InlineData(1, 16, 25)]
    [InlineData(4, 5, 80)]
    [InlineData(8, 1, 155)]
    [InlineData(8, 16, 100)]
    public void WyrdstoneSaleTable_GetNetGold_MatchesRulebookTable(int shardsSold, int warriorCount, int expectedGold)
    {
        Assert.Equal(expectedGold, WyrdstoneSaleTable.GetNetGold(shardsSold, warriorCount));
    }

    [Fact]
    public void WyrdstoneSaleTable_GetNetGold_ClampsAboveEightShards()
    {
        Assert.Equal(WyrdstoneSaleTable.GetNetGold(8, 7), WyrdstoneSaleTable.GetNetGold(20, 7));
    }

    [Fact]
    public void WyrdstoneSaleTable_GetNetGold_ZeroOrNegativeShards_ReturnsZero()
    {
        Assert.Equal(0, WyrdstoneSaleTable.GetNetGold(0, 5));
        Assert.Equal(0, WyrdstoneSaleTable.GetNetGold(-1, 5));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(6, 2)]
    [InlineData(7, 3)]
    [InlineData(9, 3)]
    [InlineData(10, 4)]
    [InlineData(12, 4)]
    [InlineData(13, 5)]
    [InlineData(15, 5)]
    [InlineData(16, 6)]
    [InlineData(30, 6)]
    public void WyrdstoneSaleTable_GetWarriorCountBucketIndex_MatchesColumns(int warriorCount, int expectedBucket)
    {
        Assert.Equal(expectedBucket, WyrdstoneSaleTable.GetWarriorCountBucketIndex(warriorCount));
    }

    // --- WyrdstoneShardsTable ---------------------------------------------------------------------

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(11, 2)]
    [InlineData(12, 3)]
    [InlineData(17, 3)]
    [InlineData(18, 4)]
    [InlineData(24, 4)]
    [InlineData(25, 5)]
    [InlineData(30, 5)]
    [InlineData(31, 6)]
    [InlineData(35, 6)]
    [InlineData(36, 7)]
    [InlineData(100, 7)]
    public void WyrdstoneShardsTable_GetShards_MatchesRulebookTable(int diceTotal, int expectedShards)
    {
        Assert.Equal(expectedShards, WyrdstoneShardsTable.GetShards(diceTotal));
    }

    // --- RatingGapAidTable ---------------------------------------------------------------------

    [Theory]
    [InlineData(0, null)]
    [InlineData(49, null)]
    [InlineData(50, 6)]
    [InlineData(99, 6)]
    [InlineData(100, 5)]
    [InlineData(149, 5)]
    [InlineData(150, 4)]
    [InlineData(199, 4)]
    [InlineData(200, 3)]
    [InlineData(500, 3)]
    public void RatingGapAidTable_GetRequiredRoll_MatchesBerthasTable(int ratingDifference, int? expectedRoll)
    {
        Assert.Equal(expectedRoll, RatingGapAidTable.GetRequiredRoll(ratingDifference));
    }

    private static Skill SkillWith(string name, params SkillEffect[] effects) =>
        new() { Id = name.GetHashCode() & 0xFFFF, Name = name, OfficialId = $"skill.test.{name}", Effects = effects.ToList() };

    private static Warrior WarriorWith(int id, params Skill[] skills) => new()
    {
        Id = id,
        Name = $"W{id}",
        IsHero = true,
        Skills = skills.Select(s => new WarriorSkill { WarriorId = id, Item = s }).ToList(),
    };

    private static readonly SkillEffect Streetwise = new() { Moment = EffectMoment.RareItemSearch, Kind = EffectKind.Modifier, Value = "+2" };

    // --- Effets de compétences (RuleEffectResolver) -------------------------------------------------------------------------

    [Fact]
    public void Resolver_ReturnsOnlyEffectsOfTheRequestedMoment()
    {
        var haggle = new SkillEffect { Moment = EffectMoment.Purchase, Kind = EffectKind.Discount, Value = "2D6", MinimumPrice = 1 };
        var warrior = WarriorWith(1, SkillWith("Streetwise", Streetwise), SkillWith("Haggle", haggle));

        var rare = RuleEffectResolver.For(EffectMoment.RareItemSearch, new EffectSubject(warrior));

        var effect = Assert.Single(rare);
        Assert.Equal("Streetwise", effect.SourceName);
        Assert.Equal(EffectSourceKind.Skill, effect.SourceKind);
        Assert.True(effect.ConditionMet);
    }

    [Fact]
    public void Resolver_KeepsAnUnmetConditionInsteadOfHidingIt()
    {
        var hunter = new SkillEffect { Moment = EffectMoment.ExplorationRoll, Kind = EffectKind.Reroll, Condition = EffectCondition.NotOutOfAction };
        var warrior = WarriorWith(1, SkillWith("Wyrdstone Hunter", hunter));

        var effect = Assert.Single(RuleEffectResolver.For(EffectMoment.ExplorationRoll, new EffectSubject(warrior, IsOutOfAction: true)));

        Assert.False(effect.ConditionMet);
    }

    [Fact]
    public void Resolver_NeverReturnsPrerequisites()
    {
        var prerequisite = new SkillEffect { Moment = EffectMoment.SkillChoice, Kind = EffectKind.Prerequisite, Condition = EffectCondition.Spellcaster };
        var warrior = WarriorWith(1, SkillWith("Sorcery", prerequisite));

        Assert.Empty(RuleEffectResolver.For(EffectMoment.SkillChoice, new EffectSubject(warrior)));
    }

    /// <summary>Les colonnes Grants* d'un objet porté apparaissent comme des effets, à côté des compétences
    /// (Rubis +1 et Débrouillard +2 sur la même recherche).</summary>
    [Fact]
    public void Resolver_PresentsCarriedEquipmentGrantsAsEffects()
    {
        var ruby = new EquipmentItem { Id = 7, Name = "Ruby", OfficialId = "equipment.ruby", GrantsRareItemSearchBonus = 1 };
        var warrior = WarriorWith(1, SkillWith("Streetwise", Streetwise));
        warrior.Equipment.Add(new WarriorEquipment { WarriorId = 1, Item = ruby });

        var effects = RuleEffectResolver.For(EffectMoment.RareItemSearch, new EffectSubject(warrior));

        Assert.Equal(2, effects.Count);
        var fromRuby = Assert.Single(effects, e => e.SourceKind == EffectSourceKind.Equipment);
        Assert.Equal("Ruby", fromRuby.SourceName);
        Assert.Equal(1, EffectValues.ParseAmount(fromRuby.Effect.Value));
        Assert.Equal(3, effects.Sum(e => EffectValues.ParseAmount(e.Effect.Value)));
    }

    [Fact]
    public void EquipmentEffects_MapsEveryGrantColumn()
    {
        var item = new EquipmentItem
        {
            GrantsRareItemSearchBonus = 1,
            GrantsBonusExplorationDice = 1,
            GrantsSkillCategory = SkillCategory.Academic,
            GrantsSpecificSkillOfficialId = "skill.academic.haggle",
            RaisesCharacteristicMax = CharacteristicField.WeaponSkill,
        };

        var effects = RuleEffectResolver.EquipmentEffects(item);

        Assert.Contains(effects, e => e is { Moment: EffectMoment.RareItemSearch, Kind: EffectKind.Modifier, Value: "+1" });
        Assert.Contains(effects, e => e is { Moment: EffectMoment.ExplorationRoll, Kind: EffectKind.ExtraDie, Value: "1", Condition: EffectCondition.NotOutOfAction });
        Assert.Contains(effects, e => e.Kind == EffectKind.Allow && e.Targets.SequenceEqual(new[] { "Academic" }));
        Assert.Contains(effects, e => e.Kind == EffectKind.Allow && e.Targets.SequenceEqual(new[] { "skill.academic.haggle" }));
        Assert.Contains(effects, e => e.Moment == EffectMoment.CharacteristicIncrease && e.Targets.SequenceEqual(new[] { "WeaponSkill" }));
        Assert.Empty(RuleEffectResolver.EquipmentEffects(new EquipmentItem()));
    }

    /// <summary>Chercheur de Ressources : valable même hors de combat, pas si le Héros est tué (FAQ).</summary>
    [Fact]
    public void Conditions_NotDead_IgnoresOutOfAction()
    {
        var notDead = new SkillEffect { Condition = EffectCondition.NotDead };
        var warrior = WarriorWith(1);

        Assert.True(RuleEffectResolver.IsConditionMet(notDead, new EffectSubject(warrior, IsOutOfAction: true)));
        Assert.False(RuleEffectResolver.IsConditionMet(notDead, new EffectSubject(warrior, IsOutOfAction: true, IsDead: true)));
    }

    [Fact]
    public void Conditions_Leader_Spellcaster_CarriesItem()
    {
        var warrior = WarriorWith(1);
        var subject = new EffectSubject(warrior, IsSpellcaster: true);

        Assert.False(RuleEffectResolver.IsConditionMet(new SkillEffect { Condition = EffectCondition.Leader }, subject));
        warrior.IsLeader = true;
        Assert.True(RuleEffectResolver.IsConditionMet(new SkillEffect { Condition = EffectCondition.Leader }, subject));
        Assert.True(RuleEffectResolver.IsConditionMet(new SkillEffect { Condition = EffectCondition.Spellcaster }, subject));

        var needsTome = new SkillEffect { Condition = EffectCondition.CarriesItem, ConditionTargets = ["equipment.tome-of-magic"] };
        Assert.False(RuleEffectResolver.IsConditionMet(needsTome, subject));
        warrior.Equipment.Add(new WarriorEquipment { Item = new EquipmentItem { OfficialId = "equipment.tome-of-magic" } });
        Assert.True(RuleEffectResolver.IsConditionMet(needsTome, subject));
    }

    // --- SkillPrerequisites -------------------------------------------------------------------------

    [Fact]
    public void Prerequisites_ReportOnlyTheUnmetOnes()
    {
        var sorcery = SkillWith("Sorcery",
            new SkillEffect { Moment = EffectMoment.SkillChoice, Kind = EffectKind.Prerequisite, Condition = EffectCondition.Spellcaster },
            new SkillEffect
            {
                Moment = EffectMoment.SkillChoice,
                Kind = EffectKind.Prerequisite,
                Condition = EffectCondition.NotInWarbandOrArchetype,
                ConditionTargets = ["warband.sisters-of-sigmar", "warrior.witch-hunters.warrior-priest"],
            });
        var warrior = WarriorWith(1);

        var notCaster = SkillPrerequisites.Unmet(sorcery, new EffectSubject(warrior, WarbandOfficialId: "warband.reiklanders"));
        Assert.Equal(EffectCondition.Spellcaster, Assert.Single(notCaster).Condition);

        var priest = SkillPrerequisites.Unmet(sorcery, new EffectSubject(warrior, IsSpellcaster: true,
            WarbandOfficialId: "warband.witch-hunters", WarriorArchetypeOfficialId: "warrior.witch-hunters.warrior-priest"));
        Assert.Equal(EffectCondition.NotInWarbandOrArchetype, Assert.Single(priest).Condition);

        Assert.Empty(SkillPrerequisites.Unmet(sorcery, new EffectSubject(warrior, IsSpellcaster: true, WarbandOfficialId: "warband.undead")));
    }

    // --- EquipmentEligibility -----------------------------------------------------------------------

    [Fact]
    public void Eligibility_ListThenSkillThenOutOfList()
    {
        var sword = new EquipmentItem { Id = 1, Category = EquipmentCategory.MeleeWeapon };
        var rapier = new EquipmentItem { Id = 2, Category = EquipmentCategory.MeleeWeapon };
        var longBow = new EquipmentItem { Id = 3, Category = EquipmentCategory.MissileWeapon };
        var rope = new EquipmentItem { Id = 4, Category = EquipmentCategory.MiscellaneousEquipment };
        var list = new HashSet<int> { 1 };
        var weaponsTraining = SkillWith("Weapons Training",
            new SkillEffect { Moment = EffectMoment.EquipmentChoice, Kind = EffectKind.Allow, Targets = ["MeleeWeapon"] });
        var ludwig = WarriorWith(1, weaponsTraining);
        var hans = WarriorWith(2);

        Assert.Equal(EquipmentAccessKind.InList, EquipmentEligibility.AccessFor(sword, ludwig, list).Kind);
        var opened = EquipmentEligibility.AccessFor(rapier, ludwig, list);
        Assert.Equal(EquipmentAccessKind.OpenedBySkill, opened.Kind);
        Assert.Equal("Weapons Training", opened.SkillName);
        Assert.Equal(EquipmentAccessKind.OutOfList, EquipmentEligibility.AccessFor(rapier, hans, list).Kind);
        Assert.Equal(EquipmentAccessKind.OutOfList, EquipmentEligibility.AccessFor(longBow, ludwig, list).Kind);
        Assert.Equal(EquipmentAccessKind.NotListScoped, EquipmentEligibility.AccessFor(rope, hans, null).Kind);
    }

    [Fact]
    public void Eligibility_ItemReservedToAnotherArchetype_IsOutOfListEvenIfListed()
    {
        var holyTome = new EquipmentItem { Id = 1, Category = EquipmentCategory.Armour, RestrictedToWarriorArchetypeIds = [99] };
        var warrior = WarriorWith(1);
        warrior.WarriorArchetypeId = 5;

        Assert.Equal(EquipmentAccessKind.OutOfList, EquipmentEligibility.AccessFor(holyTome, warrior, new HashSet<int> { 1 }).Kind);
        warrior.WarriorArchetypeId = 99;
        Assert.Equal(EquipmentAccessKind.InList, EquipmentEligibility.AccessFor(holyTome, warrior, new HashSet<int> { 1 }).Kind);
    }

    // --- OncePerPostBattleLedger --------------------------------------------------------------------

    /// <summary>Marchandage réutilisé ailleurs : déplacé, l'ancien emplacement est renvoyé pour être décoché.</summary>
    [Fact]
    public void Ledger_UsingElsewhereMovesTheEffect()
    {
        var ledger = new OncePerPostBattleLedger();

        Assert.Null(ledger.Use("haggle", "rare:1"));
        Assert.Null(ledger.Use("haggle", "rare:1"));
        Assert.Equal("rare:1", ledger.Use("haggle", "purchase:2"));
        Assert.Equal("purchase:2", ledger.UsedAt("haggle"));

        ledger.Release("haggle", "rare:1");
        Assert.Equal("purchase:2", ledger.UsedAt("haggle"));
        ledger.ReleaseLocation("purchase:2");
        Assert.Null(ledger.UsedAt("haggle"));
    }

    /// <summary>Le même objet sur deux lignes, ou une compétence reçue en double : chaque exemplaire a sa propre
    /// clé (les étapes indexent leurs lignes dessus), la même d'un appel à l'autre.</summary>
    [Fact]
    public void Resolver_SameSourceTwice_KeepsBothWithDistinctStableKeys()
    {
        var gem = new EquipmentItem { Id = 4, GrantsRareItemSearchBonus = 1 };
        var streetwise = new Skill { Id = 9, Effects = [new SkillEffect { Moment = EffectMoment.RareItemSearch, Kind = EffectKind.Modifier, Value = "+2" }] };
        var warrior = WarriorWith([], gem, gem);
        warrior.Skills.Add(new WarriorSkill { Item = streetwise });
        warrior.Skills.Add(new WarriorSkill { Item = streetwise });
        List<string> Keys() => RuleEffectResolver.For(EffectMoment.RareItemSearch, new EffectSubject(warrior)).Select(e => e.Key).ToList();

        var keys = Keys();

        Assert.Equal(4, keys.Count);
        Assert.Equal(4, keys.Distinct().Count());
        Assert.Equal(keys, Keys());
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void Resolver_AberrantItemBonus_IsNotOffered(int bonus) =>
        Assert.Empty(RuleEffectResolver.EquipmentEffects(
            new EquipmentItem { GrantsRareItemSearchBonus = bonus, GrantsBonusExplorationDice = bonus }));

    // --- EffectValues -------------------------------------------------------------------------------

    [Theory]
    [InlineData(200, 7, 1, 193)]
    [InlineData(5, 10, 1, 1)]
    [InlineData(1, 6, 1, 1)]
    [InlineData(0, 6, 1, 0)]
    [InlineData(10, 3, null, 7)]
    [InlineData(5, 10, -500, 0)] // plancher négatif reçu : jamais de prix négatif, qui créditerait de l'or
    [InlineData(5, 3, int.MinValue, 2)]
    [InlineData(5, int.MaxValue, 1, 1)]
    public void ApplyDiscount_NeverGoesBelowTheFloor(int price, int discount, int? minimum, int expected) =>
        Assert.Equal(expected, EffectValues.ApplyDiscount(price, discount, minimum));

    /// <summary>Ligne « qui peut l'équiper » du sélecteur d'achat : liste, ouverture par compétence, hors liste.</summary>
    [Fact]
    public void CarriersOf_ListsEachWarriorsAccess()
    {
        var rapier = new EquipmentItem { Id = 7, Category = EquipmentCategory.MeleeWeapon };
        var training = new Skill { Id = 1, Name = "Weapons Training", Effects = [new SkillEffect { Moment = EffectMoment.EquipmentChoice, Kind = EffectKind.Allow, Targets = ["MeleeWeapon"] }] };
        var inList = WarriorWith(1);
        var opened = WarriorWith(2, training);
        var outOfList = WarriorWith(3);

        var carriers = EquipmentEligibility.CarriersOf(rapier, [
            new EquipmentCarrier(inList, new HashSet<int> { 7 }),
            new EquipmentCarrier(opened, new HashSet<int>()),
            new EquipmentCarrier(outOfList, null)])!;

        Assert.Equal(EquipmentAccessKind.InList, carriers[0].Access.Kind);
        Assert.Equal(EquipmentAccessKind.OpenedBySkill, carriers[1].Access.Kind);
        Assert.Equal("Weapons Training", carriers[1].Access.SkillName);
        Assert.Equal(EquipmentAccessKind.OutOfList, carriers[2].Access.Kind);
        Assert.Null(EquipmentEligibility.CarriersOf(new EquipmentItem { Category = EquipmentCategory.MiscellaneousEquipment }, [new EquipmentCarrier(inList, null)]));
    }

    [Theory]
    [InlineData(1, -1, 1)]
    [InlineData(1, 1, 2)]
    [InlineData(6, 1, 6)]
    [InlineData(4, -1, 3)]
    public void AdjustDie_StaysBetweenOneAndSix(int die, int delta, int expected) =>
        Assert.Equal(expected, EffectValues.AdjustDie(die, delta));

    [Theory]
    [InlineData("2D6", 2, 12)]
    [InlineData("D6", 1, 6)]
    [InlineData("d3", 1, 3)]
    public void DiceRange_ReadsSimpleFormulas(string formula, int min, int max) =>
        Assert.Equal((min, max), EffectValues.DiceRange(formula));

    [Theory]
    [InlineData(null)]
    [InlineData("+2")]
    [InlineData("2D")]
    [InlineData("2000000000D6")]
    [InlineData("D2147483647")]
    [InlineData("99999999999D6")]
    public void DiceRange_NullWhenNotADiceFormula(string? formula) => Assert.Null(EffectValues.DiceRange(formula));

    /// <summary>L'Œil de Numas ne compte que si son porteur est resté debout (comme l'ancien ExplorationDiceBonus).</summary>
    [Fact]
    public void ExplorationExtraDie_FromItem_RequiresBearerNotOutOfAction()
    {
        var bearer = WarriorWith(1);
        bearer.Equipment.Add(new WarriorEquipment { Item = new EquipmentItem { Id = 9, Name = "Eye", GrantsBonusExplorationDice = 1 } });

        Assert.True(Assert.Single(RuleEffectResolver.For(EffectMoment.ExplorationRoll, new EffectSubject(bearer))).ConditionMet);
        Assert.False(Assert.Single(RuleEffectResolver.For(EffectMoment.ExplorationRoll, new EffectSubject(bearer, IsOutOfAction: true))).ConditionMet);
    }

    [Theory]
    [InlineData("+2", 2)]
    [InlineData("-1", -1)]
    [InlineData("3", 3)]
    [InlineData(null, 0)]
    [InlineData("2D6", 0)]
    [InlineData("+100", 100)]
    [InlineData("-100", -100)]
    [InlineData("101", 0)]
    [InlineData("-2147483648", 0)]
    [InlineData("99999999999", 0)]
    public void ParseAmount(string? value, int expected) => Assert.Equal(expected, EffectValues.ParseAmount(value));

    [Theory]
    [InlineData(null, 1)]
    [InlineData("2", 2)]
    [InlineData("-5", 0)] // un nombre de dés n'est jamais négatif
    [InlineData("2000000000", 0)]
    public void ParseCount(string? value, int expected) => Assert.Equal(expected, EffectValues.ParseCount(value));

    // --- Sérialisation ------------------------------------------------------------------------------

    [Fact]
    public void Json_RoundTripsAndStaysEmptyForNoEffect()
    {
        var effects = new List<SkillEffect>
        {
            new() { Moment = EffectMoment.Purchase, Kind = EffectKind.Discount, Value = "2D6", MinimumPrice = 1, Frequency = EffectFrequency.OncePerPostBattle },
        };

        var json = SkillEffectJson.Serialize(effects);
        Assert.Contains("\"Purchase\"", json);
        var back = Assert.Single(SkillEffectJson.Deserialize(json));
        Assert.Equal(EffectKind.Discount, back.Kind);
        Assert.Equal(1, back.MinimumPrice);
        Assert.Equal(EffectFrequency.OncePerPostBattle, back.Frequency);
        Assert.Equal(json, SkillEffectJson.Serialize(SkillEffectJson.Deserialize(json)));

        Assert.Null(SkillEffectJson.Serialize([]));
        Assert.Empty(SkillEffectJson.Deserialize(null));
        Assert.Empty(SkillEffectJson.Deserialize("not json"));
    }

    /// <summary>JSON reçu (fichier ou QR) valide mais troué : illisible, plutôt qu'une NullReferenceException plus loin.</summary>
    [Theory]
    [InlineData("""[{"targets":null}]""")]
    [InlineData("""[{"conditionTargets":null}]""")]
    [InlineData("[null]")]
    public void SkillEffectJson_NullParts_GiveNoEffect(string json) => Assert.Empty(SkillEffectJson.Deserialize(json));

    [Theory]
    [InlineData("""{"statModifiers":null}""")]
    [InlineData("""{"afterBattle":null}""")]
    public void SingleUseJson_NullLists_AreUnreadable(string json) => Assert.Null(SingleUseJson.Deserialize(json));

    [Fact]
    public void SingleUseJson_NullLines_AreDropped()
    {
        var profile = SingleUseJson.Deserialize("""{"statModifiers":[null,{"field":"Strength","value":1}],"afterBattle":[null]}""")!;
        Assert.Equal(1, Assert.Single(profile.StatModifiers).Value);
        Assert.Empty(profile.AfterBattle);
    }

    [Theory]
    [InlineData(-500, 0)]
    [InlineData(1, 1)]
    [InlineData(null, null)]
    public void PriceFloor_IsNeverNegative(int? minimum, int? expected) =>
        Assert.Equal(expected, EffectValues.PriceFloor(minimum));

    // --- Effets : prise en charge affichée dans le Codex (EffectHandling) ---------------------------------------------------

    [Theory]
    [InlineData(EffectMoment.Purchase, EffectKind.Discount, EffectHandlingKind.Applied)]
    [InlineData(EffectMoment.EquipmentChoice, EffectKind.Allow, EffectHandlingKind.Applied)]
    [InlineData(EffectMoment.SkillChoice, EffectKind.Prerequisite, EffectHandlingKind.Info)]
    [InlineData(EffectMoment.RareItemSearch, EffectKind.Reminder, EffectHandlingKind.Reminder)]
    [InlineData(EffectMoment.InGame, EffectKind.Modifier, EffectHandlingKind.Reminder)]
    public void EffectHandling_Classify(EffectMoment moment, EffectKind kind, EffectHandlingKind expected)
    {
        Assert.Equal(expected, EffectHandling.Classify(new SkillEffect { Moment = moment, Kind = kind }));
    }

    [Fact]
    public void EffectHandling_ClearUnusedFields_KeepsOnlyFieldsTheKindReads()
    {
        var effect = new SkillEffect
        {
            Moment = EffectMoment.SkillChoice,
            Kind = EffectKind.Prerequisite,
            Value = "2D6",
            MinimumPrice = 1,
            Targets = ["MeleeWeapon"],
            Condition = EffectCondition.Leader,
            ConditionTargets = ["equipment.tome-of-magic"],
            Note = "  ",
        };

        EffectHandling.ClearUnusedFields(effect);

        Assert.Null(effect.Value);
        Assert.Null(effect.MinimumPrice);
        Assert.Empty(effect.Targets);
        Assert.Empty(effect.ConditionTargets);
        Assert.Null(effect.Note);
        Assert.Equal(EffectCondition.Leader, effect.Condition);
    }

    [Fact]
    public void EffectHandling_ClearUnusedFields_KeepsDiscountFields()
    {
        var haggle = new SkillEffect
        {
            Moment = EffectMoment.Purchase,
            Kind = EffectKind.Discount,
            Value = "2D6",
            MinimumPrice = 1,
            Condition = EffectCondition.CarriesItem,
            ConditionTargets = ["equipment.x"]
        };

        EffectHandling.ClearUnusedFields(haggle);

        Assert.Equal("2D6", haggle.Value);
        Assert.Equal(1, haggle.MinimumPrice);
        Assert.Equal(["equipment.x"], haggle.ConditionTargets);
    }
    [Theory]
    [InlineData(EffectKind.Reroll, null, 0, "1")]
    [InlineData(EffectKind.Reroll, "2D6", 0, "1")]
    [InlineData(EffectKind.ExtraDie, "1", 1, "2")]
    [InlineData(EffectKind.AdjustDie, "1", -1, "1")]
    [InlineData(EffectKind.ExtraDie, "6", 1, "6")]
    [InlineData(EffectKind.Modifier, null, 0, "+1")]
    [InlineData(EffectKind.Modifier, "+2", 1, "+3")]
    [InlineData(EffectKind.Modifier, "0", -1, "-1")]
    [InlineData(EffectKind.Modifier, "-6", -1, "-6")]
    public void EffectHandling_StepNumericValue_StaysInRange(EffectKind kind, string? value, int delta, string expected)
    {
        Assert.Equal(expected, EffectHandling.StepNumericValue(kind, value, delta));
    }

    // --- Outsider (table « Underdogs » du livre, multijoueur du Town Cryer 5) ---

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(0, 0)]
    [InlineData(50, 0)]
    [InlineData(51, 1)]
    [InlineData(75, 1)]
    [InlineData(76, 2)]
    [InlineData(100, 2)]
    [InlineData(101, 3)]
    [InlineData(150, 3)]
    [InlineData(151, 4)]
    [InlineData(300, 4)]
    [InlineData(301, 5)]
    [InlineData(900, 5)]
    public void UnderdogExperience_BonusForGap_FollowsTheBookChart(int gap, int expected)
    {
        Assert.Equal(expected, UnderdogExperience.BonusForGap(gap));
    }

    [Fact]
    public void UnderdogExperience_TwoPlayers_ComparesWithTheOpponent()
    {
        Assert.Equal(2, UnderdogExperience.BonusFor(142, new[] { 231 }));
        Assert.Equal(0, UnderdogExperience.BonusFor(231, new[] { 142 }));
    }

    [Fact]
    public void UnderdogExperience_Multiplayer_ComparesLowestWithNextHighest()
    {
        // Exemple du Town Cryer 5 : Mercenaires 123, Skavens 176, Chasseurs de Sorcières 195 → écart 53 avec 176, +1.
        Assert.Equal(53, UnderdogExperience.GapFor(123, new[] { 176, 195 }));
        Assert.Equal(1, UnderdogExperience.BonusFor(123, new[] { 176, 195 }));
        // Les Skavens ne sont pas la bande la plus faible : aucun bonus, même face aux Chasseurs plus forts.
        Assert.Null(UnderdogExperience.GapFor(176, new[] { 123, 195 }));
        Assert.Equal(0, UnderdogExperience.BonusFor(176, new[] { 123, 195 }));
    }

    [Fact]
    public void UnderdogExperience_NoOpponentOrEqualRating_GivesNothing()
    {
        Assert.Equal(0, UnderdogExperience.BonusFor(150, Array.Empty<int>()));
        Assert.Null(UnderdogExperience.GapFor(150, new[] { 150 }));
    }

    // --- Pré-remplissage de l'Expérience ---

    [Fact]
    public void ExperiencePrefill_WinningLeaderSurvivorAndUnderdog_AddsUp()
    {
        var prefill = ExperiencePrefill.For(gainsExperience: true, survived: true, wasLeaderDuringBattle: true, victory: true, underdogBonus: 2);
        Assert.Equal(new ExperiencePrefill(1, 1, 2), prefill);
        Assert.Equal(4, prefill.Total);
    }

    [Fact]
    public void ExperiencePrefill_LeaderOnlyGetsTheBonusOnVictory()
    {
        Assert.Equal(1, ExperiencePrefill.For(true, true, wasLeaderDuringBattle: true, victory: false, underdogBonus: 0).Total);
        Assert.Equal(1, ExperiencePrefill.For(true, true, wasLeaderDuringBattle: false, victory: true, underdogBonus: 0).Total);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ExperiencePrefill_DeadOrNeverGainsExperience_GetsNothing(bool gainsExperience, bool survived)
    {
        Assert.Equal(0, ExperiencePrefill.For(gainsExperience, survived, true, true, 3).Total);
    }

    [Fact]
    public void ExperiencePrefill_AddsEnemiesOutOfAction_UnlessTheHeroDied()
    {
        var prefill = ExperiencePrefill.For(true, survived: true, wasLeaderDuringBattle: true, victory: true, underdogBonus: 0, enemiesOutOfAction: 2);
        Assert.Equal(new ExperiencePrefill(1, 1, 0, 2), prefill);
        Assert.Equal(4, prefill.Total);
        Assert.Equal(0, ExperiencePrefill.For(true, survived: false, false, true, 0, enemiesOutOfAction: 2).Total);
    }

    public static TheoryData<bool, Warrior, int> EnemiesOutOfActionCases => new()
    {
        { true, new Warrior { IsHero = true, EnemiesOutOfAction = 2 }, 2 },
        { false, new Warrior { IsHero = true, EnemiesOutOfAction = 2 }, 0 },
        { true, new Warrior { IsHero = false, EnemiesOutOfAction = 2 }, 0 },
        { true, new Warrior { IsHero = true, DramatisPersonaId = 4, GainsExperience = false, EnemiesOutOfAction = 2 }, 0 },
        { true, new Warrior { IsHero = true, Status = WarriorStatus.Sick, EnemiesOutOfAction = 2 }, 0 },
        { true, new Warrior { IsHero = true, Status = WarriorStatus.Dead, EnemiesOutOfAction = 2 }, 0 },
    };

    /// <summary>Compteur : Héros présent à la partie en cours et qui gagne de l'XP, personne d'autre.</summary>
    [Theory]
    [MemberData(nameof(EnemiesOutOfActionCases))]
    public void EnemiesOutOfAction_OnlyForAHeroFightingTheCurrentGame(bool gameInProgress, Warrior warrior, int counted)
    {
        Assert.Equal(counted > 0, EnemiesOutOfActionRules.HasCounter(gameInProgress, warrior));
        Assert.Equal(counted, EnemiesOutOfActionRules.CountFor(gameInProgress, warrior));
    }

    // --- Succession du chef (livre p. 117 + errata) ---

    [Fact]
    public void LeaderSuccession_HighestLeadershipThenExperience_IsProposed()
    {
        var proposal = LeaderSuccessionRules.Propose(new[]
        {
            new SuccessionCandidate(1, Leadership: 6, Experience: 30),
            new SuccessionCandidate(2, Leadership: 7, Experience: 9),
            new SuccessionCandidate(3, Leadership: 7, Experience: 14)
        }, requiresDesignatedSuccessor: false);

        Assert.Equal(SuccessionKind.ByLeadership, proposal.Kind);
        Assert.Equal(3, proposal.ProposedWarriorId);
    }

    [Fact]
    public void LeaderSuccession_TieOnLeadershipAndExperience_AsksForADie()
    {
        var proposal = LeaderSuccessionRules.Propose(new[]
        {
            new SuccessionCandidate(1, 7, 14),
            new SuccessionCandidate(2, 7, 14),
            new SuccessionCandidate(3, 6, 3)
        }, requiresDesignatedSuccessor: false);

        Assert.Equal(SuccessionKind.Tie, proposal.Kind);
        Assert.Null(proposal.ProposedWarriorId);
        Assert.Equal(new[] { 1, 2 }, proposal.TiedWarriorIds);
    }

    [Fact]
    public void LeaderSuccession_ResolveTie_HighestRollWinsOrRerolls()
    {
        Assert.Equal(2, LeaderSuccessionRules.ResolveTie(new Dictionary<int, int> { [1] = 3, [2] = 5 }));
        Assert.Null(LeaderSuccessionRules.ResolveTie(new Dictionary<int, int> { [1] = 4, [2] = 4 }));
    }

    [Fact]
    public void LeaderSuccession_DesignatedSuccessor_WinsOverBetterHeroes()
    {
        var proposal = LeaderSuccessionRules.Propose(new[]
        {
            new SuccessionCandidate(1, 7, 15),
            new SuccessionCandidate(2, 7, 11, IsDesignatedSuccessor: true)
        }, requiresDesignatedSuccessor: true);

        Assert.Equal(SuccessionKind.DesignatedSuccessor, proposal.Kind);
        Assert.Equal(2, proposal.ProposedWarriorId);
    }

    [Fact]
    public void LeaderSuccession_DesignatedSuccessorMissing_WarbandCollapses()
    {
        var proposal = LeaderSuccessionRules.Propose(new[] { new SuccessionCandidate(1, 7, 15) }, requiresDesignatedSuccessor: true);

        Assert.Equal(SuccessionKind.NoDesignatedSuccessor, proposal.Kind);
        Assert.Null(proposal.ProposedWarriorId);
    }

    [Fact]
    public void LeaderSuccession_NoHeroLeft_HasNoProposal()
    {
        var proposal = LeaderSuccessionRules.Propose(Array.Empty<SuccessionCandidate>(), requiresDesignatedSuccessor: false);

        Assert.Equal(SuccessionKind.NoCandidate, proposal.Kind);
        Assert.Null(proposal.ProposedWarriorId);
    }

    [Fact]
    public void LeaderSuccession_IsEligible_OnlyLivingHeroesOfTheWarband()
    {
        Assert.True(LeaderSuccessionRules.IsEligible(new Warrior { IsHero = true }));
        Assert.False(LeaderSuccessionRules.IsEligible(new Warrior { IsHero = false }));
        Assert.False(LeaderSuccessionRules.IsEligible(new Warrior { IsHero = true, Status = WarriorStatus.Dead }));
        Assert.False(LeaderSuccessionRules.IsEligible(new Warrior { IsHero = true, HiredSwordId = 4 }));
        Assert.False(LeaderSuccessionRules.IsEligible(new Warrior { IsHero = true, DramatisPersonaId = 2 }));
        // Malade : rate la prochaine partie, mais reste un Héros de la bande.
        Assert.True(LeaderSuccessionRules.IsEligible(new Warrior { IsHero = true, Status = WarriorStatus.Sick }));
    }

    [Theory]
    [InlineData(false, false, false, LeaderRecruitmentNotice.None)]
    [InlineData(true, false, false, LeaderRecruitmentNotice.NewLeaderNotAllowed)]
    [InlineData(true, false, true, LeaderRecruitmentNotice.NewLeaderNotAllowed)]
    [InlineData(true, true, true, LeaderRecruitmentNotice.RehireOnlyAfterNextGame)]
    [InlineData(true, true, false, LeaderRecruitmentNotice.ReplacesActingLeader)]
    public void LeaderSuccession_RecruitmentNotice(bool isLeader, bool rehireable, bool diedThisGame, LeaderRecruitmentNotice expected)
    {
        Assert.Equal(expected, LeaderSuccessionRules.RecruitmentNotice(isLeader, rehireable, diedThisGame));
    }

    // --- Succession : règles sorties du wizard (1.6) ---

    [Theory]
    [InlineData(true, false, true, true, true)]    // le chef vient de mourir
    [InlineData(true, false, false, false, true)]  // la bande avait déjà continué sans chef
    [InlineData(true, true, false, true, false)]   // le chef a survécu
    [InlineData(false, false, true, true, false)]  // bande sans type Chef (custom)
    [InlineData(true, false, false, true, false)]  // incohérent : chef ni vivant ni mort cette partie (Malade) - rien
    public void LeaderSuccession_NeedsSuccession(bool hasLeaderType, bool survivingLeader, bool diedThisGame, bool rosterHadLeader, bool expected)
    {
        Assert.Equal(expected, LeaderSuccessionRules.NeedsSuccession(hasLeaderType, survivingLeader, diedThisGame, rosterHadLeader));
    }

    [Fact]
    public void LeaderSuccession_ProposedAfterTieRolls_WaitsForEveryTiedHero()
    {
        var tie = new SuccessionProposal(SuccessionKind.Tie, null, new[] { 0, 1 });

        Assert.Null(LeaderSuccessionRules.ProposedAfterTieRolls(tie, new Dictionary<int, int?> { [0] = 5 }));
        Assert.Null(LeaderSuccessionRules.ProposedAfterTieRolls(tie, new Dictionary<int, int?> { [0] = 5, [1] = null }));
        Assert.Null(LeaderSuccessionRules.ProposedAfterTieRolls(tie, new Dictionary<int, int?> { [0] = 4, [1] = 4 }));
        Assert.Equal(1, LeaderSuccessionRules.ProposedAfterTieRolls(tie, new Dictionary<int, int?> { [0] = 2, [1] = 6, [2] = 6 }));
    }

    [Fact]
    public void LeaderSuccession_ProposedAfterTieRolls_KeepsAProposalWithoutTie()
    {
        var proposal = new SuccessionProposal(SuccessionKind.ByLeadership, 3, Array.Empty<int>());
        var collapse = new SuccessionProposal(SuccessionKind.NoDesignatedSuccessor, null, Array.Empty<int>());

        Assert.Equal(3, LeaderSuccessionRules.ProposedAfterTieRolls(proposal, new Dictionary<int, int?>()));
        Assert.Null(LeaderSuccessionRules.ProposedAfterTieRolls(collapse, new Dictionary<int, int?>()));
    }

    [Theory]
    [InlineData(true, true, false, false, true)]
    [InlineData(false, true, false, false, false)]  // la bande n'apprend pas la magie (Mercenaires)
    [InlineData(true, false, false, false, false)]  // pas d'école de magie à apprendre
    [InlineData(true, true, true, false, false)]    // déjà lanceur de sorts (Augure)
    [InlineData(true, true, false, true, false)]    // a déjà appris la magie d'une succession précédente
    public void LeaderSuccession_SuccessorLearnsMagic(bool setting, bool hasSchools, bool isCaster, bool alreadyLearned, bool expected)
    {
        Assert.Equal(expected, LeaderSuccessionRules.SuccessorLearnsMagic(setting, hasSchools, isCaster, alreadyLearned));
    }

    [Fact]
    public void LeaderSuccession_RehiredLeaderToKeep_IsTheNewestOfALeaderType()
    {
        var leaderTypes = new HashSet<int> { 1 };
        var necromancer = new Warrior { Id = 5, IsLeader = true, WarriorArchetypeId = 2 };
        var oldVampire = new Warrior { Id = 3, IsLeader = true, WarriorArchetypeId = 1, Status = WarriorStatus.Dead };
        var newVampire = new Warrior { Id = 9, IsLeader = true, WarriorArchetypeId = 1 };

        Assert.Same(newVampire, LeaderSuccessionRules.RehiredLeaderToKeep(new[] { necromancer, oldVampire, newVampire }, leaderTypes));
        // Deux chefs vivants d'un type Chef (correction manuelle, ancien rachat) : le plus récent l'emporte, quel que soit l'ordre.
        var olderLivingVampire = new Warrior { Id = 4, IsLeader = true, WarriorArchetypeId = 1 };
        Assert.Same(newVampire, LeaderSuccessionRules.RehiredLeaderToKeep(new[] { newVampire, necromancer, olderLivingVampire }, leaderTypes));
        // Un seul chef vivant : rien à faire.
        Assert.Null(LeaderSuccessionRules.RehiredLeaderToKeep(new[] { necromancer, oldVampire }, leaderTypes));
        // Deux chefs vivants, aucun d'un type Chef : rien à trancher ici.
        Assert.Null(LeaderSuccessionRules.RehiredLeaderToKeep(new[] { necromancer, new Warrior { Id = 6, IsLeader = true, WarriorArchetypeId = 2 } }, leaderTypes));
        // Un chef retraité ne compte pas.
        Assert.Null(LeaderSuccessionRules.RehiredLeaderToKeep(new[] { necromancer, new Warrior { Id = 9, IsLeader = true, WarriorArchetypeId = 1, Status = WarriorStatus.Retired } }, leaderTypes));
    }

    [Fact]
    public void WarbandRating_Total_SumsWarriorsButNotHostileOnes()
    {
        var warriors = new[]
        {
            new Warrior { Experience = 20, HeadCount = 1 },                              // 25
            new Warrior { Experience = 2, HeadCount = 3 },                               // 21
            new Warrior { Experience = 3, HeadCount = 1, IsLargeCreature = true },       // 23
            new Warrior { Experience = 0, HeadCount = 1, DramatisPersonaRatingBonus = 50, IsHostileThisBattle = true }
        };

        Assert.Equal(69, WarbandRatingRules.Total(warriors));
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("", "3", true)]
    [InlineData("3", "3", true)]
    [InlineData("5", "3", false)]
    [InlineData("3", null, false)]
    public void ExperiencePrefill_IsUntouched_NeverOverwritesThePlayer(string? current, string? lastApplied, bool expected)
    {
        Assert.Equal(expected, ExperiencePrefill.IsUntouched(current, lastApplied));
    }

    // --- Sorts en double et Grimoire (1.6) ---

    [Fact]
    public void SpellRules_Learn_DuplicateLowersDifficulty()
    {
        Assert.Equal(SpellLearningOutcome.NewSpell, SpellRules.Learn(new[] { 1, 2 }, 3));
        Assert.Equal(SpellLearningOutcome.DifficultyReduced, SpellRules.Learn(new[] { 1, 2 }, 2));
        Assert.Equal(SpellLearningOutcome.NewSpell, SpellRules.Learn(Array.Empty<int>(), 2));
    }

    [Theory]
    [InlineData(8, 0, 8)]
    [InlineData(8, 1, 7)]
    [InlineData(8, 2, 6)]
    [InlineData(3, 4, 2)]
    [InlineData(5, -1, 5)]
    public void SpellRules_EffectiveDifficulty_NeverBelowTwo(int difficulty, int reduction, int expected)
    {
        Assert.Equal(expected, SpellRules.EffectiveDifficulty(difficulty, reduction));
    }

    [Fact]
    public void SpellRules_EffectiveDifficulty_NoDifficulty_StaysNull()
    {
        Assert.Null(SpellRules.EffectiveDifficulty(null, 2));
    }

    [Fact]
    public void TomeOfMagic_Users_WizardFirst()
    {
        var wizard = new Warrior { Id = 1, Name = "Hieronymus" };
        var scholar = new Warrior { Id = 2, Name = "Hans" };
        var (kind, users) = TomeOfMagicRules.Users(new[]
        {
            new TomeCandidate(scholar, IsSpellcaster: false, HasArcaneLore: true),
            new TomeCandidate(wizard, IsSpellcaster: true, HasArcaneLore: false)
        });

        Assert.Equal(TomeUseKind.ExtraSpell, kind);
        Assert.Equal(new[] { wizard }, users);
    }

    [Fact]
    public void TomeOfMagic_Users_DramatisPersonaNeverUsesIt()
    {
        var bertha = new Warrior { Id = 1, Name = "Bertha", DramatisPersonaId = 7 };
        var (kind, users) = TomeOfMagicRules.Users(new[] { new TomeCandidate(bertha, IsSpellcaster: true, HasArcaneLore: false) });

        Assert.Equal(TomeUseKind.Nobody, kind);
        Assert.Empty(users);
    }

    [Fact]
    public void TomeOfMagic_Users_ArcaneLoreWithoutWizard()
    {
        var scholar = new Warrior { Id = 2 };
        var (kind, users) = TomeOfMagicRules.Users(new[]
        {
            new TomeCandidate(new Warrior { Id = 1 }, false, false),
            new TomeCandidate(scholar, false, true)
        });

        Assert.Equal(TomeUseKind.LearnLesserMagic, kind);
        Assert.Equal(new[] { scholar }, users);
    }

    [Fact]
    public void TomeOfMagic_Users_NobodyCanUseIt()
    {
        var (kind, users) = TomeOfMagicRules.Users(new[] { new TomeCandidate(new Warrior(), false, false) });

        Assert.Equal(TomeUseKind.Nobody, kind);
        Assert.Empty(users);
    }

    [Fact]
    public void TomeOfMagic_AcquiredCount_CountsOnlyTomes()
    {
        Assert.Equal(2, TomeOfMagicRules.AcquiredCount(new (string?, int)[]
        {
            ("equipment.tome-of-magic", 1), ("equipment.axe", 3), (null, 1), ("equipment.tome-of-magic", 1), ("equipment.tome-of-magic", -1)
        }));
        Assert.Equal(0, TomeOfMagicRules.AcquiredCount(Array.Empty<(string?, int)>()));
    }

    [Fact]
    public void TomeOfMagic_IsSpentTome_OnlyForTheTome()
    {
        Assert.True(TomeOfMagicRules.IsSpentTome("equipment.tome-of-magic"));
        Assert.False(TomeOfMagicRules.IsSpentTome("equipment.lucky-charm"));
        Assert.False(TomeOfMagicRules.IsSpentTome(null));
    }

    private static EquipmentItem SingleUseItem(SingleUseTiming? timing, EquipmentCategory category = EquipmentCategory.DrugsAndPoisons) =>
        new() { Category = category, SingleUse = timing is { } t ? new SingleUseProfile { Timing = t } : null };

    [Fact]
    public void SingleUse_TimingDecidesWhereItIsOffered()
    {
        Assert.False(SingleUseRules.IsSingleUse(SingleUseItem(null)));
        Assert.True(SingleUseRules.IsSingleUse(SingleUseItem(SingleUseTiming.DuringBattle)));

        Assert.True(SingleUseRules.IsOfferedBeforeBattle(SingleUseItem(SingleUseTiming.BeforeBattle)));
        Assert.True(SingleUseRules.IsOfferedBeforeBattle(SingleUseItem(SingleUseTiming.LastsOneGame)));
        Assert.False(SingleUseRules.IsOfferedBeforeBattle(SingleUseItem(SingleUseTiming.DuringBattle)));
        Assert.False(SingleUseRules.IsOfferedBeforeBattle(SingleUseItem(null)));

        Assert.True(SingleUseRules.IsPreChecked(SingleUseItem(SingleUseTiming.LastsOneGame)));
        Assert.False(SingleUseRules.IsPreChecked(SingleUseItem(SingleUseTiming.BeforeBattle)));

        Assert.True(SingleUseRules.IsAskedAfterBattle(SingleUseItem(SingleUseTiming.DuringBattle)));
        Assert.False(SingleUseRules.IsAskedAfterBattle(SingleUseItem(SingleUseTiming.LastsOneGame)));
    }

    [Theory]
    [InlineData(EquipmentCategory.MeleeWeapon, true)]
    [InlineData(EquipmentCategory.MissileWeapon, true)]
    [InlineData(EquipmentCategory.BlackPowderWeapon, false)]
    [InlineData(EquipmentCategory.Armour, false)]
    public void SingleUse_PoisonNeverOnBlackpowder(EquipmentCategory category, bool expected)
    {
        Assert.Equal(expected, SingleUseRules.IsPoisonable(new EquipmentItem { Category = category }));
    }

    private static SingleUseProfile CrimsonShade() => new()
    {
        Timing = SingleUseTiming.BeforeBattle,
        StatModifiers =
        {
            new GameStatModifier { Field = CharacteristicField.Initiative, DiceSides = 3 },
            new GameStatModifier { Field = CharacteristicField.Movement, Value = 1 },
            new GameStatModifier { Field = CharacteristicField.Strength, Value = 1 },
            new GameStatModifier { Field = CharacteristicField.Attacks, Value = 0 },
        },
        AfterBattleDiceCount = 2,
        AfterBattleDiceSides = 6,
        AfterBattle =
        {
            new AfterBattleOutcome { Min = 2, Max = 3, Kind = AfterBattleOutcomeKind.Addiction },
            new AfterBattleOutcome { Min = 12, Max = 12, Kind = AfterBattleOutcomeKind.CharacteristicChange, Field = CharacteristicField.Initiative, Delta = 1 },
        },
    };

    [Fact]
    public void SingleUse_RollsDiceForTheGame_AndDropsZeroBonuses()
    {
        var sides = new List<int>();
        var mods = SingleUseRules.RollStatModifiers(CrimsonShade(), s => { sides.Add(s); return 2; });

        Assert.Equal(new[] { 3 }, sides);
        Assert.Equal(new[]
        {
            new RolledStatModifier(CharacteristicField.Initiative, 2),
            new RolledStatModifier(CharacteristicField.Movement, 1),
            new RolledStatModifier(CharacteristicField.Strength, 1),
        }, mods);
        Assert.Equal(6, SingleUseRules.GameValue(4, CharacteristicField.Initiative, mods));
        Assert.Equal(3, SingleUseRules.GameValue(3, CharacteristicField.Toughness, mods));
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(2, AfterBattleOutcomeKind.Addiction)]
    [InlineData(3, AfterBattleOutcomeKind.Addiction)]
    [InlineData(4, null)]
    [InlineData(11, null)]
    [InlineData(12, AfterBattleOutcomeKind.CharacteristicChange)]
    public void SingleUse_AfterBattleTable(int total, AfterBattleOutcomeKind? expected)
    {
        Assert.Equal(expected, SingleUseRules.ResolveAfterBattle(CrimsonShade(), total)?.Kind);
    }

    [Fact]
    public void SingleUse_AfterBattleDice_OnlyWithATable()
    {
        Assert.Equal((2, 6), SingleUseRules.AfterBattleDice(CrimsonShade()));
        Assert.Null(SingleUseRules.AfterBattleDice(new SingleUseProfile { AfterBattleDiceCount = 2, AfterBattleDiceSides = 6 }));
        var noDice = CrimsonShade();
        noDice.AfterBattleDiceCount = null;
        Assert.Null(SingleUseRules.AfterBattleDice(noDice));
        noDice = CrimsonShade();
        noDice.AfterBattleDiceSides = 0;
        Assert.Null(SingleUseRules.AfterBattleDice(noDice));
        noDice = CrimsonShade();
        noDice.AfterBattleDiceCount = 0;
        Assert.Null(SingleUseRules.AfterBattleDice(noDice));
    }

    /// <summary>Des dés démesurés (fichier ou QR reçu) sont refusés comme une table illisible : le bouton dé
    /// bouclerait deux milliards de fois, ou Random.Next lèverait.</summary>
    [Theory]
    [InlineData(100, 100, true)]
    [InlineData(101, 6, false)]
    [InlineData(2, 101, false)]
    [InlineData(int.MaxValue, 6, false)]
    [InlineData(2, int.MaxValue, false)]
    public void SingleUse_AfterBattleDice_RefusesAberrantDice(int count, int sides, bool accepted)
    {
        var profile = CrimsonShade();
        profile.AfterBattleDiceCount = count;
        profile.AfterBattleDiceSides = sides;
        Assert.Equal(accepted ? (count, sides) : null, SingleUseRules.AfterBattleDice(profile));
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    [InlineData(int.MaxValue, false)]
    [InlineData(-3, false)]
    public void SingleUse_AberrantBonusDie_IsNotRolled(int sides, bool rolled)
    {
        var asked = new List<int>();
        var profile = new SingleUseProfile { StatModifiers = { new GameStatModifier { Field = CharacteristicField.Strength, Value = 1, DiceSides = sides } } };

        var modifiers = SingleUseRules.RollStatModifiers(profile, s => { asked.Add(s); return 2; });

        Assert.Equal(rolled ? [sides] : [], asked);
        Assert.Equal([new RolledStatModifier(CharacteristicField.Strength, rolled ? 3 : 1)], modifiers);
    }

    [Fact]
    public void SingleUse_AberrantFixedBonus_IsIgnored() =>
        Assert.Empty(SingleUseRules.RollStatModifiers(
            new SingleUseProfile { StatModifiers = { new GameStatModifier { Field = CharacteristicField.Strength, Value = int.MaxValue } } }, _ => 1));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(-1, -1)]
    [InlineData(2_000_000_000, null)]
    [InlineData(0, null)]
    [InlineData(null, null)]
    public void SingleUse_PermanentChange_IgnoresAberrantDeltas(int? delta, int? expected)
    {
        var outcome = new AfterBattleOutcome { Kind = AfterBattleOutcomeKind.CharacteristicChange, Field = CharacteristicField.Strength, Delta = delta };
        Assert.Equal(expected is { } e ? (CharacteristicField.Strength, e) : null, SingleUseRules.PermanentChange(outcome));
        outcome.Kind = AfterBattleOutcomeKind.Addiction;
        Assert.Null(SingleUseRules.PermanentChange(outcome));
    }

    /// <summary>Somme affichée sur la carte du guerrier : bornée, jamais d'exception.</summary>
    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void SingleUse_GameValue_NeverOverflows(int bonus)
    {
        var modifier = new RolledStatModifier(CharacteristicField.Strength, bonus);
        Assert.Equal(bonus, SingleUseRules.GameValue(3, CharacteristicField.Strength, [modifier, modifier]));
    }

    [Fact]
    public void SingleUse_RangeOutsideDice_DoesNotOverflow() =>
        Assert.False(SingleUseRules.IsOutsideDice(Range(1_000_000_000, 1_000_000_001), 1_000_000_000, 3));

    [Theory]
    [InlineData(null, new int[0])]
    [InlineData("", new int[0])]
    [InlineData("3,7", new[] { 3, 7 })]
    public void SingleUse_RaceCsvParsing(string? csv, int[] expected)
    {
        Assert.Equal(expected, RaceRules.ParseIds(csv));
    }

    [Fact]
    public void SingleUse_ReadsEachCharacteristic()
    {
        var warrior = new Warrior { Movement = 4, WeaponSkill = 3, BallisticSkill = 5, Strength = 6, Toughness = 7, Wounds = 2, Initiative = 8, Attacks = 9, Leadership = 10 };
        Assert.Equal(new int?[] { 4, 3, 5, 6, 7, 2, 8, 9, 10 },
            Enum.GetValues<CharacteristicField>().Select(f => CharacteristicModifier.Read(warrior, f)));
        Assert.Null(CharacteristicModifier.Read(warrior, (CharacteristicField)99));
        warrior.MovementOverride = "2D6";
        Assert.Null(CharacteristicModifier.Read(warrior, CharacteristicField.Movement));
    }

    [Fact]
    public void SingleUse_AppliesAPermanentChangeToEachCharacteristic()
    {
        foreach (var field in Enum.GetValues<CharacteristicField>())
        {
            var warrior = new Warrior { Movement = 4, WeaponSkill = 4, BallisticSkill = 4, Strength = 4, Toughness = 4, Wounds = 4, Initiative = 4, Attacks = 4, Leadership = 4 };
            CharacteristicModifier.Apply(warrior, field, 2);
            Assert.Equal(6, CharacteristicModifier.Read(warrior, field));
            Assert.Equal(8 * 4, Enum.GetValues<CharacteristicField>().Where(f => f != field).Sum(f => CharacteristicModifier.Read(warrior, f)!.Value));
        }
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void SingleUse_SilkClothesAtRiskOnlyOnTheLeader(bool isLeader, bool leaderOnly, bool expected)
    {
        var silk = new EquipmentItem { LostAfterOutOfActionOn = 3, LostAfterOutOfActionLeaderOnly = leaderOnly };
        Assert.Equal(expected, SingleUseRules.IsAtRiskAfterOutOfAction(silk, isLeader));
        Assert.False(SingleUseRules.IsAtRiskAfterOutOfAction(new EquipmentItem(), true));
        Assert.False(SingleUseRules.IsAtRiskAfterOutOfAction(new EquipmentItem { LostAfterOutOfActionOn = 0 }, true));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void SingleUse_SilkClothesLostOnOneToThree(int roll, bool expected)
    {
        Assert.Equal(expected, SingleUseRules.IsLostAfterOutOfAction(new EquipmentItem { LostAfterOutOfActionOn = 3 }, roll));
        Assert.False(SingleUseRules.IsLostAfterOutOfAction(new EquipmentItem(), 1));
    }

    private static AfterBattleOutcome Range(int min, int max) => new() { Min = min, Max = max };

    [Fact]
    public void SingleUse_FindsOverlappingRanges()
    {
        Assert.Null(SingleUseRules.FirstOverlap(new[] { Range(2, 3), Range(12, 12) }));
        Assert.Null(SingleUseRules.FirstOverlap(new[] { Range(2, 3), Range(4, 5) }));
        Assert.Null(SingleUseRules.FirstOverlap(Array.Empty<AfterBattleOutcome>()));
        var a = Range(2, 5);
        var b = Range(5, 6);
        Assert.Equal((a, b), SingleUseRules.FirstOverlap(new[] { a, b }));
        var c = Range(10, 12);
        var d = Range(11, 11);
        Assert.Equal((c, d), SingleUseRules.FirstOverlap(new[] { Range(2, 3), c, d }));
        Assert.Equal((d, c), SingleUseRules.FirstOverlap(new[] { d, c }));
    }

    [Theory]
    [InlineData(2, 3, false)]
    [InlineData(12, 12, false)]
    [InlineData(1, 3, true)]
    [InlineData(11, 13, true)]
    [InlineData(5, 4, true)]
    public void SingleUse_RangeOutsideTwoD6(int min, int max, bool expected)
    {
        Assert.Equal(expected, SingleUseRules.IsOutsideDice(Range(min, max), 2, 6));
    }

    [Theory]
    [InlineData(WarriorStatus.Active, OutOfPlayReason.Unspecified, null)]
    [InlineData(WarriorStatus.Sick, OutOfPlayReason.Unspecified, null)]
    [InlineData(WarriorStatus.Dead, OutOfPlayReason.Unspecified, HonorableMentionKind.Died)]
    [InlineData(WarriorStatus.Dead, OutOfPlayReason.Captured, HonorableMentionKind.Lost)]
    [InlineData(WarriorStatus.Retired, OutOfPlayReason.Dismissed, HonorableMentionKind.Dismissed)]
    [InlineData(WarriorStatus.Retired, OutOfPlayReason.Addiction, HonorableMentionKind.Left)]
    [InlineData(WarriorStatus.Retired, OutOfPlayReason.Unpaid, HonorableMentionKind.Left)]
    [InlineData(WarriorStatus.Retired, OutOfPlayReason.WandererLeft, HonorableMentionKind.Left)]
    [InlineData(WarriorStatus.Retired, OutOfPlayReason.DidNotJoin, HonorableMentionKind.Left)]
    [InlineData(WarriorStatus.Retired, OutOfPlayReason.ForcedRetirement, HonorableMentionKind.Lost)]
    [InlineData(WarriorStatus.Retired, OutOfPlayReason.Unspecified, HonorableMentionKind.Lost)]
    public void HonorableMention_KindFromStatusAndReason(WarriorStatus status, OutOfPlayReason reason, HonorableMentionKind? expected)
    {
        var warrior = new Warrior { Status = status, OutReason = reason };
        Assert.Equal(expected, HonorableMentionRules.Kind(warrior));
        Assert.Equal(expected is not null, HonorableMentionRules.IsHonorableMention(warrior));
    }

    // ===== WarriorOutcomeRules =====

    [Fact]
    public void WarriorOutcome_HeroCrossesFirstMilestoneAtTwo()
    {
        Assert.Equal(1, WarriorOutcomeRules.MilestonesCrossed(isHero: true, experienceBefore: 0, experienceGained: 2));
    }

    [Fact]
    public void WarriorOutcome_HenchmanCrossesFirstMilestoneAtTwo()
    {
        Assert.Equal(1, WarriorOutcomeRules.MilestonesCrossed(isHero: false, experienceBefore: 1, experienceGained: 1));
    }

    [Fact]
    public void WarriorOutcome_ExplorationDoesNotRecountMilestoneCrossedInBattle()
    {
        // Héros 0 XP, +2 en bataille : palier 2 déjà franchi ; +1 d'Exploration (3) n'en franchit pas d'autre.
        Assert.Equal(0, WarriorOutcomeRules.ExplorationMilestonesCrossed(isHero: true, experienceAfterBattle: 2, explorationExperience: 1));
    }

    [Theory]
    [InlineData(true, 11, WarriorStatus.Dead)]
    [InlineData(true, 34, WarriorStatus.Active)]
    [InlineData(false, 1, WarriorStatus.Dead)]
    [InlineData(false, 4, WarriorStatus.Active)]
    public void WarriorOutcome_StatusAfterInjuryRoll(bool isHero, int roll, WarriorStatus expected)
    {
        Assert.Equal(expected, WarriorOutcomeRules.StatusAfterRoll(isHero, roll));
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(3, 3, true)]
    [InlineData(3, 2, false)]
    public void WarriorOutcome_GroupWipedOutWhenEveryFigureDies(int headCount, int figureDeaths, bool expected)
    {
        Assert.Equal(expected, WarriorOutcomeRules.IsGroupWipedOut(headCount, figureDeaths));
    }

    // ===== InjuryStatusRules =====

    [Theory]
    [InlineData(SeriousInjuryEffectKind.MissNextGame, WarriorStatus.Sick)]
    [InlineData(SeriousInjuryEffectKind.MissGamesRollD3, WarriorStatus.Sick)]
    [InlineData(SeriousInjuryEffectKind.ForcedRetirement, WarriorStatus.Retired)]
    public void InjuryStatus_EffectImposesItsStatus(SeriousInjuryEffectKind kind, WarriorStatus expected)
    {
        Assert.Equal(expected, InjuryStatusRules.StatusImposedBy(kind));
    }

    [Theory]
    [InlineData(SeriousInjuryEffectKind.CharacteristicPenalty)]
    [InlineData(SeriousInjuryEffectKind.LoseAllEquipment)]
    [InlineData(SeriousInjuryEffectKind.GainExperience)]
    public void InjuryStatus_OtherEffects_KeepTheStatus(SeriousInjuryEffectKind kind)
    {
        Assert.Null(InjuryStatusRules.StatusImposedBy(kind));
    }

    [Theory]
    [InlineData(31, true)]
    [InlineData(32, false)]
    [InlineData(13, false)]
    public void InjuryStatus_BlindedInOneEyeIsRoll31(int roll, bool expected)
    {
        Assert.Equal(expected, InjuryStatusRules.LosesAnEye(roll));
    }

    [Fact]
    public void InjuryStatus_AlreadyBlinded_WhenAnInjuryCoversRoll31()
    {
        static WarriorInjury Injury(string range) => new() { Item = new Injury { Name = range, RollRange = range } };

        Assert.True(InjuryStatusRules.HasLostAnEye([Injury("41-55"), Injury("31")]));
        Assert.False(InjuryStatusRules.HasLostAnEye([Injury("32"), Injury("11-15")]));
        Assert.False(InjuryStatusRules.HasLostAnEye([]));
    }

    [Fact]
    public void InjuryStatus_CapturedWithoutRansom_IsLostWithHisEquipment()
    {
        Assert.True(InjuryStatusRules.IsLostToCapture(ransom: null));
        Assert.False(InjuryStatusRules.IsLostToCapture(ransom: 0));
        Assert.False(InjuryStatusRules.IsLostToCapture(ransom: 40));
    }

    // ===== InjuryProfileEffects =====

    [Fact]
    public void InjuryProfileEffect_CharacteristicPenalty_LowersTheFieldByOne()
    {
        var effect = InjuryProfileEffects.Of(new SeriousInjuryOutcome { Kind = SeriousInjuryEffectKind.CharacteristicPenalty, Field = CharacteristicField.Toughness });

        Assert.Equal(new InjuryProfileEffect(CharacteristicField.Toughness, -1, 0, false), effect);
    }

    [Fact]
    public void InjuryProfileEffect_PenaltyWithoutField_ChangesNothing()
    {
        Assert.Equal(InjuryProfileEffect.None, InjuryProfileEffects.Of(new SeriousInjuryOutcome { Kind = SeriousInjuryEffectKind.CharacteristicPenalty }));
    }

    [Fact]
    public void InjuryProfileEffect_Robbed_LosesAllEquipment()
    {
        Assert.Equal(new InjuryProfileEffect(null, 0, 0, true), InjuryProfileEffects.Of(new SeriousInjuryOutcome { Kind = SeriousInjuryEffectKind.LoseAllEquipment }));
    }

    [Fact]
    public void InjuryProfileEffect_SurvivesAgainstTheOdds_GainsOneExperience()
    {
        Assert.Equal(new InjuryProfileEffect(null, 0, 1, false), InjuryProfileEffects.Of(new SeriousInjuryOutcome { Kind = SeriousInjuryEffectKind.GainExperience }));
    }

    [Theory]
    [InlineData(SeriousInjuryEffectKind.MissNextGame)]
    [InlineData(SeriousInjuryEffectKind.MissGamesRollD3)]
    [InlineData(SeriousInjuryEffectKind.ForcedRetirement)]
    public void InjuryProfileEffect_StatusEffects_LeaveTheProfile(SeriousInjuryEffectKind kind)
    {
        Assert.Equal(InjuryProfileEffect.None, InjuryProfileEffects.Of(new SeriousInjuryOutcome { Kind = kind }));
    }

    // ===== CaptiveRules =====

    [Fact]
    public void Captive_ZombieJoinsALivingZombieGroup()
    {
        Assert.True(CaptiveRules.IsLivingZombieGroup(isHero: false, warriorArchetypeId: 4, WarriorStatus.Active, headCount: 2, zombieArchetypeId: 4));
    }

    [Theory]
    [InlineData(true, 4, WarriorStatus.Active, 2)]
    [InlineData(false, 5, WarriorStatus.Active, 2)]
    [InlineData(false, 4, WarriorStatus.Dead, 2)]
    [InlineData(false, 4, WarriorStatus.Active, 0)]
    public void Captive_ZombieDoesNotJoin_AHeroAnotherTypeOrAWipedOutGroup(bool isHero, int archetypeId, WarriorStatus status, int headCount)
    {
        Assert.False(CaptiveRules.IsLivingZombieGroup(isHero, archetypeId, status, headCount, zombieArchetypeId: 4));
    }

    // ===== VariablePriceDice =====

    /// <summary>Un maximum hors du livre, saisi dans le Codex, se tire de 1 à ce maximum.</summary>
    [Theory]
    [InlineData(12, 2, 6, 1, "2D6")]
    [InlineData(24, 4, 6, 1, "4D6")]
    [InlineData(30, 1, 6, 5, "1D6x5")]
    [InlineData(60, 1, 6, 10, "1D6x10")]
    [InlineData(10, 1, 10, 1, "1D10")]
    [InlineData(25, 1, 25, 1, "1D25")]
    [InlineData(0, 1, 1, 1, "1D1")]
    public void VariablePriceDice_FromTheMaximum(int max, int count, int sides, int multiplier, string text)
    {
        var dice = VariablePriceDice.Of(max);

        Assert.Equal(new VariablePriceDice(count, sides, multiplier), dice);
        Assert.Equal(text, dice.ToString());
    }

    // ===== SicknessRules =====

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    public void Sickness_GamesRemainingAfterWell(int remaining, int expected) => Assert.Equal(expected, SicknessRules.GamesRemainingAfterWell(remaining));

    [Theory]
    [InlineData(true, WarriorStatus.Sick, WarriorStatus.Dead)]
    [InlineData(true, WarriorStatus.Active)]
    [InlineData(false, WarriorStatus.Dead, WarriorStatus.Retired)]
    [InlineData(false)]
    public void Sickness_CanPlayEndOfGame(bool expected, params WarriorStatus[] statuses) => Assert.Equal(expected, SicknessRules.CanPlayEndOfGame(statuses));

    [Theory]
    [InlineData(3, 2)]
    [InlineData(1, 0)]
    [InlineData(0, 0)]
    public void Sickness_EachGameCountsDownOneGame(int remaining, int expected)
    {
        Assert.Equal(expected, SicknessRules.GamesRemainingAfterGame(remaining));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, true)]
    [InlineData(2, false)]
    public void Sickness_RecoversWhenNoGameIsLeftToMiss(int remaining, bool expected)
    {
        Assert.Equal(expected, SicknessRules.RecoversAfterGame(remaining));
    }
    // --- PublicationText -----------------------------------------------------------------------

    [Theory]
    [InlineData("Mordheim Rulebook", PublicationGrade.Core, "Mordheim Rulebook · Core")]
    [InlineData("Corrupted Characters, Mutiny in Marienburg", PublicationGrade.Grade2a, "Corrupted Characters, Mutiny in Marienburg · 2a")]
    [InlineData("Border Town Burning", PublicationGrade.Grade1c, "Border Town Burning · 1c")]
    [InlineData("Town Cryer #29", null, "Town Cryer #29")]
    public void PublicationText_ShowsThePublicationAndItsGrade(string publication, PublicationGrade? grade, string expected) =>
        Assert.Equal(expected, PublicationText.Format(publication, grade));

    [Theory]
    [InlineData(null, PublicationGrade.Core)]
    [InlineData("  ", null)]
    public void PublicationText_WithoutPublication_ShowsNothing(string? publication, PublicationGrade? grade) =>
        Assert.Null(PublicationText.Format(publication, grade));

    // Livre : « The first mutation is bought at the price indicated, but second and subsequent mutations bought for the
    // same model cost double » (Support #7).
    private static List<Mutation> Mutations(params int[] costs) => costs.Select(c => new Mutation { Cost = c }).ToList();

    [Fact]
    public void MutationPricing_NoMutation_Free() => Assert.Equal(0, MutationPricing.TotalCost(Mutations()));

    [Fact]
    public void MutationPricing_First_AtListPrice() => Assert.Equal(40, MutationPricing.TotalCost(Mutations(40)));

    [Fact]
    public void MutationPricing_SecondAndSubsequent_CostDouble() => Assert.Equal(200, MutationPricing.TotalCost(Mutations(40, 40, 40)));

    /// <summary>50 au prix indiqué, 25 et 35 au double : 50 + 50 + 70, quel que soit l'ordre d'ajout.</summary>
    [Theory]
    [InlineData(25, 50, 35)]
    [InlineData(50, 35, 25)]
    [InlineData(35, 25, 50)]
    public void MutationPricing_MostExpensive_AtListPrice_WhateverTheOrder(int a, int b, int c) =>
        Assert.Equal(170, MutationPricing.TotalCost(Mutations(a, b, c)));

    /// <summary>40 déjà choisie : une mutation à 25 coûte 50 ; une à 60 passe première, 60 + le double de 40 - 40.</summary>
    [Theory]
    [InlineData(25, 50)]
    [InlineData(60, 100)]
    public void MutationPricing_AddedCost_CountsMutationsAlreadyChosen(int added, int expected) =>
        Assert.Equal(expected, MutationPricing.AddedCost(Mutations(40), Mutations(added)));
}

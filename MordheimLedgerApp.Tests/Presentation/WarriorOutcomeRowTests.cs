using System.Text.RegularExpressions;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Une ligne de guerrier de la Fin de partie : hors de combat, Blessure et ses sous-jets, mort décidée en cours
/// d'assistant, renvoi, paliers d'XP et récapitulatif.</summary>
[Collection(AppTextCollection.Name)]
public class WarriorOutcomeRowTests
{
    private static readonly Injury LegWound = new() { Id = 101, Name = "Blessure à la jambe", Category = InjuryCategory.Hero, RollRange = "22" };
    private static readonly Injury Robbed = new() { Id = 102, Name = "Dépouillé", Category = InjuryCategory.Hero, RollRange = "36" };
    private static readonly SpecialRule Stupidity = new() { Id = 7, Name = "Stupidité" };
    private static readonly Injury Madness = new()
    {
        Id = 103,
        Name = "Folie (Stupidité)",
        Category = InjuryCategory.Hero,
        RollRange = "24",
        BranchRange = "1-3",
        SpecialRules = [Stupidity],
    };
    private static readonly Injury HenchmanMadness = new()
    {
        Id = 104,
        Name = "Folie d'homme de main",
        Category = InjuryCategory.Henchman,
        RollRange = "24",
        BranchRange = "1-3",
        SpecialRules = [],
    };
    private static readonly Injury HenchmanRecovered = new() { Id = 105, Name = "Rétabli", Category = InjuryCategory.Henchman, RollRange = "3-6" };
    private static readonly Injury[] Catalog = [LegWound, Robbed, Madness, HenchmanMadness, HenchmanRecovered];

    private static ILocalizer Loc => AppText.Instance;

    private static Warrior Hero(int experience = 5) => new()
    {
        Id = 21,
        Name = "Hans",
        IsHero = true,
        Experience = experience,
        Equipment = [new WarriorEquipment { Id = 501, Item = new EquipmentItem { Id = 1, Name = "Épée" }, Quantity = 2 }],
    };

    private static Warrior Henchmen(int headCount = 3, int experience = 0) =>
        new() { Id = 22, Name = "Gardes", HeadCount = headCount, Experience = experience };

    private static WarriorOutcomeRow Row(Warrior warrior, bool gainsExperience = true, IEnumerable<MagicSchool>? schools = null) =>
        new(Loc, warrior, "Capitaine", gainsExperience, schools, injuryCatalog: Catalog);

    private static WarriorOutcomeRow Injured(string roll, Warrior? warrior = null)
    {
        var row = Row(warrior ?? Hero());
        row.IsOutOfAction = true;
        row.ManualRoll = roll;
        return row;
    }

    private static string DeadLabel => Loc["WarriorStatusDead"];

    // --- Construction -------------------------------------------------------------------------------------------------

    [Fact]
    public void Construction_CopiesTheWarrior_DefaultsEmpty()
    {
        var warrior = Hero();
        var row = new WarriorOutcomeRow(Loc, warrior, "Capitaine", gainsExperience: true);

        Assert.Equal("Hans", row.Name);
        Assert.Equal("Capitaine", row.ArchetypeName);
        Assert.Equal(2, row.OriginalEquipmentQuantities[501]);
        Assert.Empty(row.MagicSchools);
        Assert.False(row.IsSpellcaster);
        Assert.Empty(row.PitFighterEquipment);
        Assert.False(row.HasPitFighterEquipment);
        Assert.Empty(row.SpecialRules);
        Assert.Null(row.PitFighterProfile);
        Assert.Equal((string.Empty, string.Empty, string.Empty), (row.ExperienceGainedText, row.ExperiencePrefillTip, row.ManualRoll));
        Assert.False(row.HasExperiencePrefillTip);
        Assert.Equal(WarriorStatus.Active, row.Status);
        Assert.Equal(Loc["WarriorStatusActive"], row.SelectedStatusLabel);
        Assert.Equal(1, row.HeadCount);
        Assert.False(row.HasInjuryEffectActions);
    }

    [Fact]
    public void Construction_WithoutCatalog_ShortNameFallsBackToTheText()
    {
        var row = new WarriorOutcomeRow(Loc, Hero(), "Capitaine", gainsExperience: true);
        row.IsOutOfAction = true;
        row.ManualRoll = "22";
        row.InjuryBranchSubRoll = "1";

        Assert.Equal(row.ResolvedInjuryText, row.InjuryShortName);
        Assert.Empty(row.InjuryBranchSpecialRules);
    }

    [Fact]
    public void Construction_CarriesTheGivenLists()
    {
        var school = new MagicSchool { Id = 3, Name = "Magie mineure" };
        var pitFighter = new HiredSword { Id = 4, Name = "Gladiateur" };
        var net = new EquipmentItem { Id = 5, Name = "Filet" };
        var chip = new SpecialRuleChip { Item = new SpecialRule { Id = 6, Name = "Peur" }, Name = "Peur" };

        var row = new WarriorOutcomeRow(Loc, Hero(), "Capitaine", true, [school], pitFighterProfile: pitFighter, pitFighterEquipment: [net],
            specialRules: [chip]);

        Assert.True(row.IsSpellcaster);
        Assert.Same(pitFighter, row.PitFighterProfile);
        Assert.Equal([net], row.PitFighterEquipment);
        Assert.True(row.HasPitFighterEquipment);
        Assert.Equal([chip], row.SpecialRules);
    }

    [Fact]
    public void DeadWarrior_StartsDead()
    {
        var warrior = Hero();
        warrior.Status = WarriorStatus.Dead;

        var row = Row(warrior);

        Assert.Equal(DeadLabel, row.SelectedStatusLabel);
        Assert.True(row.IsDead);
    }

    [Fact]
    public void EquipmentAndSkills_Shown_OnlyWhenThereAreSome()
    {
        var bare = new Warrior { Id = 1, Name = "Nu", IsHero = true };
        var skilled = Hero();
        skilled.Skills = [new WarriorSkill { Item = new Skill { Id = 1, Name = "Esquive" } }];

        Assert.False(Row(bare).HasEquipment || Row(bare).HasSkills);
        Assert.True(Row(skilled).HasEquipment && Row(skilled).HasSkills);
    }

    [Fact]
    public void ExperiencePrefillTip_ShownWhenSet()
    {
        var row = Row(Hero());

        row.ExperiencePrefillTip = "Pré-rempli : survie 1.";

        Assert.True(row.HasExperiencePrefillTip);
    }

    [Fact]
    public void RollPlaceholder_D66ForAHero_D6ForHenchmen()
    {
        Assert.Equal(Loc["EndOfGameRollPh"], Row(Hero()).RollPlaceholder);
        Assert.Equal(Loc["EndOfGameHenchmanRollPh"], Row(Henchmen()).RollPlaceholder);
    }

    // --- Hors de combat ---------------------------------------------------------------------------------------------

    [Fact]
    public void OutOfAction_HeroCheckbox()
    {
        var row = Row(Hero());
        var before = row.IsOutOfAction;

        row.IsOutOfAction = true;
        var ticked = (row.OutOfActionCount, row.IsOutOfAction, row.CanSearchRareItems);
        row.IsOutOfAction = false;

        Assert.False(before);
        Assert.Equal((1, true, false), ticked);
        Assert.Equal(0, row.OutOfActionCount);
        Assert.True(row.CanSearchRareItems);
    }

    [Fact]
    public void OutOfAction_Unticked_ForgetsTheHeroRolls()
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[0].ManualRoll = "11";
        var log = new PropertyChangedLog(row);

        row.IsOutOfAction = false;

        Assert.Equal((string.Empty, string.Empty, string.Empty), (row.ManualRoll, row.InjuryResultText, row.MultipleInjuryCountRoll));
        Assert.Empty(row.MultipleInjuryRolls);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.HasMultipleInjuryRolls)));
        Assert.Equal(WarriorStatus.Active, row.Status);
        Assert.False(row.IsDead);
    }

    [Fact]
    public void OutOfAction_StillOut_KeepsTheRoll()
    {
        var row = Injured("22");

        row.OutOfActionCount = 2;

        Assert.Equal("22", row.ManualRoll);
        Assert.NotEqual(string.Empty, row.InjuryResultText);
    }

    [Fact]
    public void OutOfAction_HenchmenGroup_OneRollPerFigure()
    {
        var row = Row(Henchmen());

        row.OutOfActionCount = 2;
        var labels = row.FigureInjuryRolls.Select(f => f.Label).ToList();
        var first = row.FigureInjuryRolls[0];
        row.OutOfActionCount = 3;
        var grown = (row.FigureInjuryRolls.Count, first.Label, row.OutOfActionLabel);
        row.OutOfActionCount = 1;

        Assert.Equal([string.Format(Loc["EndOfGameFigureLabel"], 1, 2), string.Format(Loc["EndOfGameFigureLabel"], 2, 2)], labels);
        Assert.Equal((3, string.Format(Loc["EndOfGameFigureLabel"], 1, 3), "3/3"), grown);
        Assert.Same(first, row.FigureInjuryRolls.Single());
        Assert.False(first.IsHero);
        Assert.Equal("1/3", row.OutOfActionLabel);
    }

    [Fact]
    public void HenchmenGroup_DeathsCounted_WipedOutIsDead()
    {
        var row = Row(Henchmen(headCount: 2));
        row.OutOfActionCount = 2;
        var log = new PropertyChangedLog(row);

        row.FigureInjuryRolls[0].ManualRoll = "1";
        var oneDead = (row.FigureDeathCount, row.SurvivingHeadCount, row.IsDead, log.Raised(nameof(WarriorOutcomeRow.SummaryText)));
        row.FigureInjuryRolls[1].ManualRoll = "2";

        Assert.Equal((1, 1, false, true), oneDead);
        Assert.Equal(2, row.FigureDeathCount);
        Assert.True(row.IsDeadFromInjuries);
        Assert.Equal(0, row.SurvivingHeadCount);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.IsDead)));
    }

    // --- Jet principal ----------------------------------------------------------------------------------------------

    [Fact]
    public void MainRoll_Resolved_ClearsTheError()
    {
        var row = Row(Hero());
        row.IsOutOfAction = true;
        row.RollError = "x";

        row.ManualRoll = "17";
        var offTable = (row.InjuryResultText, row.RollError);
        row.ManualRoll = "22";

        Assert.Equal((string.Empty, (string?)"x"), offTable);
        Assert.Equal(Loc["InjurySerious22"], row.InjuryResultText);
        Assert.Null(row.RollError);
    }

    [Fact]
    public void MainRoll_DeathThenCleared_BackToActive()
    {
        var row = Injured("11");
        var dead = row.Status;

        row.ManualRoll = string.Empty;

        Assert.Equal(WarriorStatus.Dead, dead);
        Assert.Equal(WarriorStatus.Active, row.Status);
    }

    [Fact]
    public void MainRoll_Henchman_ResolvedOnTheD6Table()
    {
        var row = Row(Henchmen(headCount: 1));

        row.ManualRoll = "1";

        Assert.Equal(Loc["HenchmanInjuryDead"], row.InjuryResultText);
        Assert.Equal(WarriorStatus.Dead, row.Status);
    }

    [Fact]
    public void ApplyInjuryRoll_SetsTheStatusBothWays()
    {
        var row = Row(Hero());

        row.ApplyInjuryRoll(11);
        var dead = row.Status;
        row.ApplyInjuryRoll(41);

        Assert.Equal(WarriorStatus.Dead, dead);
        Assert.Equal(WarriorStatus.Active, row.Status);
    }

    [Fact]
    public void MainRollChanged_ClearsWhatTheNewResultNoLongerAsks()
    {
        var hatred = Injured("56");
        hatred.HatredSubRoll = "5";
        var branch = Injured("23");
        branch.InjuryBranchSubRoll = "1";
        var deepWound = Injured("35");
        deepWound.DeepWoundSubRoll = "2";
        var captured = Injured("61");
        captured.IsRansomed = true;
        var won = Injured("65");
        won.WonPitFight = true;
        var lost = Injured("65");
        var log = new PropertyChangedLog(lost);

        foreach (var row in new[] { hatred, branch, deepWound, captured, won, lost }) row.ManualRoll = "22";

        Assert.Equal(string.Empty, hatred.HatredSubRoll);
        Assert.Equal(string.Empty, branch.InjuryBranchSubRoll);
        Assert.Equal(string.Empty, deepWound.DeepWoundSubRoll);
        Assert.False(captured.IsRansomed);
        Assert.False(won.WonPitFight);
        Assert.Empty(lost.SoldToPitsRerollRoll);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.HasSoldToPitsRerollRoll)));
    }

    [Fact]
    public void MainRollRetypedToTheSameResult_KeepsTheSubEntries()
    {
        var hatred = Injured("56");
        hatred.HatredSubRoll = "5";
        var branch = Injured("23");
        branch.InjuryBranchSubRoll = "1";
        var deepWound = Injured("35");
        deepWound.DeepWoundSubRoll = "2";
        var captured = Injured("61");
        captured.IsRansomed = true;
        var won = Injured("65");
        won.WonPitFight = true;
        var lost = Injured("65");
        var reroll = lost.SoldToPitsRerollRoll.Single();
        var multiple = Injured("16");
        multiple.MultipleInjuryCountRoll = "2";

        hatred.ManualRoll = " 56";
        branch.ManualRoll = "25";
        deepWound.ManualRoll = " 35";
        captured.ManualRoll = " 61";
        won.ManualRoll = " 65";
        lost.ManualRoll = " 65";
        multiple.ManualRoll = "21";

        Assert.Equal("5", hatred.HatredSubRoll);
        Assert.Equal("1", branch.InjuryBranchSubRoll);
        Assert.Equal("2", deepWound.DeepWoundSubRoll);
        Assert.True(captured.IsRansomed);
        Assert.True(won.WonPitFight);
        Assert.Empty(won.SoldToPitsRerollRoll);
        Assert.Same(reroll, lost.SoldToPitsRerollRoll.Single());
        Assert.Equal("2", multiple.MultipleInjuryCountRoll);
        Assert.Equal(2, multiple.MultipleInjuryRolls.Count);
    }

    [Fact]
    public void MainRollChanged_AwayFromMultipleInjuries_ForgetsTheSubRolls()
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = "2";
        var log = new PropertyChangedLog(row);

        row.ManualRoll = "22";

        Assert.Equal(string.Empty, row.MultipleInjuryCountRoll);
        Assert.Empty(row.MultipleInjuryRolls);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.HasMultipleInjuryRolls)));
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.SummaryText)));
    }

    [Fact]
    public void MainRollChanged_ForgetsAnInvalidSubRollCount()
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = "9";

        row.ManualRoll = "22";

        Assert.Equal(string.Empty, row.MultipleInjuryCountRoll);
    }

    [Fact]
    public void MainRoll_Sections_HeroOnly()
    {
        var henchman = Row(Henchmen(headCount: 1));
        foreach (var roll in new[] { "16", "56", "23", "35", "61", "65" })
        {
            henchman.ManualRoll = roll;
            Assert.False(henchman.ShowMultipleInjuriesSection || henchman.ShowHatredSection || henchman.ShowInjuryBranchSubRoll
                || henchman.ShowDeepWoundSubRoll || henchman.ShowCapturedChoice || henchman.ShowSoldToThePits);
        }
        Assert.Empty(henchman.SoldToPitsRerollRoll);
        Assert.True(Injured("16").ShowMultipleInjuriesSection);
        Assert.True(Injured("21").ShowMultipleInjuriesSection);
        Assert.True(Injured("56").ShowHatredSection);
        Assert.True(Injured("24").ShowInjuryBranchSubRoll);
        Assert.True(Injured("35").ShowDeepWoundSubRoll);
        Assert.True(Injured("61").ShowCapturedChoice);
        Assert.True(Injured("65").ShowSoldToThePits);
    }

    // --- Blessures multiples ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("0", 0)]
    [InlineData("1", 1)]
    [InlineData("6", 6)]
    [InlineData("7", 0)]
    public void MultipleInjuries_D6SubRolls(string count, int expected)
    {
        var row = Injured("16");
        row.MultipleInjuryCountError = "x";

        row.MultipleInjuryCountRoll = count;

        Assert.Equal(expected, row.MultipleInjuryRolls.Count);
        Assert.Equal(expected > 0, row.HasMultipleInjuryRolls);
        Assert.Equal(expected > 0 ? null : "x", row.MultipleInjuryCountError);
    }

    [Fact]
    public void MultipleInjuries_NewCount_StartsOver()
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = "3";
        row.MultipleInjuryRolls[0].ManualRoll = "22";

        row.MultipleInjuryCountRoll = "2";

        Assert.Equal(2, row.MultipleInjuryRolls.Count);
        Assert.Equal(string.Empty, row.MultipleInjuryRolls[0].ManualRoll);
        Assert.Equal(string.Format(Loc["EndOfGameMultipleInjuryLabel"], 2, 2), row.MultipleInjuryRolls[1].Label);
        Assert.True(row.MultipleInjuryRolls[1].IsHero);
    }

    [Fact]
    public void MultipleInjuries_SubRoll_UsesTheCatalog_AnnouncesTheSummary()
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = "1";
        var log = new PropertyChangedLog(row);

        row.MultipleInjuryRolls[0].ManualRoll = "22";

        Assert.Equal(LegWound.Name, row.MultipleInjuryRolls[0].InjuryShortName);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.SummaryText)));
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.SeriousInjuryBonusExperience)));
    }

    [Fact]
    public void MultipleInjuries_DeadlySubRoll_KillsTheHero()
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = "1";
        var log = new PropertyChangedLog(row);

        row.MultipleInjuryRolls[0].ManualRoll = "12";

        Assert.True(row.IsDeadFromInjuries);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.IsDead)));
    }

    [Fact]
    public void SurvivesAgainstTheOdds_OnMainAndSubRolls_CrossesMilestones()
    {
        var row = Injured("16", Hero(experience: 3));
        row.MultipleInjuryCountRoll = "2";
        var before = row.AdvanceRolls.Count;

        row.MultipleInjuryRolls[0].ManualRoll = "66";
        var oneBonus = (row.SeriousInjuryBonusExperience, row.AdvanceRolls.Count);
        row.MultipleInjuryRolls[1].ManualRoll = "66";

        Assert.Equal(0, before);
        Assert.Equal((1, 1), oneBonus);
        Assert.Equal(2, row.SeriousInjuryBonusExperience);
        Assert.Equal(1, row.MilestoneCount);
    }

    [Fact]
    public void SurvivesAgainstTheOdds_MainRoll_AddsAnAdvance_RemovedIfTheRollChanges()
    {
        var row = Injured("66", Hero(experience: 3));
        var bonus = (row.SeriousInjuryBonusExperience, row.AdvanceRolls.Count);

        row.ManualRoll = "22";

        Assert.Equal((1, 1), bonus);
        Assert.Equal(0, row.SeriousInjuryBonusExperience);
        Assert.Empty(row.AdvanceRolls);
    }

    [Fact]
    public void SubRollCreatesAdvanceFromExploration_WhenTheBonusShiftsTheStart()
    {
        var row = Injured("16", Hero(experience: 3));
        row.MultipleInjuryCountRoll = "1";
        row.DistributedExplorationExperience = 1;
        var before = row.ExplorationAdvanceRolls.Count;

        row.MultipleInjuryRolls[0].ManualRoll = "66";

        Assert.Equal(1, before);
        Assert.Empty(row.ExplorationAdvanceRolls);
        Assert.Single(row.AdvanceRolls);
    }

    // --- Rancune (56) ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("1", HatredTargetKind.SpecificWarrior)]
    [InlineData("5", HatredTargetKind.SpecificWarband)]
    [InlineData("6", HatredTargetKind.WarbandArchetype)]
    [InlineData("0", null)]
    public void Hatred_ScopeFromTheD6(string roll, HatredTargetKind? scope)
    {
        var row = Injured("56");

        row.HatredSubRoll = roll;

        Assert.Equal(scope, row.HatredScope);
        Assert.Equal(scope is HatredTargetKind.SpecificWarrior or HatredTargetKind.SpecificWarband, row.ShowHatredFreeTextEntry);
        Assert.Equal(scope is HatredTargetKind.WarbandArchetype, row.ShowHatredArchetypePicker);
        Assert.Equal(Loc[scope is HatredTargetKind.SpecificWarband ? "EndOfGameHatredBandNamePh" : "EndOfGameHatredIndividualNamePh"],
            row.HatredFreeTextPlaceholder);
    }

    [Theory]
    [InlineData("fr", "+2 PX")]
    [InlineData("en", "+2 XP")]
    public void Summary_ExperienceGained_InTheAppLanguage(string language, string expected)
    {
        var previous = AppText.Instance.Language;
        try
        {
            AppText.Instance.Language = language;
            var row = new WarriorOutcomeRow(AppText.Instance, new Warrior { Id = 1, Name = "Karl", IsHero = true, HeadCount = 1 }, "Type", true) { ExperienceGainedText = "2" };

            Assert.Contains(expected, row.SummaryText);
        }
        finally { AppText.Instance.Language = previous; }
    }

    [Fact]
    public void Hatred_FreeText_IsTheTarget()
    {
        var row = Injured("56");
        row.HatredSubRoll = "5";
        row.HatredRollError = "x";

        row.HatredTargetFreeTextInput = " ";
        var blank = (row.HatredTargetFreeText, row.HatredRollError);
        row.HatredTargetFreeTextInput = "Les Rats";

        Assert.Equal(((string?)null, (string?)"x"), blank);
        Assert.Equal(("Les Rats", "Les Rats", true), (row.HatredTargetFreeText, row.HatredTargetDisplayName, row.HasHatredTarget));
        Assert.Null(row.HatredRollError);
        Assert.Contains(string.Format(Loc["WarriorsHatredChipFormat"], "Les Rats"), row.SummaryText);
    }

    [Fact]
    public void Hatred_Archetype_ChosenThenRemoved_NewScopeForgetsIt()
    {
        var rats = new WarbandArchetype { Id = 9, Name = "Skavens" };
        var row = Injured("56");
        row.HatredSubRoll = "6";
        row.HatredRollError = "x";

        row.SetHatredTarget(rats);
        var chosen = (row.HatredTargetWarbandArchetype, row.HatredTargetWarbandArchetypeId, row.HatredTargetFreeText, row.HatredTargetDisplayName,
            row.HatredRollError);
        row.ClearHatredTargetWarbandArchetype();
        var cleared = (row.HatredTargetWarbandArchetype, row.HatredTargetWarbandArchetypeId, row.HatredTargetDisplayName, row.HatredSubRoll);
        row.SetHatredTarget(rats);
        row.HatredTargetFreeTextInput = "Bob";
        row.HatredRollError = "x";
        row.HatredSubRoll = "4";

        Assert.Equal((rats, (int?)9, (string?)null, "Skavens", (string?)null), chosen);
        Assert.Equal(((WarbandArchetype?)null, (int?)null, string.Empty, "6"), cleared);
        Assert.Equal(
            ((WarbandArchetype?)null, (int?)null, (string?)null, string.Empty, string.Empty, (string?)null),
            (row.HatredTargetWarbandArchetype, row.HatredTargetWarbandArchetypeId, row.HatredTargetFreeText, row.HatredTargetFreeTextInput,
                row.HatredTargetDisplayName, row.HatredRollError));
    }

    // --- Branche (23/24/25) et Blessure profonde (35) -----------------------------------------------------------------

    [Fact]
    public void Branch_ResolvedText_RulesAndShortName()
    {
        var row = Injured("24");
        var general = row.ResolvedInjuryText;
        string? textSeen = null;
        row.DecisionsChanged += (_, _) => textSeen = row.InjuryBranchResultText;
        row.InjuryBranchRollError = "x";

        row.InjuryBranchSubRoll = "7";
        var invalid = (row.HasValidInjuryBranchSubRoll, row.InjuryBranchRollError, row.HasInjuryBranchSpecialRules);
        row.InjuryBranchSubRoll = "2";

        Assert.Equal(row.InjuryResultText, general);
        Assert.Equal((false, (string?)"x", false), invalid);
        Assert.True(row.HasValidInjuryBranchSubRoll);
        Assert.Null(row.InjuryBranchRollError);
        Assert.Equal(Loc["InjurySerious24Stupidity"], row.InjuryBranchResultText);
        Assert.Equal(row.InjuryBranchResultText, row.ResolvedInjuryText);
        Assert.Equal([Stupidity], row.InjuryBranchSpecialRules);
        Assert.True(row.HasInjuryBranchSpecialRules);
        Assert.Equal(Madness.Name, row.InjuryShortName);
        Assert.Equal(Loc["InjurySerious24Stupidity"], textSeen);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("6", true)]
    [InlineData("0", false)]
    public void Branch_D6Only(string roll, bool valid)
    {
        var row = Injured("23");

        row.InjuryBranchSubRoll = roll;

        Assert.Equal(valid, row.HasValidInjuryBranchSubRoll);
    }

    [Fact]
    public void Branch_LightArmWound_MissesTheNextGame()
    {
        var row = Injured("23");
        row.InjuryBranchSubRoll = "x";
        var none = (row.InjuryBranchOutcome, row.InjuryBranchResultText, row.InjuryBranchSpecialRules.Count);

        row.InjuryBranchSubRoll = "2";

        Assert.Equal(((SeriousInjuryOutcome?)null, string.Empty, 0), none);
        Assert.Equal(SeriousInjuryEffectKind.MissNextGame, row.InjuryBranchOutcome!.Kind);
    }

    [Fact]
    public void Branch_Henchman_LooksInTheHenchmanCatalog()
    {
        var row = Row(Henchmen(headCount: 1));
        row.ManualRoll = "24";
        row.InjuryBranchSubRoll = "2";

        Assert.Empty(row.InjuryBranchSpecialRules);
    }

    [Fact]
    public void ShortName_HenchmanCatalog()
    {
        var row = Row(Henchmen(headCount: 1));

        row.ManualRoll = "4";

        Assert.Equal(HenchmanRecovered.Name, row.InjuryShortName);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("3", true)]
    [InlineData("0", false)]
    [InlineData("4", false)]
    public void DeepWound_D3(string roll, bool valid)
    {
        var row = Injured("35");
        bool? validSeen = null;
        row.DecisionsChanged += (_, _) => validSeen = row.HasValidDeepWoundSubRoll;
        row.DeepWoundRollError = "x";

        row.DeepWoundSubRoll = roll;

        Assert.Equal(valid, row.HasValidDeepWoundSubRoll);
        Assert.Equal(valid ? null : "x", row.DeepWoundRollError);
        Assert.Equal(valid ? string.Format(Loc["EndOfGameDeepWoundResultFormat"], int.Parse(roll)) : string.Empty, row.DeepWoundConfirmationText);
        Assert.Equal(valid, validSeen);
    }

    // --- Capturé (61) ------------------------------------------------------------------------------------------------

    [Fact]
    public void Captured_ManualChoiceWithoutConnectedGame()
    {
        var row = Injured("61");

        Assert.True(row.ShowManualCapturedChoice);
        Assert.False(row.ShowConnectedCapture);
        Assert.False(Injured("22").ShowManualCapturedChoice);
    }

    /// <summary>Capturé sans rançon payée : perdu pour la suite, mais l'étape dit « Capturé », pas « Mort ». Le vrai mort et le racheté
    /// ne sont pas des captifs.</summary>
    [Fact]
    public void Captured_HeldUntilTheRansomIsPaid()
    {
        var row = Injured("61");
        var held = (row.IsHeldCaptive, row.ShowsAsDead, row.IsDeadFromInjuries);
        var log = new PropertyChangedLog(row);

        row.IsRansomed = true;
        row.RansomAmount = "30";

        Assert.Equal((true, false, true), held);
        Assert.Equal((false, false, false), (row.IsHeldCaptive, row.ShowsAsDead, row.IsDeadFromInjuries));
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.IsHeldCaptive)));
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.ShowsAsDead)));
        var dead = Injured("11");
        Assert.Equal((false, true), (dead.IsHeldCaptive, dead.ShowsAsDead));
        Assert.False(Injured("22").IsHeldCaptive);
    }

    /// <summary>Capturé sur un sous-jet (Blessures multiples) ou sur la relance d'un combat perdu ; un autre sous-jet mortel l'emporte.</summary>
    [Fact]
    public void Captured_OnASubRoll_HeldUnlessAnotherRollKills()
    {
        var several = Injured("16");
        several.MultipleInjuryCountRoll = "2";
        several.MultipleInjuryRolls[0].ManualRoll = "61";
        var held = several.IsHeldCaptive;
        several.MultipleInjuryRolls[1].ManualRoll = "11";
        var pits = Injured("65");
        pits.SoldToPitsRerollRoll.Single().ManualRoll = "61";

        Assert.True(held);
        Assert.Equal((false, true), (several.IsHeldCaptive, several.ShowsAsDead));
        Assert.True(pits.IsHeldCaptive);
        pits.SoldToPitsRerollRoll.Single().ManualRoll = "11";
        Assert.False(pits.IsHeldCaptive);
    }

    [Fact]
    public void Captured_ConnectedGame_NegotiatedUntilSentToTheTable()
    {
        var row = Injured("61");
        var notCaptured = Injured("22");
        row.ConnectedCapture = new ConnectedCaptureState(Loc, row, [new CaptorOption("p2", "Marc")]);
        notCaptured.ConnectedCapture = new ConnectedCaptureState(Loc, notCaptured, [new CaptorOption("p2", "Marc")]);
        var negotiated = (row.ShowConnectedCapture, row.ShowManualCapturedChoice);
        var log = new PropertyChangedLog(row);

        row.ConnectedCapture.GoManualLocally();

        Assert.Equal((true, false), negotiated);
        Assert.False(notCaptured.ShowConnectedCapture);
        Assert.False(row.ShowConnectedCapture);
        Assert.True(row.ShowManualCapturedChoice);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.ShowConnectedCapture)));
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.ShowManualCapturedChoice)));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("-1", false)]
    [InlineData("abc", false)]
    public void Ransom_PositiveAmount(string amount, bool valid)
    {
        var row = Injured("61");
        row.IsRansomed = true;
        row.CapturedChoiceError = "x";

        row.RansomAmount = amount;

        Assert.Equal(valid, row.HasValidRansomAmount);
        Assert.Equal(valid ? null : "x", row.CapturedChoiceError);
    }

    [Fact]
    public void Captured_LostUnlessRansomed_RansomPaidFromTheTreasury()
    {
        var row = Injured("61");
        var lost = row.IsDead;
        var log = new PropertyChangedLog(row);
        row.IsRansomed = true;
        row.RansomAmount = "30";
        var ransomed = (row.IsDead, row.TreasuryDelta);
        row.IsRansomed = false;

        Assert.True(lost);
        Assert.Equal((false, -30), ransomed);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.IsDead)));
        Assert.Equal(string.Empty, row.RansomAmount);
        Assert.Equal(0, row.TreasuryDelta);
        Assert.True(row.IsDead);
    }

    // --- Vendu aux Fosses (65) ------------------------------------------------------------------------------------------

    [Fact]
    public void PitFight_LostByDefault_OneReroll()
    {
        var row = Row(Hero());
        row.IsOutOfAction = true;
        var log = new PropertyChangedLog(row);

        row.ManualRoll = "65";

        var reroll = row.SoldToPitsRerollRoll.Single();
        Assert.True(row.HasSoldToPitsRerollRoll);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.HasSoldToPitsRerollRoll)));
        Assert.True(reroll.IsPitFightReroll);
        Assert.True(reroll.IsHero);
    }

    [Fact]
    public void PitFight_WonThenLost_RerollFollows()
    {
        var row = Injured("65");
        var log = new PropertyChangedLog(row);

        row.WonPitFight = true;
        var won = (row.HasSoldToPitsRerollRoll, log.Raised(nameof(WarriorOutcomeRow.HasSoldToPitsRerollRoll)), row.TreasuryDelta);
        log.Clear();
        row.WonPitFight = false;

        Assert.Equal((false, true, 50), won);
        Assert.Single(row.SoldToPitsRerollRoll);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.HasSoldToPitsRerollRoll)));
    }

    [Fact]
    public void PitFight_NotSoldToThePits_NoReroll()
    {
        var row = Injured("22");

        row.WonPitFight = true;
        row.WonPitFight = false;

        Assert.Empty(row.SoldToPitsRerollRoll);
    }

    [Fact]
    public void PitFight_Lost_RerollDecidesDeathEquipmentAndGold()
    {
        var row = Injured("65");
        var reroll = row.SoldToPitsRerollRoll.Single();
        var pending = (row.IsDead, row.LosesAllEquipment, row.TreasuryDelta);
        var log = new PropertyChangedLog(row);

        reroll.ManualRoll = "11";
        var death = (row.IsDead, row.LosesAllEquipment);
        reroll.ManualRoll = "61";
        reroll.IsRansomed = true;
        reroll.RansomAmount = "20";

        Assert.Equal((false, false, 0), pending);
        Assert.Equal((true, false), death);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.SummaryText)));
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.IsDead)));
        Assert.False(row.IsDead);
        Assert.True(row.LosesAllEquipment);
        Assert.Equal(-20, row.TreasuryDelta);
    }

    [Fact]
    public void PitFight_Lost_RerollSurvived_NoGold()
    {
        var row = Injured("65");

        row.SoldToPitsRerollRoll.Single().ManualRoll = "41";

        Assert.Equal(0, row.TreasuryDelta);
        Assert.False(row.IsDead);
    }

    // --- Équipement et or -----------------------------------------------------------------------------------------------

    [Fact]
    public void Robbed_LosesAllEquipment_UnlessDead()
    {
        var robbed = Injured("36");
        var killedLater = Injured("36");
        killedLater.IsKilledByExploration = true;

        Assert.True(robbed.LosesAllEquipment);
        Assert.False(killedLater.LosesAllEquipment);
        Assert.False(Injured("22").LosesAllEquipment);
    }

    [Fact]
    public void Robbed_OnASubRoll_LosesAllEquipment()
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = "1";

        row.MultipleInjuryRolls[0].ManualRoll = "36";

        Assert.True(row.LosesAllEquipment);
    }

    [Fact]
    public void TreasuryDelta_AddsEverySubRoll()
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[0].ManualRoll = "65";
        row.MultipleInjuryRolls[0].WonPitFight = true;
        row.MultipleInjuryRolls[1].ManualRoll = "61";
        row.MultipleInjuryRolls[1].IsRansomed = true;
        row.MultipleInjuryRolls[1].RansomAmount = "15";

        Assert.Equal(35, row.TreasuryDelta);
    }

    // --- Morts décidées après les Blessures ------------------------------------------------------------------------------

    [Fact]
    public void KilledByExploration_DeadButStillInTheExperienceStep()
    {
        var row = Row(Hero());
        var log = new PropertyChangedLog(row);

        row.IsKilledByExploration = true;

        Assert.True(row.IsDead);
        Assert.False(row.IsDeadFromInjuries);
        Assert.True(row.IsDeadBeforeDuel);
        Assert.True(row.ShowsInExperienceStep);
        Assert.False(row.CanSearchRareItems);
        Assert.False(row.CanBeDismissed);
        Assert.Equal(0, row.SurvivingHeadCount);
        Assert.Equal($"Hans : {Loc["EndOfGameDeadLabel"]}", row.SummaryText);
        foreach (var name in new[]
                 {
                     nameof(WarriorOutcomeRow.IsDead), nameof(WarriorOutcomeRow.IsDeadFromInjuries), nameof(WarriorOutcomeRow.IsDeadBeforeDuel),
                     nameof(WarriorOutcomeRow.CanSearchRareItems), nameof(WarriorOutcomeRow.SummaryText), nameof(WarriorOutcomeRow.LosesAllEquipment),
                     nameof(WarriorOutcomeRow.ShowsInExperienceStep), nameof(WarriorOutcomeRow.CanBeDismissed), nameof(WarriorOutcomeRow.FigureDeathCount),
                     nameof(WarriorOutcomeRow.SurvivingHeadCount), nameof(WarriorOutcomeRow.EffectiveDismissCount), nameof(WarriorOutcomeRow.DismissLabel),
                     nameof(WarriorOutcomeRow.IsFullyDismissed), nameof(WarriorOutcomeRow.HasMilestone), nameof(WarriorOutcomeRow.HasExplorationMilestone),
                 })
            Assert.True(log.Raised(name), name);
    }

    [Fact]
    public void KilledInDuel_DeadAfterTheExplorationOnly()
    {
        var row = Row(Hero());
        bool? deadSeen = null;
        row.DecisionsChanged += (_, _) => deadSeen = row.IsDead;

        row.IsKilledInDuel = true;

        Assert.True(row.IsDead);
        Assert.False(row.IsDeadBeforeDuel);
        Assert.True(row.CanSearchRareItems);
        Assert.Equal($"Hans : {Loc["EndOfGameDeadLabel"]}", row.SummaryText);
        Assert.True(deadSeen);
    }

    [Fact]
    public void DeadFromInjuries_LeavesTheExperienceStep()
    {
        Assert.False(Injured("11").ShowsInExperienceStep);
        Assert.False(Row(Hero(), gainsExperience: false).ShowsInExperienceStep);
        Assert.True(Row(Hero()).ShowsInExperienceStep);
    }

    [Fact]
    public void SickenedByExploration_InTheSummary()
    {
        var row = Row(Hero());

        row.IsSickenedByExploration = true;

        Assert.Equal($"Hans : {Loc["WarriorStatusSick"]}", row.SummaryText);
    }

    [Fact]
    public void SickenedByExploration_ThenDismissed_NotInTheSummary()
    {
        var row = Row(Hero());
        row.IsSickenedByExploration = true;

        row.IsDismissed = true;

        Assert.Equal(string.Format(Loc["EndOfGameNoChange"], "Hans"), row.SummaryText);
    }

    // --- Renvoi --------------------------------------------------------------------------------------------------------

    [Fact]
    public void Dismiss_HeroCheckbox()
    {
        var row = Row(Hero());
        var before = (row.IsDismissed, row.IsFullyDismissed, row.DismissLabel);

        row.IsDismissed = true;
        var dismissed = (row.DismissCount, row.IsDismissed, row.IsFullyDismissed, row.DismissLabel);
        row.IsDismissed = false;

        Assert.Equal((false, false, "1/1"), before);
        Assert.Equal((1, true, true, "0/1"), dismissed);
        Assert.Equal(0, row.DismissCount);
    }

    [Fact]
    public void Dismiss_Henchmen_PartialThenFull_CountedOnTheSurvivors()
    {
        var row = Row(Henchmen(headCount: 3));
        row.OutOfActionCount = 1;
        row.FigureInjuryRolls[0].ManualRoll = "1";

        row.DismissCount = 1;
        var partial = (row.DismissLabel, row.IsFullyDismissed, row.EffectiveDismissCount);
        row.DismissCount = 3;

        Assert.Equal(("1/2", false, 1), partial);
        Assert.Equal(("0/2", true, 2), (row.DismissLabel, row.IsFullyDismissed, row.EffectiveDismissCount));
    }

    /// <summary>Le promu n'est plus du groupe ; la promotion retirée, il y revient.</summary>
    [Fact]
    public void Dismiss_Henchmen_WithoutTheirPromotedFigure()
    {
        var row = Row(Henchmen(headCount: 3, experience: 1));
        row.DismissCount = 3;
        row.ExperienceGainedText = "1";
        var log = new PropertyChangedLog(row);

        Promote(row.AdvanceRolls.Single());

        Assert.Equal(("0/2", true, 2, 3), (row.DismissLabel, row.IsFullyDismissed, row.EffectiveDismissCount, row.SurvivingHeadCount));
        string[] shown = [nameof(row.DismissLabel), nameof(row.EffectiveDismissCount), nameof(row.IsFullyDismissed), nameof(row.CanBeDismissed)];
        Assert.All(shown, name => Assert.True(log.Raised(name), name));

        row.ExperienceGainedText = "";
        Assert.Equal(("0/3", 3), (row.DismissLabel, row.EffectiveDismissCount));
    }

    /// <summary>Le dernier du groupe est devenu Héros : personne à renvoyer.</summary>
    [Fact]
    public void Dismiss_OnlyFigurePromoted_NotProposed()
    {
        var row = Row(Henchmen(headCount: 1, experience: 1));
        row.LeaderExplorationExperience = 1;

        Promote(row.ExplorationAdvanceRolls.Single());

        Assert.False(row.CanBeDismissed);
    }

    internal static void Promote(AdvanceRollEntry advance)
    {
        advance.ManualRoll = "10";
        advance.SelectedPromotionCategoryLabel1 = advance.SkillCategoryOptions[0];
        advance.SelectedPromotionCategoryLabel2 = advance.SkillCategoryOptions[1];
    }

    [Fact]
    public void Dismiss_DeadWarrior_NothingToDismiss()
    {
        var row = Injured("11");

        row.DismissCount = 1;

        Assert.Equal(0, row.EffectiveDismissCount);
        Assert.False(row.IsFullyDismissed);
    }

    [Fact]
    public void Dismiss_NeverForHiredSwordsOrDramatisPersonae()
    {
        Assert.True(Row(Hero()).CanBeDismissed);
        Assert.False(Row(new Warrior { Id = 1, Name = "Franc", HiredSwordId = 9 }).CanBeDismissed);
        Assert.False(Row(new Warrior { Id = 2, Name = "Bertha", DramatisPersonaId = 9 }).CanBeDismissed);
    }

    // --- Expérience et paliers ------------------------------------------------------------------------------------------

    [Fact]
    public void ExperienceGained_OneAdvancePerMilestone()
    {
        var row = Row(Hero(experience: 3));
        int? experienceSeen = null;
        row.DecisionsChanged += (_, _) => experienceSeen = row.ExperienceGained;

        row.ExperienceGainedText = "5";
        var crossed = (row.ExperienceGained, row.MilestoneCount, row.AdvanceRolls.Count, row.HasMilestone);
        Assert.Equal(5, experienceSeen);
        row.ExperienceGainedText = "abc";

        Assert.Equal((5, 3, 3, true), crossed);
        Assert.Equal(0, row.ExperienceGained);
        Assert.Empty(row.AdvanceRolls);
        Assert.False(row.HasMilestone);
        Assert.Equal(0, experienceSeen);
    }

    [Fact]
    public void ExperienceGained_ShiftsTheExplorationStart()
    {
        var row = Row(Hero(experience: 3));
        row.DistributedExplorationExperience = 1;
        var before = row.ExplorationAdvanceRolls.Count;

        row.ExperienceGainedText = "1";

        Assert.Equal(1, before);
        Assert.Empty(row.ExplorationAdvanceRolls);
        Assert.Single(row.AdvanceRolls);
    }

    [Fact]
    public void HasMilestone_NeverForTheDeadOrWithoutExperience()
    {
        var dead = Injured("11", Hero(experience: 3));
        dead.ExperienceGainedText = "1";
        var noXp = Row(Hero(experience: 3), gainsExperience: false);
        noXp.ExperienceGainedText = "1";

        Assert.Equal(1, dead.MilestoneCount);
        Assert.False(dead.HasMilestone);
        Assert.False(noXp.HasMilestone);
    }

    [Fact]
    public void Exploration_LeaderAndDistributedExperience_Added()
    {
        var row = Row(Hero(experience: 3));

        row.DistributedExplorationExperience = 2;
        row.LeaderExplorationExperience = 3;
        var both = (row.ExplorationBonusExperience, row.ExplorationMilestoneCount, row.ExplorationAdvanceRolls.Count, row.HasExplorationMilestone);
        row.LeaderExplorationExperience = 0;

        Assert.Equal((5, 3, 3, true), both);
        Assert.Single(row.ExplorationAdvanceRolls);
    }

    [Fact]
    public void HasExplorationMilestone_NeverForTheDeadBeforeTheDuelOrWithoutExperience()
    {
        var devoured = Row(Hero(experience: 3));
        devoured.IsKilledByExploration = true;
        devoured.LeaderExplorationExperience = 1;
        var duel = Row(Hero(experience: 3));
        duel.IsKilledInDuel = true;
        duel.LeaderExplorationExperience = 1;
        var noXp = Row(Hero(experience: 3), gainsExperience: false);
        noXp.LeaderExplorationExperience = 1;

        Assert.False(devoured.HasExplorationMilestone);
        Assert.True(duel.HasExplorationMilestone);
        Assert.False(noXp.HasExplorationMilestone);
    }

    [Fact]
    public void Advances_HeroTable_ForHeroesAndHiredSwords_HenchmanTableOtherwise()
    {
        var hero = Row(Hero(experience: 1));
        var hiredSword = Row(new Warrior { Id = 3, Name = "Franc", HiredSwordId = 9, Experience = 1 });
        var henchmen = Row(Henchmen(experience: 1));

        foreach (var row in new[] { hero, hiredSword, henchmen })
        {
            row.ExperienceGainedText = "1";
            row.LeaderExplorationExperience = 10;
        }

        Assert.True(hero.AdvanceRolls.Single().IsHero && hero.ExplorationAdvanceRolls[0].IsHero);
        Assert.True(hiredSword.AdvanceRolls.Single().IsHero && hiredSword.ExplorationAdvanceRolls[0].IsHero);
        Assert.False(henchmen.AdvanceRolls.Single().IsHero || henchmen.ExplorationAdvanceRolls[0].IsHero);
        Assert.Equal([1, 2], hero.ExplorationAdvanceRolls.Take(2).Select(a => a.Index));
    }

    [Fact]
    public void Advances_Spellcaster_CarriedToEachRoll()
    {
        var row = Row(Hero(experience: 1), schools: [new MagicSchool { Id = 1, Name = "Magie mineure" }]);

        row.ExperienceGainedText = "1";
        row.LeaderExplorationExperience = 2;

        Assert.True(row.AdvanceRolls.Single().IsSpellcaster);
        Assert.True(row.ExplorationAdvanceRolls.Single().IsSpellcaster);
    }

    [Fact]
    public void SuccessorSpell_OfferedOnTheFirstAdvanceOnly()
    {
        var successor = Hero(experience: 1);
        successor.HasPendingSuccessorSpell = true;
        var battle = Row(successor);
        var explorationOnly = Row(successor);
        var henchmen = Henchmen(experience: 1);
        henchmen.HasPendingSuccessorSpell = true;
        var group = Row(henchmen);

        battle.ExperienceGainedText = "3";
        battle.LeaderExplorationExperience = 4;
        explorationOnly.LeaderExplorationExperience = 3;
        group.ExperienceGainedText = "1";
        group.LeaderExplorationExperience = 4;

        Assert.Equal([true, false], battle.AdvanceRolls.Select(a => a.OffersSuccessorSpell));
        Assert.All(battle.ExplorationAdvanceRolls, a => Assert.False(a.OffersSuccessorSpell));
        Assert.Equal([true, false], explorationOnly.ExplorationAdvanceRolls.Select(a => a.OffersSuccessorSpell));
        Assert.False(group.AdvanceRolls.Single().OffersSuccessorSpell);
        Assert.False(group.ExplorationAdvanceRolls.Single().OffersSuccessorSpell);
    }

    [Fact]
    public void AdvanceResolved_AnnouncesTheSummary()
    {
        var row = Row(Hero(experience: 1));
        row.ExperienceGainedText = "1";
        row.LeaderExplorationExperience = 2;
        var log = new PropertyChangedLog(row);

        row.AdvanceRolls.Single().ManualRoll = "2";
        var battle = log.Raised(nameof(WarriorOutcomeRow.SummaryText));
        log.Clear();
        row.ExplorationAdvanceRolls.Single().ManualRoll = "2";

        Assert.True(battle);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.SummaryText)));
    }

    // --- Récapitulatif -----------------------------------------------------------------------------------------------

    [Fact]
    public void Summary_NoChange()
    {
        var row = Row(Hero());

        row.NotifySummaryChanged();

        Assert.Equal(string.Format(Loc["EndOfGameNoChange"], "Hans"), row.SummaryText);
    }

    [Fact]
    public void Summary_ExperienceInjuryAndAdvance()
    {
        var row = Injured("22", Hero(experience: 3));
        row.ExperienceGainedText = "1";
        row.AdvanceRolls.Single().ManualRoll = "2";
        row.DistributedExplorationExperience = 1;

        Assert.Equal(
            $"Hans : +1 PX, {string.Format(Loc["EndOfGameRecapExplorationExperienceFormat"], 1)}, {HistoryText.Title(row.InjuryResultText)}, "
            + row.AdvanceRolls.Single().ShortSummary,
            row.SummaryText);
    }

    [Fact]
    public void Summary_Dead_NoExperienceNorAdvance_StatusOnce()
    {
        var row = Injured("11", Hero(experience: 3));
        row.ExperienceGainedText = "1";
        row.LeaderExplorationExperience = 1;

        Assert.Equal($"Hans : {DeadLabel}", row.SummaryText);
        Assert.Single(Regex.Matches(row.SummaryText, DeadLabel));
    }

    [Fact]
    public void Summary_BranchResultAndSubRolls()
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[0].ManualRoll = "22";
        row.MultipleInjuryRolls[1].ManualRoll = "22";

        Assert.Equal($"Hans : {HistoryText.Title(row.InjuryResultText)}, {HistoryText.Title(Loc["InjurySerious22"])}", row.SummaryText);
    }

    [Fact]
    public void Summary_HenchmenFigures()
    {
        var row = Row(Henchmen(headCount: 3));
        row.OutOfActionCount = 2;
        row.FigureInjuryRolls[0].ManualRoll = "1";
        row.FigureInjuryRolls[1].ManualRoll = "4";

        Assert.Equal($"Gardes : {HistoryText.Title(Loc["HenchmanInjuryDead"])}, {HistoryText.Title(Loc["HenchmanInjuryRecovered"])}", row.SummaryText);
    }

    [Fact]
    public void Summary_PromotedHero_OnlyItsExplorationAdvances()
    {
        var row = new WarriorOutcomeRow(Loc, Hero(experience: 1), "Champion", true) { IsPromotedHero = true };
        row.ExperienceGainedText = "1";
        row.AdvanceRolls.Single().ManualRoll = "2";
        row.LeaderExplorationExperience = 2;
        row.ExplorationAdvanceRolls.Single().ManualRoll = "3";

        Assert.Equal(
            $"Hans : {string.Format(Loc["EndOfGameRecapExplorationExperienceFormat"], 2)}, {row.ExplorationAdvanceRolls.Single().ShortSummary}",
            row.SummaryText);
    }

    [Fact]
    public void Summary_Promotion_NewHeroNameThenResults()
    {
        var row = Row(Henchmen(headCount: 2, experience: 1));
        row.ExperienceGainedText = "1";
        var advance = row.AdvanceRolls.Single();
        advance.ManualRoll = "10";
        advance.PromotedWarriorName = "Kurt";
        advance.SelectedPromotionCategoryLabel1 = advance.SkillCategoryOptions[0];
        advance.SelectedPromotionCategoryLabel2 = advance.SkillCategoryOptions[1];
        var pending = row.SummaryText;

        advance.NestedHeroRoll!.ManualRoll = "2";
        advance.NestedHenchmanRoll!.ManualRoll = "2";

        Assert.Equal($"Gardes : +1 PX, {string.Format(Loc["EndOfGameRecapPromotionFormat"], "Kurt")}", pending);
        Assert.Equal(
            $"Gardes : +1 PX, {string.Format(Loc["EndOfGameRecapPromotionWithResultFormat"], "Kurt", advance.NestedHeroRoll.ShortSummary)}, "
            + advance.NestedHenchmanRoll.ShortSummary,
            row.SummaryText);
    }

    // --- Effets et brouillon -----------------------------------------------------------------------------------------

    [Fact]
    public void InjuryEffects_AnnouncedOnRequest()
    {
        var row = Row(Hero());
        var log = new PropertyChangedLog(row);

        row.NotifyInjuryEffectsChanged();

        Assert.True(log.Raised(nameof(WarriorOutcomeRow.HasInjuryEffectActions)));
    }

    [Fact]
    public void DecisionsChanged_ForEveryInputThatChangesTheOutcome()
    {
        var row = Injured("61");
        var decisions = 0;
        row.DecisionsChanged += (_, _) => decisions++;

        row.IsRansomed = true;
        row.RansomAmount = "10";
        row.ManualRoll = "65";
        row.WonPitFight = true;

        Assert.True(decisions >= 4);
    }

    // --- Compléments ------------------------------------------------------------------------------------------------

    [Fact]
    public void Construction_EveryEntryEmpty()
    {
        var row = Row(Hero());

        Assert.Equal(
            (string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty),
            (row.MultipleInjuryCountRoll, row.HatredSubRoll, row.HatredTargetFreeTextInput, row.InjuryBranchSubRoll, row.DeepWoundSubRoll,
                row.RansomAmount));
    }

    [Fact]
    public void ManualRoll_AnnouncesTheConnectedCapture()
    {
        var row = Row(Hero());
        row.ConnectedCapture = new ConnectedCaptureState(Loc, row, [new CaptorOption("p2", "Marc")]);
        row.IsOutOfAction = true;
        var log = new PropertyChangedLog(row);

        row.ManualRoll = "61";

        Assert.True(log.Raised(nameof(WarriorOutcomeRow.ShowConnectedCapture)));
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.ShowManualCapturedChoice)));
    }

    [Theory]
    [InlineData(nameof(WarriorOutcomeRow.IsRansomed))]
    [InlineData(nameof(WarriorOutcomeRow.RansomAmount))]
    [InlineData(nameof(WarriorOutcomeRow.ManualRoll))]
    public void Entry_ChangesTheDecisions(string property)
    {
        var row = Injured("61");
        var decisions = 0;
        row.DecisionsChanged += (_, _) => decisions++;

        switch (property)
        {
            case nameof(WarriorOutcomeRow.IsRansomed): row.IsRansomed = true; break;
            case nameof(WarriorOutcomeRow.RansomAmount): row.RansomAmount = "10"; break;
            default: row.ManualRoll = "62"; break;
        }

        Assert.True(decisions > 0);
    }

    [Fact]
    public void Summary_StatusChosenWithoutAnInjury()
    {
        var row = Row(Hero());

        row.SelectedStatusLabel = DeadLabel;

        Assert.Equal($"Hans : {DeadLabel}", row.SummaryText);
    }

    [Fact]
    public void Summary_BattleAndExplorationAdvances()
    {
        var row = Row(Hero(experience: 1));
        row.ExperienceGainedText = "1";
        row.LeaderExplorationExperience = 2;
        row.AdvanceRolls.Single().ManualRoll = "2";
        row.ExplorationAdvanceRolls.Single().ManualRoll = "3";

        Assert.EndsWith($"{row.AdvanceRolls.Single().ShortSummary}, {row.ExplorationAdvanceRolls.Single().ShortSummary}", row.SummaryText);
    }

    [Fact]
    public void Summary_Dead_ResolvedAdvanceNotAnnounced()
    {
        var row = Row(Hero(experience: 1));
        row.ExperienceGainedText = "1";
        row.AdvanceRolls.Single().ManualRoll = "2";
        row.IsOutOfAction = true;

        row.ManualRoll = "11";

        Assert.Equal($"Hans : {DeadLabel}", row.SummaryText);
    }

    [Fact]
    public void MainRoll66_ShiftsTheExplorationStart()
    {
        var row = Row(Hero(experience: 5));
        row.ExperienceGainedText = "2";
        row.DistributedExplorationExperience = 2;
        var before = row.ExplorationAdvanceRolls.Count;
        row.IsOutOfAction = true;

        row.ManualRoll = "66";

        Assert.Equal(1, before);
        Assert.Equal(0, row.ExplorationMilestoneCount);
        Assert.Empty(row.ExplorationAdvanceRolls);
        Assert.False(row.HasExplorationMilestone);
    }

    [Fact]
    public void SubRolls_RedrawnCount_BonusOfTheOldSubRollsDropped()
    {
        var row = Injured("16", Hero(experience: 3));
        row.MultipleInjuryCountRoll = "1";
        row.DistributedExplorationExperience = 1;
        row.MultipleInjuryRolls[0].ManualRoll = "66";
        var withBonus = (row.AdvanceRolls.Count, row.ExplorationAdvanceRolls.Count);

        row.MultipleInjuryCountRoll = "2";

        Assert.Equal((1, 0), withBonus);
        Assert.Empty(row.AdvanceRolls);
        Assert.Single(row.ExplorationAdvanceRolls);
    }

    [Fact]
    public void SuccessorSpell_NotOfferedWithoutAPendingSpell()
    {
        var row = Row(Hero(experience: 1));

        row.LeaderExplorationExperience = 2;

        Assert.False(row.ExplorationAdvanceRolls.Single().OffersSuccessorSpell);
    }

    [Fact]
    public void MainRoll_OutsideTheTable_NoResult()
    {
        var row = Injured("17");

        Assert.Equal(string.Empty, row.InjuryResultText);
    }

    [Fact]
    public void SubRollCount_AnnouncesTheSubRolls()
    {
        var row = Injured("16");
        var log = new PropertyChangedLog(row);

        row.MultipleInjuryCountRoll = "2";

        Assert.True(log.Raised(nameof(WarriorOutcomeRow.HasMultipleInjuryRolls)));
    }

    [Fact]
    public void Figures_FewerOutOfAction_DeathsAnnounced()
    {
        var row = Row(Henchmen());
        row.OutOfActionCount = 2;
        row.FigureInjuryRolls[1].ManualRoll = "1";
        var log = new PropertyChangedLog(row);

        row.OutOfActionCount = 1;

        Assert.Equal(0, row.FigureDeathCount);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.FigureDeathCount)));
    }

    // --- Signature d'état des effets ----------------------------------------------------------------------------------

    [Fact]
    public void StateSignature_SameState_Equal_OutOfActionOrDismissal_Differs()
    {
        var hero = Row(Hero());
        var guards = Row(Henchmen(headCount: 2));
        var initial = WarriorOutcomeRow.StateSignature([hero, guards]);
        Assert.Equal(initial, WarriorOutcomeRow.StateSignature([hero, guards]));

        hero.IsOutOfAction = true;
        var outOfAction = WarriorOutcomeRow.StateSignature([hero, guards]);
        Assert.NotEqual(initial, outOfAction);

        guards.DismissCount = 2;
        Assert.NotEqual(outOfAction, WarriorOutcomeRow.StateSignature([hero, guards]));
    }
}

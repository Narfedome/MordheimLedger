using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Ce que les Blessures d'un Héros changent de lui dans le brouillon après les Blessures : blessures,
/// caractéristiques, équipement perdu, XP d'un combat de gladiateur gagné ou d'une relance tombée sur 66.</summary>
public partial class InjuryStepsViewModelTests
{
    private static readonly Injury DeadInjury = new() { Id = 120, Name = "Mort", Category = InjuryCategory.Hero, RollRange = "11-15" };
    private static readonly Injury Eye = new() { Id = 121, Name = "Œil crevé", Category = InjuryCategory.Hero, RollRange = "31" };
    private static readonly Injury CapturedInjury = new() { Id = 122, Name = "Capturé", Category = InjuryCategory.Hero, RollRange = "61" };
    private static readonly Injury Pits = new() { Id = 123, Name = "Vendu aux arènes", Category = InjuryCategory.Hero, RollRange = "65" };
    private static readonly Injury Survives = new() { Id = 124, Name = "Survit contre toute attente", Category = InjuryCategory.Hero, RollRange = "66" };
    private static readonly Injury[] DraftInjuries = [.. Injuries, DeadInjury, Eye, CapturedInjury, Pits, Survives];

    /// <summary>Un Héros mis hors de combat sur <paramref name="roll"/>, le groupe Blessures chargé avec
    /// <paramref name="catalog"/> (par défaut, toutes les blessures que ces tests citent).</summary>
    private (WarriorOutcomeRow Row, Warrior Hero) Projected(string roll, IReadOnlyList<Injury>? catalog = null)
    {
        var hero = Hero();
        var row = Row(hero);
        row.IsOutOfAction = true;
        row.ManualRoll = roll;
        Open([row], new InjuryCatalog(catalog ?? DraftInjuries, [], Zombie, IsUndeadWarband: true, IsPossessedWarband: true));
        return (row, hero);
    }

    private (WarriorOutcomeRow Row, Warrior Hero) ProjectedSubRolls(params string[] rolls)
    {
        var (row, hero) = Projected("16");
        row.MultipleInjuryCountRoll = rolls.Length.ToString();
        for (var i = 0; i < rolls.Length; i++) row.MultipleInjuryRolls[i].ManualRoll = rolls[i];
        return (row, hero);
    }

    [Fact]
    public void Draft_MainRoll_InjuryAndPenalty()
    {
        var (_, hero) = Projected("22");

        var draft = DraftOf(hero);

        Assert.Equal([LegWound.Id], draft.InjuryIds);
        Assert.Equal(3, draft.Profile.Movement);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void Draft_MainRoll_OutOfTheCatalogRanges_FoundByName()
    {
        var resolved = Row(Hero());
        resolved.IsOutOfAction = true;
        resolved.ManualRoll = "22";
        var byName = new Injury { Id = 130, Name = resolved.ResolvedInjuryText, Category = InjuryCategory.Hero, RollRange = "99" };
        var henchmanNamesake = new Injury { Id = 131, Name = resolved.ResolvedInjuryText, Category = InjuryCategory.Henchman, RollRange = "98" };

        var (_, hero) = Projected("22", [henchmanNamesake, byName]);

        Assert.Equal([byName.Id], DraftOf(hero).InjuryIds);
    }

    [Fact]
    public void Draft_MainRoll_TheRollWinsOverANamesake()
    {
        var resolved = Row(Hero());
        resolved.IsOutOfAction = true;
        resolved.ManualRoll = "22";
        var namesake = new Injury { Id = 130, Name = resolved.ResolvedInjuryText, Category = InjuryCategory.Hero, RollRange = "99" };

        var (_, hero) = Projected("22", [namesake, .. DraftInjuries]);

        Assert.Equal([LegWound.Id], DraftOf(hero).InjuryIds);
    }

    [Fact]
    public void Draft_MainRoll_Robbed_LosesEquipment()
    {
        var (_, hero) = Projected("36");

        Assert.Empty(DraftOf(hero).Equipment);
    }

    [Fact]
    public void Draft_MainRoll66_ExperienceLeftToTheExperienceStage()
    {
        var (_, hero) = Projected("66");

        Assert.Equal(5, DraftOf(hero).Experience);
    }

    [Theory]
    [InlineData(false, "", false)]
    [InlineData(true, "", false)]
    [InlineData(true, "20", true)]
    public void Draft_Captured_KeepsEquipmentOnlyIfRansomed(bool ransomed, string amount, bool keeps)
    {
        var (row, hero) = Projected("61");
        row.IsRansomed = ransomed;
        row.RansomAmount = amount;

        var draft = DraftOf(hero);

        Assert.Equal(keeps ? 1 : 0, draft.Equipment.Count);
        Assert.Equal([CapturedInjury.Id], draft.InjuryIds);
    }

    [Fact]
    public void Draft_PitFightLost_RerollNotYetMade_NothingMore()
    {
        var (_, hero) = Projected("65");

        Assert.Equal([Pits.Id], DraftOf(hero).InjuryIds);
        Assert.Single(DraftOf(hero).Equipment);
    }

    [Fact]
    public void Draft_PitFightLost_Reroll66_ExperienceAndStripped()
    {
        var (row, hero) = Projected("65");
        row.SoldToPitsRerollRoll.Single().ManualRoll = "66";

        var draft = DraftOf(hero);

        Assert.Equal([Pits.Id, Survives.Id], draft.InjuryIds);
        Assert.Equal(6, draft.Experience);
        Assert.Empty(draft.Equipment);
    }

    [Fact]
    public void Draft_PitFightLost_RerollDeath_EquipmentKept()
    {
        var (row, hero) = Projected("65");
        row.SoldToPitsRerollRoll.Single().ManualRoll = "12";

        Assert.Single(DraftOf(hero).Equipment);
    }

    [Theory]
    [InlineData(true, "10", 1)]
    [InlineData(false, "", 0)]
    public void Draft_PitFightLost_RerollCaptured_KeepsEquipmentOnlyIfRansomed(bool ransomed, string amount, int kept)
    {
        var (row, hero) = Projected("65");
        var reroll = row.SoldToPitsRerollRoll.Single();
        reroll.ManualRoll = "61";
        reroll.IsRansomed = ransomed;
        reroll.RansomAmount = amount;

        Assert.Equal(kept, DraftOf(hero).Equipment.Count);
    }

    [Fact]
    public void Draft_SubRolls_EachRecorded_66NotCountedHere()
    {
        var (_, hero) = ProjectedSubRolls("22", "66");

        var draft = DraftOf(hero);

        Assert.Equal([Multiple.Id, LegWound.Id, Survives.Id], draft.InjuryIds);
        Assert.Equal(5, draft.Experience);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void Draft_SubRolls_SecondEye_NoSecondPenalty()
    {
        var (_, hero) = ProjectedSubRolls("31", "31");

        Assert.Equal(2, DraftOf(hero).Profile.BallisticSkill);
    }

    [Fact]
    public void Draft_SubRolls_AnotherInjuryThenAnEye_StillAPenalty()
    {
        var (_, hero) = ProjectedSubRolls("22", "31");

        var draft = DraftOf(hero);

        Assert.Equal((3, 2), (draft.Profile.Movement, draft.Profile.BallisticSkill));
    }

    [Theory]
    [InlineData(false, "", 0)]
    [InlineData(true, "", 0)]
    [InlineData(true, "15", 1)]
    public void Draft_SubRollCaptured_KeepsEquipmentOnlyIfRansomed(bool ransomed, string amount, int kept)
    {
        var (row, hero) = ProjectedSubRolls("61");
        row.MultipleInjuryRolls[0].IsRansomed = ransomed;
        row.MultipleInjuryRolls[0].RansomAmount = amount;

        Assert.Equal(kept, DraftOf(hero).Equipment.Count);
    }

    [Fact]
    public void Draft_SubRollDeath_NothingElseApplied()
    {
        var (_, hero) = ProjectedSubRolls("12");

        var draft = DraftOf(hero);

        Assert.Equal([Multiple.Id, DeadInjury.Id], draft.InjuryIds);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void Draft_SubRollPitFightWon_Experience()
    {
        var (row, hero) = ProjectedSubRolls("65");
        row.MultipleInjuryRolls[0].WonPitFight = true;

        var draft = DraftOf(hero);

        Assert.Equal(5 + InjuryService.PitFightWinExperience, draft.Experience);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void Draft_SubRollPitFightLost_Reroll66_ExperienceAndStripped()
    {
        var (row, hero) = ProjectedSubRolls("65");
        row.MultipleInjuryRolls[0].SoldToPitsRerollRoll.Single().ManualRoll = "66";

        var draft = DraftOf(hero);

        Assert.Equal([Multiple.Id, Pits.Id, Survives.Id], draft.InjuryIds);
        Assert.Equal(6, draft.Experience);
        Assert.Empty(draft.Equipment);
    }

    [Fact]
    public void Draft_SubRollPitFightLost_RerollNotYetMade_NothingMore()
    {
        var (_, hero) = ProjectedSubRolls("65");

        Assert.Equal([Multiple.Id, Pits.Id], DraftOf(hero).InjuryIds);
        Assert.Single(DraftOf(hero).Equipment);
    }

    [Fact]
    public void Draft_SubRollPitFightLost_RerollDeath_EquipmentKept()
    {
        var (row, hero) = ProjectedSubRolls("65");
        row.MultipleInjuryRolls[0].SoldToPitsRerollRoll.Single().ManualRoll = "13";

        Assert.Single(DraftOf(hero).Equipment);
    }

    [Fact]
    public void Draft_SubRollNotYetMade_Skipped()
    {
        var (row, hero) = Projected("16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[1].ManualRoll = "36";

        var draft = DraftOf(hero);

        Assert.Equal([Multiple.Id, Robbed.Id], draft.InjuryIds);
        Assert.Empty(draft.Equipment);
    }
}

using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Ce que les Blessures d'un Héros changent de lui dans le brouillon : blessures, caractéristiques, équipement
/// perdu, XP d'un combat de gladiateur gagné ou d'une relance tombée sur 66.</summary>
[Collection(AppTextCollection.Name)]
public class InjuryDraftProjectionTests
{
    private static readonly Injury Dead = new() { Id = 100, Name = "Mort", Category = InjuryCategory.Hero, RollRange = "11-15" };
    private static readonly Injury Multiple = new() { Id = 101, Name = "Blessures multiples", Category = InjuryCategory.Hero, RollRange = "16, 21" };
    private static readonly Injury LegWound = new() { Id = 102, Name = "Blessure à la jambe", Category = InjuryCategory.Hero, RollRange = "22" };
    private static readonly Injury Eye = new() { Id = 103, Name = "Œil crevé", Category = InjuryCategory.Hero, RollRange = "31" };
    private static readonly Injury Robbed = new() { Id = 104, Name = "Dépouillé", Category = InjuryCategory.Hero, RollRange = "36" };
    private static readonly Injury Recovery = new() { Id = 105, Name = "Rétablissement complet", Category = InjuryCategory.Hero, RollRange = "41-55" };
    private static readonly Injury Captured = new() { Id = 106, Name = "Capturé", Category = InjuryCategory.Hero, RollRange = "61" };
    private static readonly Injury Pits = new() { Id = 107, Name = "Vendu aux arènes", Category = InjuryCategory.Hero, RollRange = "65" };
    private static readonly Injury Survives = new() { Id = 108, Name = "Survit contre toute attente", Category = InjuryCategory.Hero, RollRange = "66" };
    private static readonly Injury[] Catalog = [Dead, Multiple, LegWound, Eye, Robbed, Recovery, Captured, Pits, Survives];

    private static ILocalizer Loc => AppText.Instance;

    private static Warrior Hero() => new()
    {
        Id = 21,
        Name = "Hans",
        IsHero = true,
        Experience = 5,
        Movement = 4,
        BallisticSkill = 3,
        Equipment = [new WarriorEquipment { Id = 501, Item = new EquipmentItem { Id = 1, Name = "Épée" } }],
    };

    private static WarriorOutcomeRow Injured(string roll, IReadOnlyList<Injury>? catalog = null)
    {
        var row = new WarriorOutcomeRow(Loc, Hero(), "Capitaine", true, injuryCatalog: catalog ?? Catalog) { IsOutOfAction = true };
        row.ManualRoll = roll;
        return row;
    }

    private static WarriorOutcomeRow WithSubRolls(params string[] rolls)
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = rolls.Length.ToString();
        for (var i = 0; i < rolls.Length; i++) row.MultipleInjuryRolls[i].ManualRoll = rolls[i];
        return row;
    }

    private static WarriorDraft Project(WarriorOutcomeRow row, IReadOnlyList<Injury>? catalog = null) =>
        InjuryDraftProjection.Apply(row, WarriorDraft.From(row.Warrior), catalog ?? Catalog);

    [Fact]
    public void Henchmen_Unchanged()
    {
        var group = new Warrior { Id = 22, Name = "Gardes", HeadCount = 2 };
        var row = new WarriorOutcomeRow(Loc, group, "Gardes", true, injuryCatalog: Catalog) { OutOfActionCount = 1 };
        row.FigureInjuryRolls[0].ManualRoll = "1";
        var before = WarriorDraft.From(group);

        Assert.Same(before, InjuryDraftProjection.Apply(row, before, Catalog));
    }

    [Fact]
    public void MainRoll_InjuryAndPenalty()
    {
        var draft = Project(Injured("22"));

        Assert.Equal([LegWound.Id], draft.InjuryIds);
        Assert.Equal(3, draft.Profile.Movement);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void MainRoll_OutOfTheCatalogRanges_FoundByName()
    {
        var renamed = Injured("22").ResolvedInjuryText;
        var byName = new Injury { Id = 120, Name = renamed, Category = InjuryCategory.Hero, RollRange = "99" };
        var henchmanNamesake = new Injury { Id = 121, Name = renamed, Category = InjuryCategory.Henchman, RollRange = "98" };
        IReadOnlyList<Injury> catalog = [henchmanNamesake, byName];

        Assert.Equal([byName.Id], Project(Injured("22", catalog), catalog).InjuryIds);
    }

    [Fact]
    public void MainRoll_TheRollWinsOverANamesake()
    {
        var row = Injured("22");
        var namesake = new Injury { Id = 120, Name = row.ResolvedInjuryText, Category = InjuryCategory.Hero, RollRange = "99" };
        IReadOnlyList<Injury> catalog = [namesake, .. Catalog];

        Assert.Equal([LegWound.Id], Project(row, catalog).InjuryIds);
    }

    [Fact]
    public void MainRoll_Robbed_LosesEquipment()
    {
        Assert.Empty(Project(Injured("36")).Equipment);
    }

    [Fact]
    public void MainRoll_66_ExperienceLeftToTheExperienceStage()
    {
        Assert.Equal(5, Project(Injured("66")).Experience);
    }

    [Theory]
    [InlineData(false, "", false)]
    [InlineData(true, "", false)]
    [InlineData(true, "20", true)]
    public void Captured_KeepsEquipmentOnlyIfRansomed(bool ransomed, string amount, bool keeps)
    {
        var row = Injured("61");
        row.IsRansomed = ransomed;
        row.RansomAmount = amount;

        var draft = Project(row);

        Assert.Equal(keeps ? 1 : 0, draft.Equipment.Count);
        Assert.Equal([Captured.Id], draft.InjuryIds);
    }

    [Fact]
    public void PitFightWon_Experience()
    {
        var row = Injured("65");
        row.WonPitFight = true;

        var draft = Project(row);

        Assert.Equal(5 + InjuryService.PitFightWinExperience, draft.Experience);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void PitFightLost_RerollNotYetMade_NothingMore()
    {
        var draft = Project(Injured("65"));

        Assert.Equal([Pits.Id], draft.InjuryIds);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void PitFightLost_Reroll66_ExperienceAndStripped()
    {
        var row = Injured("65");
        row.SoldToPitsRerollRoll.Single().ManualRoll = "66";

        var draft = Project(row);

        Assert.Equal([Pits.Id, Survives.Id], draft.InjuryIds);
        Assert.Equal(6, draft.Experience);
        Assert.Empty(draft.Equipment);
    }

    [Fact]
    public void PitFightLost_RerollDeath_EquipmentKept()
    {
        var row = Injured("65");
        row.SoldToPitsRerollRoll.Single().ManualRoll = "12";

        Assert.Single(Project(row).Equipment);
    }

    [Theory]
    [InlineData(true, "10", 1)]
    [InlineData(false, "", 0)]
    public void PitFightLost_RerollCaptured_KeepsEquipmentOnlyIfRansomed(bool ransomed, string amount, int kept)
    {
        var row = Injured("65");
        var reroll = row.SoldToPitsRerollRoll.Single();
        reroll.ManualRoll = "61";
        reroll.IsRansomed = ransomed;
        reroll.RansomAmount = amount;

        Assert.Equal(kept, Project(row).Equipment.Count);
    }

    [Fact]
    public void SubRolls_EachRecorded_66NotCountedHere()
    {
        var draft = Project(WithSubRolls("22", "66"));

        Assert.Equal([Multiple.Id, LegWound.Id, Survives.Id], draft.InjuryIds);
        Assert.Equal(5, draft.Experience);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void SubRolls_SecondEye_ForcesRetirementWithoutAnotherPenalty()
    {
        var draft = Project(WithSubRolls("31", "31"));

        Assert.Equal(2, draft.Profile.BallisticSkill);
    }

    [Fact]
    public void SubRolls_AnotherInjuryThenAnEye_StillAPenalty()
    {
        var draft = Project(WithSubRolls("22", "31"));

        Assert.Equal((3, 2), (draft.Profile.Movement, draft.Profile.BallisticSkill));
    }

    [Theory]
    [InlineData(false, "", 0)]
    [InlineData(true, "", 0)]
    [InlineData(true, "15", 1)]
    public void SubRollCaptured_KeepsEquipmentOnlyIfRansomed(bool ransomed, string amount, int kept)
    {
        var row = WithSubRolls("61");
        row.MultipleInjuryRolls[0].IsRansomed = ransomed;
        row.MultipleInjuryRolls[0].RansomAmount = amount;

        Assert.Equal(kept, Project(row).Equipment.Count);
    }

    [Fact]
    public void SubRollDeath_NothingElseApplied()
    {
        var draft = Project(WithSubRolls("12"));

        Assert.Equal([Multiple.Id, Dead.Id], draft.InjuryIds);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void SubRollPitFightWon_Experience()
    {
        var row = WithSubRolls("65");
        row.MultipleInjuryRolls[0].WonPitFight = true;

        var draft = Project(row);

        Assert.Equal(5 + InjuryService.PitFightWinExperience, draft.Experience);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void SubRollPitFightLost_Reroll66_ExperienceAndStripped()
    {
        var row = WithSubRolls("65");
        row.MultipleInjuryRolls[0].SoldToPitsRerollRoll.Single().ManualRoll = "66";

        var draft = Project(row);

        Assert.Equal([Multiple.Id, Pits.Id, Survives.Id], draft.InjuryIds);
        Assert.Equal(6, draft.Experience);
        Assert.Empty(draft.Equipment);
    }

    [Fact]
    public void SubRollPitFightLost_RerollNotYetMade_NothingMore()
    {
        var draft = Project(WithSubRolls("65"));

        Assert.Equal([Multiple.Id, Pits.Id], draft.InjuryIds);
        Assert.Single(draft.Equipment);
    }

    [Fact]
    public void SubRollPitFightLost_RerollDeath_EquipmentKept()
    {
        var row = WithSubRolls("65");
        row.MultipleInjuryRolls[0].SoldToPitsRerollRoll.Single().ManualRoll = "13";

        Assert.Single(Project(row).Equipment);
    }

    [Fact]
    public void SubRollNotYetMade_Skipped()
    {
        var row = Injured("16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[1].ManualRoll = "36";

        var draft = Project(row);

        Assert.Equal([Multiple.Id, Robbed.Id], draft.InjuryIds);
        Assert.Empty(draft.Equipment);
    }
}

using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Statut d'un Héros qui survit à ses Blessures dans le brouillon : la relance d'un combat de gladiateur perdu
/// au jet principal se lit sans sa branche, comme l'écriture ; celle d'un sous-jet, avec.</summary>
public partial class InjuryStepsViewModelTests
{
    private (WarriorOutcomeRow Row, Warrior Hero) PitFightLost(string reroll, string branch)
    {
        var hero = Hero();
        var (row, _) = Injured(hero, "65");
        var entry = row.SoldToPitsRerollRoll.Single();
        entry.ManualRoll = reroll;
        entry.InjuryBranchSubRoll = branch;
        return (row, hero);
    }

    [Fact]
    public void Status_MainPitFightReroll_ReadWithoutItsBranch()
    {
        var (_, hero) = PitFightLost("23", "3");

        Assert.Equal(WarriorStatus.Active, DraftOf(hero).Status);
    }

    [Fact]
    public void Status_MainPitFightReroll_MissingGames()
    {
        var (_, hero) = PitFightLost("35", "");

        Assert.Equal(WarriorStatus.Sick, DraftOf(hero).Status);
    }

    [Fact]
    public void Status_SubRollBranch_MissesTheNextGame()
    {
        var (row, _, _) = SubRolled("23");
        row.MultipleInjuryRolls[0].InjuryBranchSubRoll = "3";

        Assert.Equal(WarriorStatus.Sick, DraftOf(row.Warrior).Status);
    }

    [Fact]
    public void Status_SubRollPitFightReroll_ReadWithItsBranch()
    {
        var (row, sub, _) = SubRolled("65");
        var reroll = sub.SoldToPitsRerollRoll.Single();
        reroll.ManualRoll = "23";
        reroll.InjuryBranchSubRoll = "3";

        Assert.Equal(WarriorStatus.Sick, DraftOf(row.Warrior).Status);
    }
}

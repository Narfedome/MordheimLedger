using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Guerriers du brouillon : chaque ligne de l'étape Blessures/Expérience y publie le statut, l'effectif et
/// l'XP de la bataille de son guerrier.</summary>
[Collection(AppTextCollection.Name)]
public class EndOfGameSessionWarriorTests
{
    private static Warrior Hero() => new() { Id = 21, Name = "Hans", IsHero = true, Experience = 5 };

    private static Warrior Henchmen() => new() { Id = 22, Name = "Gardes", Experience = 2, HeadCount = 3 };

    private static (EndOfGameSession Session, WarriorOutcomeRow Row) SessionWith(Warrior warrior)
    {
        var session = new EndOfGameSession(new WarbandSnapshot(7, 100, 0, new List<ReserveLine>())
        {
            Warriors = [WarriorDraft.From(warrior)],
        });
        var row = new WarriorOutcomeRow(AppText.Instance, warrior, "Capitaine", gainsExperience: true);
        foreach (var contributor in row.Contributors) session.Register(contributor);
        return (session, row);
    }

    [Fact]
    public void Draft_AfterExperience_HasBattleExperience()
    {
        var (session, row) = SessionWith(Hero());

        row.ExperienceGainedText = "3";

        Assert.Equal(5, session.Draft(DraftStage.AfterInjuries).Warriors.Single().Experience);
        Assert.Equal(8, session.Draft(DraftStage.AfterExperience).Warriors.Single().Experience);
    }

    [Fact]
    public void Draft_SurvivesAgainstTheOdds_AddsItsExperience()
    {
        var (session, row) = SessionWith(Hero());
        row.ExperienceGainedText = "3";
        row.IsOutOfAction = true;

        row.ManualRoll = "66";

        Assert.Equal(9, session.Draft(DraftStage.Final).Warriors.Single().Experience);
    }

    [Fact]
    public void Draft_HeroKilledThenRevived_KeepsDecisions()
    {
        var (session, row) = SessionWith(Hero());
        row.ExperienceGainedText = "3";
        row.IsOutOfAction = true;
        row.ManualRoll = "11";
        var killed = session.Draft(DraftStage.Final).Warriors.Single();

        row.ManualRoll = "41";
        var revived = session.Draft(DraftStage.Final).Warriors.Single();

        Assert.Equal((WarriorStatus.Dead, 5), (killed.Status, killed.Experience));
        Assert.Equal((WarriorStatus.Active, 8), (revived.Status, revived.Experience));
    }

    [Fact]
    public void Draft_AfterInjuries_HenchmanFigureKilled_LowersHeadCount()
    {
        var (session, row) = SessionWith(Henchmen());
        row.OutOfActionCount = 1;

        row.FigureInjuryRolls.Single().ManualRoll = "1";

        var group = session.Draft(DraftStage.AfterInjuries).Warriors.Single();
        Assert.Equal(3, session.Draft(DraftStage.Opening).Warriors.Single().HeadCount);
        Assert.Equal((WarriorStatus.Active, 2), (group.Status, group.HeadCount));
    }

    [Fact]
    public void Draft_AfterInjuries_WholeGroupKilled_IsDeadWithItsLastHeadCount()
    {
        var (session, row) = SessionWith(Henchmen());
        row.OutOfActionCount = 3;

        foreach (var figure in row.FigureInjuryRolls) figure.ManualRoll = "1";

        var group = session.Draft(DraftStage.AfterInjuries).Warriors.Single();
        Assert.Equal((WarriorStatus.Dead, 3), (group.Status, group.HeadCount));
    }

    [Fact]
    public void Draft_NeverMutatesOpeningWarriors()
    {
        var (session, row) = SessionWith(Hero());
        row.ExperienceGainedText = "3";

        session.Draft(DraftStage.Final);

        Assert.Equal(5, session.Opening.Warriors.Single().Experience);
    }
}

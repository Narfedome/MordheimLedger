using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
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

    private static WarriorStatus StatusAfterInjuries(EndOfGameSession session) =>
        session.Draft(DraftStage.AfterInjuries).Warriors.Single().Status;

    private static WarriorOutcomeRow OutOfAction(WarriorOutcomeRow row, string roll)
    {
        row.IsOutOfAction = true;
        row.ManualRoll = roll;
        return row;
    }

    [Theory]
    [InlineData("35", WarriorStatus.Sick)]
    [InlineData("41", WarriorStatus.Active)]
    public void Draft_AfterInjuries_DeepWoundIsSick_FullRecoveryStaysActive(string roll, WarriorStatus expected)
    {
        var (session, row) = SessionWith(Hero());

        OutOfAction(row, roll);

        Assert.Equal(expected, StatusAfterInjuries(session));
    }

    [Theory]
    [InlineData("4", WarriorStatus.Sick)]
    [InlineData("1", WarriorStatus.Active)]
    public void Draft_AfterInjuries_ArmWound_LightBranchIsSick(string branch, WarriorStatus expected)
    {
        var (session, row) = SessionWith(Hero());

        OutOfAction(row, "23").InjuryBranchSubRoll = branch;

        Assert.Equal(expected, StatusAfterInjuries(session));
    }

    [Fact]
    public void Draft_AfterInjuries_SecondEyeLost_IsRetired()
    {
        var hero = Hero();
        hero.Injuries.Add(new WarriorInjury { Item = new Injury { Id = 9, Name = "Borgne", RollRange = "31" } });
        var (session, row) = SessionWith(hero);

        OutOfAction(row, "31");

        Assert.Equal(WarriorStatus.Retired, StatusAfterInjuries(session));
    }

    [Fact]
    public void Draft_AfterInjuries_BothEyesLostInMultipleInjuries_IsRetired()
    {
        var (session, row) = SessionWith(Hero());
        OutOfAction(row, "16").MultipleInjuryCountRoll = "2";

        row.MultipleInjuryRolls[0].ManualRoll = "31";
        Assert.Equal(WarriorStatus.Active, StatusAfterInjuries(session));
        row.MultipleInjuryRolls[1].ManualRoll = "31";

        Assert.Equal(WarriorStatus.Retired, StatusAfterInjuries(session));
    }

    [Fact]
    public void Draft_AfterInjuries_LostPitFightRerollDeepWound_IsSick()
    {
        var (session, row) = SessionWith(Hero());

        OutOfAction(row, "65").SoldToPitsRerollRoll.Single().ManualRoll = "35";

        Assert.Equal(WarriorStatus.Sick, StatusAfterInjuries(session));
    }

    [Theory]
    [InlineData(true, WarriorStatus.Active)]
    [InlineData(false, WarriorStatus.Dead)]
    public void Draft_AfterInjuries_Captured_DeadUnlessRansomed(bool ransomed, WarriorStatus expected)
    {
        var (session, row) = SessionWith(Hero());
        OutOfAction(row, "61");

        row.IsRansomed = ransomed;
        row.RansomAmount = "30";

        Assert.Equal(expected, StatusAfterInjuries(session));
    }

    [Fact]
    public void Decisions_NotifyTheSessionDraft()
    {
        var hero = Hero();
        var session = new EndOfGameSession(new WarbandSnapshot(7, 100, 0, new List<ReserveLine>()) { Warriors = [WarriorDraft.From(hero)] });
        var row = new WarriorOutcomeRow(AppText.Instance, hero, "Capitaine", gainsExperience: true);
        row.RegisterIn(session);
        var changes = new List<string?>();
        session.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        row.ExperienceGainedText = "3";
        Assert.Contains(nameof(EndOfGameSession.Draft), changes);
        changes.Clear();
        row.IsOutOfAction = true;
        row.ManualRoll = "23";
        changes.Clear();
        row.InjuryBranchSubRoll = "4";

        Assert.Contains(nameof(EndOfGameSession.Draft), changes);
        Assert.Equal(WarriorStatus.Sick, StatusAfterInjuries(session));
        Assert.Equal(8, session.Draft(DraftStage.AfterExperience).Warriors.Single().Experience);
    }

    [Fact]
    public void Draft_KilledAtExploration_KeepsItsExperienceUntilFinal()
    {
        var (session, row) = SessionWith(Hero());
        row.ExperienceGainedText = "3";

        row.IsKilledByExploration = true;

        var afterExperience = session.Draft(DraftStage.AfterExperience).Warriors.Single();
        var final = session.Draft(DraftStage.Final).Warriors.Single();
        Assert.Equal((WarriorStatus.Active, 8), (afterExperience.Status, afterExperience.Experience));
        Assert.Equal((WarriorStatus.Dead, 5), (final.Status, final.Experience));
    }

    /// <summary>Le statut Mort du duel perdu est posé par les Mercenaires (MercenaryStepsViewModel) ; la ligne retire
    /// seulement l'XP de la bataille.</summary>
    [Fact]
    public void Draft_KilledInDuel_LosesItsBattleExperienceAtFinal()
    {
        var (session, row) = SessionWith(Hero());
        row.ExperienceGainedText = "3";

        row.IsKilledInDuel = true;

        Assert.Equal(8, session.Draft(DraftStage.AfterExperience).Warriors.Single().Experience);
        Assert.Equal((WarriorStatus.Active, 5), (session.Draft(DraftStage.Final).Warriors.Single().Status, session.Draft(DraftStage.Final).Warriors.Single().Experience));
    }
}

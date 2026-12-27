using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Cartes Blessure et combat de gladiateur : chaque saisie visible bloque Suivant tant qu'elle manque ; jets
/// lancés pour le joueur, cible d'une Rancune, bilan des blessures.</summary>
public partial class InjuryStepsViewModelTests
{
    private (WarriorOutcomeRow Row, InjurySubRollEntry Sub, InjuryStepsViewModel Vm) SubRolled(string subRoll)
    {
        var row = Row(Hero());
        var vm = Open([row]);
        row.IsOutOfAction = true;
        row.ManualRoll = "16";
        row.MultipleInjuryCountRoll = "1";
        row.MultipleInjuryRolls[0].ManualRoll = subRoll;
        return (row, row.MultipleInjuryRolls[0], vm);
    }

    private string RollRequired => Loc["EndOfGameRollRequired"];

    [Fact]
    public void CanGoNext_FreeOutsideTheCaptives()
    {
        var vm = Open([Row(Hero())]);

        Assert.True(vm.CanGoNext(StepKind.Injury));
        Assert.True(vm.CanGoNext(StepKind.Captives));
    }

    [Fact]
    public void Injury_SubRollMissing_Blocks()
    {
        var row = Row(Hero());
        var vm = Open([row]);
        row.IsOutOfAction = true;
        row.ManualRoll = "16";
        row.MultipleInjuryCountRoll = "1";

        Assert.False(vm.CanGoNextOnInjury(row));
        Assert.Equal(RollRequired, row.MultipleInjuryRolls[0].RollError);
    }

    [Fact]
    public void Injury_SubRollDeepWound_Required()
    {
        var (row, sub, vm) = SubRolled("35");

        var blocked = vm.CanGoNextOnInjury(row);
        var error = sub.DeepWoundRollError;
        sub.DeepWoundSubRoll = "2";

        Assert.False(blocked);
        Assert.Equal(RollRequired, error);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Injury_SubRollRansom_AmountRequiredOnlyIfRansomed()
    {
        var (row, sub, vm) = SubRolled("61");
        var lost = vm.CanGoNextOnInjury(row);
        sub.IsRansomed = true;

        var blocked = vm.CanGoNextOnInjury(row);
        var error = sub.CapturedChoiceError;
        sub.RansomAmount = "10";

        Assert.True(lost);
        Assert.False(blocked);
        Assert.Equal(RollRequired, error);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Injury_SubRollHatred_ScopeThenTarget()
    {
        var (row, sub, vm) = SubRolled("56");

        var noScope = (vm.CanGoNextOnInjury(row), sub.HatredRollError);
        sub.HatredSubRoll = "5";
        var noTarget = (vm.CanGoNextOnInjury(row), sub.HatredRollError);
        sub.HatredTargetFreeTextInput = "Les Rats";

        Assert.Equal((false, RollRequired), noScope);
        Assert.Equal((false, Loc["EndOfGameHatredTargetRequired"]), noTarget);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Injury_SubRollBranch_Required()
    {
        var (row, sub, vm) = SubRolled("23");

        var blocked = (vm.CanGoNextOnInjury(row), sub.InjuryBranchRollError);
        sub.InjuryBranchSubRoll = "4";

        Assert.Equal((false, RollRequired), blocked);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Injury_Hatred_ScopeThenTarget()
    {
        var (row, vm) = Injured(Hero(), "56");

        var noScope = (vm.CanGoNextOnInjury(row), row.HatredRollError);
        row.HatredSubRoll = "6";
        var noTarget = (vm.CanGoNextOnInjury(row), row.HatredRollError);
        row.SetHatredTarget(new WarbandArchetype { Id = 2, Name = "Nains" });

        Assert.Equal((false, RollRequired), noScope);
        Assert.Equal((false, Loc["EndOfGameHatredTargetRequired"]), noTarget);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Injury_Branch_Required()
    {
        var (row, vm) = Injured(Hero(), "25");

        var blocked = (vm.CanGoNextOnInjury(row), row.InjuryBranchRollError);
        row.InjuryBranchSubRoll = "1";

        Assert.Equal((false, RollRequired), blocked);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Injury_DeepWound_Required()
    {
        var (row, vm) = Injured(Hero(), "35");

        var blocked = (vm.CanGoNextOnInjury(row), row.DeepWoundRollError);
        row.DeepWoundSubRoll = "3";

        Assert.Equal((false, RollRequired), blocked);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Injury_Ransom_AmountRequiredOnlyIfRansomed()
    {
        var (row, vm) = Injured(Hero(), "61");
        var lost = vm.CanGoNextOnInjury(row);
        row.IsRansomed = true;

        var blocked = (vm.CanGoNextOnInjury(row), row.CapturedChoiceError);
        row.RansomAmount = "0";

        Assert.True(lost);
        Assert.Equal((false, RollRequired), blocked);
        Assert.True(vm.CanGoNextOnInjury(row));
    }

    [Fact]
    public void Injury_HenchmenFigures_EachMissingRollBlocks()
    {
        var row = Row(Henchmen());
        var vm = Open([row]);
        row.OutOfActionCount = 2;

        Assert.False(vm.CanGoNextOnInjury(row));
        Assert.All(row.FigureInjuryRolls, f => Assert.Equal(RollRequired, f.RollError));
    }

    [Fact]
    public void Injury_ConnectedCapture_CaptorToChoose()
    {
        Connect();
        _connected.Players = [.. _connected.Players, new ConnectedPlayer("p3", "Léa", "Les Nains")];
        var (row, vm) = Injured(Hero(), "61");

        Assert.False(vm.CanGoNextOnInjury(row));
        Assert.Equal(Loc["ConnectedCaptureChooseCaptor"], row.CapturedChoiceError);
        Assert.Empty(_connected.Sent);
    }

    // --- Combat de gladiateur ------------------------------------------------------------------------------------------

    [Fact]
    public void PitFight_NothingToCheckWithoutAFight()
    {
        var vm = Open([Row(Hero())]);

        Assert.True(vm.CanGoNextOnPitFight(null));
    }

    [Fact]
    public void PitFight_RerollResolved_Passes()
    {
        var (row, vm) = Injured(Hero(), "65");

        row.SoldToPitsRerollRoll.Single().ManualRoll = "41";

        Assert.True(vm.CanGoNextOnPitFight(row));
    }

    [Fact]
    public void PitFight_RerollDeepWound_Required()
    {
        var (row, vm) = Injured(Hero(), "65");
        var reroll = row.SoldToPitsRerollRoll.Single();
        reroll.ManualRoll = "35";

        var blocked = (vm.CanGoNextOnPitFight(row), reroll.DeepWoundRollError);
        reroll.DeepWoundSubRoll = "1";

        Assert.Equal((false, RollRequired), blocked);
        Assert.True(vm.CanGoNextOnPitFight(row));
    }

    [Fact]
    public void PitFight_RerollRansom_AmountRequiredOnlyIfRansomed()
    {
        var (row, vm) = Injured(Hero(), "65");
        var reroll = row.SoldToPitsRerollRoll.Single();
        reroll.ManualRoll = "61";
        var lost = vm.CanGoNextOnPitFight(row);
        reroll.IsRansomed = true;

        var blocked = (vm.CanGoNextOnPitFight(row), reroll.CapturedChoiceError);
        reroll.RansomAmount = "5";

        Assert.True(lost);
        Assert.Equal((false, RollRequired), blocked);
        Assert.True(vm.CanGoNextOnPitFight(row));
    }

    // --- Jets lancés pour le joueur -------------------------------------------------------------------------------------

    [Fact]
    public void AutoRoll_D66ForAHero_D6ForHenchmen()
    {
        var hero = Row(Hero());
        var group = Row(Henchmen());
        var vm = Open([hero, group]);
        group.OutOfActionCount = 1;

        for (var i = 0; i < 20; i++)
        {
            vm.AutoRollCommand.Execute(hero);
            vm.AutoRollCommand.Execute(group);
            vm.AutoRollSubInjuryCommand.Execute(group.FigureInjuryRolls[0]);
            Assert.Matches("^[1-6][1-6]$", hero.ManualRoll);
            Assert.Matches("^[1-6]$", group.ManualRoll);
            Assert.Matches("^[1-6]$", group.FigureInjuryRolls[0].ManualRoll);
        }
    }

    [Fact]
    public void AutoRoll_SubRollsOfAHero()
    {
        var (row, sub, vm) = SubRolled("22");

        vm.AutoRollSubInjuryCommand.Execute(sub);
        vm.AutoRollMultipleInjuryCountCommand.Execute(row);
        vm.AutoRollHatredCommand.Execute(row);
        vm.AutoRollInjuryBranchCommand.Execute(row);
        vm.AutoRollDeepWoundCommand.Execute(row);
        var newSub = row.MultipleInjuryRolls[0];
        vm.AutoRollSubDeepWoundCommand.Execute(newSub);
        vm.AutoRollSubHatredCommand.Execute(newSub);
        vm.AutoRollSubInjuryBranchCommand.Execute(newSub);

        Assert.Matches("^[1-6][1-6]$", sub.ManualRoll);
        Assert.Matches("^[1-6]$", row.MultipleInjuryCountRoll);
        Assert.Matches("^[1-6]$", row.HatredSubRoll);
        Assert.Matches("^[1-6]$", row.InjuryBranchSubRoll);
        Assert.Matches("^[1-3]$", row.DeepWoundSubRoll);
        Assert.Matches("^[1-3]$", newSub.DeepWoundSubRoll);
        Assert.Matches("^[1-6]$", newSub.HatredSubRoll);
        Assert.Matches("^[1-6]$", newSub.InjuryBranchSubRoll);
    }

    // --- Rancune : type de bande ---------------------------------------------------------------------------------------

    [Fact]
    public async Task PickHatredWarbandArchetype_ListFollowsTheLanguageAtTheClick()
    {
        var text = AppText.Instance;
        var previous = text.Language;
        try
        {
            text.Language = "fr";
            var row = Row(Hero());
            var vm = Open([row], new InjuryCatalog(Injuries,
                language => Task.FromResult<IReadOnlyList<WarbandArchetype>>([new WarbandArchetype { Id = 3, Name = language == "en" ? "Skaven" : "Skavens" }]),
                null, false, false));
            IReadOnlyList<string>? shown = null;
            _dialogs.ActionSheetChoice = options => { shown = options; return 0; };

            text.Language = "en";
            await vm.PickHatredWarbandArchetypeCommand.ExecuteAsync(row);

            Assert.Equal(["Skaven"], shown);
            Assert.Equal("Skaven", row.HatredTargetWarbandArchetype!.Name);
        }
        finally
        {
            text.Language = previous;
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public async Task PickHatredWarbandArchetype_CancelledOrOutOfRange_NothingSet(int choice)
    {
        var row = Row(Hero());
        var vm = Open([row], new InjuryCatalog(Injuries, Archetypes(new WarbandArchetype { Id = 2, Name = "Nains" }, new WarbandArchetype { Id = 3, Name = "Skavens" }),
            null, false, false));
        _dialogs.ActionSheetChoice = _ => choice;

        await vm.PickHatredWarbandArchetypeCommand.ExecuteAsync(row);

        Assert.Null(row.HatredTargetWarbandArchetype);
    }

    [Fact]
    public async Task PickSubHatredWarbandArchetype_FirstChoice()
    {
        var dwarfs = new WarbandArchetype { Id = 2, Name = "Nains" };
        var (row, sub, _) = SubRolled("56");
        var vm = Open([row], new InjuryCatalog(Injuries, Archetypes(dwarfs), null, false, false));
        _dialogs.ActionSheetChoice = options => options.ToList().IndexOf("Nains");

        await vm.PickSubHatredWarbandArchetypeCommand.ExecuteAsync(sub);

        Assert.Same(dwarfs, sub.HatredTargetWarbandArchetype);
    }

    [Fact]
    public void RemoveHatredArchetype_OnlyWhereItIsTheTarget()
    {
        var rats = new WarbandArchetype { Id = 3, Name = "Skavens" };
        var dwarfs = new WarbandArchetype { Id = 2, Name = "Nains" };
        var (row, sub, _) = SubRolled("56");
        var other = Row(Hero(23, "Otto"));
        var vm = Open([row, other]);
        row.SetHatredTarget(rats);
        sub.SetHatredTarget(rats);
        other.SetHatredTarget(dwarfs);

        vm.RemoveHatredArchetypeCommand.Execute(rats);

        Assert.Null(row.HatredTargetWarbandArchetype);
        Assert.Null(sub.HatredTargetWarbandArchetype);
        Assert.Same(dwarfs, other.HatredTargetWarbandArchetype);
    }

    // --- Bilan des blessures ---------------------------------------------------------------------------------------------

    [Fact]
    public void InjuryRecap_GroupWithoutLoss_AndWipedOut()
    {
        var safe = Henchmen(22, headCount: 2);
        var wiped = Henchmen(23, headCount: 1);
        wiped.Name = "Chiens";
        var safeRow = Row(safe);
        var wipedRow = Row(wiped);
        var notOut = Row(Hero());
        var vm = Open([safeRow, wipedRow, notOut]);
        safeRow.OutOfActionCount = 1;
        safeRow.FigureInjuryRolls[0].ManualRoll = "5";
        wipedRow.OutOfActionCount = 1;
        wipedRow.FigureInjuryRolls[0].ManualRoll = "1";

        Assert.Equal(
        [
            new InjuryRecapLine(safe.Name, Loc["EndOfGameInjuryRecapNoLoss"], false),
            new InjuryRecapLine("Chiens", Loc["EndOfGameInjuryRecapWiped"], true),
        ], vm.InjuryRecapLines);
    }

    [Fact]
    public void InjuryRecap_DeadHero_OneLine()
    {
        var (_, vm) = Injured(Hero(), "11");

        Assert.Equal([new InjuryRecapLine("Hans", Loc["EndOfGameDeadLabel"], true)], vm.InjuryRecapLines);
    }

    [Fact]
    public void InjuryRecap_HeroWithoutResult_NoLoss()
    {
        var (_, vm) = Injured(Hero(), "17");

        Assert.Equal([new InjuryRecapLine("Hans", Loc["EndOfGameInjuryRecapNoLoss"], false)], vm.InjuryRecapLines);
    }

    [Fact]
    public void InjuryRecap_EveryResolvedInjury_ShortNames()
    {
        var (row, vm) = Injured(Hero(), "16");
        row.MultipleInjuryCountRoll = "3";
        row.MultipleInjuryRolls[0].ManualRoll = "22";
        row.MultipleInjuryRolls[1].ManualRoll = "65";
        row.MultipleInjuryRolls[1].SoldToPitsRerollRoll.Single().ManualRoll = "41";

        var line = vm.InjuryRecapLines.First();

        Assert.Equal(new InjuryRecapLine("Hans", string.Join(", ", Multiple.Name, LegWound.Name, row.MultipleInjuryRolls[1].InjuryShortName, FullRecovery.Name),
            false), line);
    }

    [Fact]
    public void InjuryRecap_PitFightRerollOfTheMainRoll()
    {
        var (row, vm) = Injured(Hero(), "65");
        row.SoldToPitsRerollRoll.Single().ManualRoll = "41";

        Assert.Equal(new InjuryRecapLine("Hans", string.Join(", ", row.InjuryShortName, FullRecovery.Name), false), vm.InjuryRecapLines.First());
    }

    [Fact]
    public void InjuryRecap_RefreshAnnounced()
    {
        var vm = Open([Row(Hero())]);
        var log = new PropertyChangedLog(vm);

        vm.RefreshInjuryRecap();

        Assert.True(log.Raised(nameof(InjuryStepsViewModel.InjuryRecapLines)));
    }

    // --- Ordre des contributions -------------------------------------------------------------------------------------

    [Fact]
    public void Draft_ZombieJoinsAGroupAfterItsLosses()
    {
        var zombies = Henchmen(30, headCount: 3, archetypeId: Zombie.Id);
        var row = Row(zombies);
        _roster.Henchmen = [zombies];
        var vm = Open([row]);
        row.OutOfActionCount = 1;
        row.FigureInjuryRolls[0].ManualRoll = "1";
        vm.HasCapturedEnemies = true;

        vm.CapturedEnemies[0].SelectedFateLabel = Loc["CapturedEnemyFateKilledForZombie"];

        Assert.Equal(3, DraftOf(zombies, DraftStage.AfterExploration).HeadCount);
    }

    [Fact]
    public void Draft_RowDecisionNotifiesTheSession()
    {
        var row = Row(Hero());
        Open([row]);
        var log = new PropertyChangedLog(_session);

        row.IsOutOfAction = true;
        row.ManualRoll = "22";

        Assert.True(log.Raised(nameof(EndOfGameSession.Draft)));
    }

    [Fact]
    public void Draft_InjuryGoldOfEveryWarriorAdded()
    {
        var ransomed = Row(Hero());
        var winner = Row(Hero(23, "Otto"));
        Open([ransomed, winner]);
        ransomed.IsOutOfAction = true;
        ransomed.ManualRoll = "61";
        ransomed.IsRansomed = true;
        ransomed.RansomAmount = "30";
        winner.IsOutOfAction = true;
        winner.ManualRoll = "65";
        winner.WonPitFight = true;

        Assert.Equal(_warband.Treasury - 30 + 50, _session.Draft(DraftStage.AfterInjuries).Treasury);
    }
}

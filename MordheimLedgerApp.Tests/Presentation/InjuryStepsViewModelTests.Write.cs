using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Écriture des Blessures à Terminer (étape WarriorOutcomes) : appels à InjuryService, dans l'ordre des jets, et
/// phrases d'Historique.</summary>
public partial class InjuryStepsViewModelTests
{
    private async Task<SaveContext> SaveWarriorOutcomesAsync(InjuryStepsViewModel vm, string language = "fr")
    {
        var context = new SaveContext { Language = language, FinalDraft = _session.Draft(DraftStage.Final) };
        await vm.SaveSteps.Single(s => s.Name == SaveStepName.WarriorOutcomes).RunAsync(context);
        return context;
    }

    private List<string> InjuryMethods => _injuryCalls.Calls.Select(c => c.Method).ToList();

    private object? FinishedChanged => _injuryCalls.CallsTo(nameof(IInjuryService.FinishWarriorAsync)).Single()[1];

    private SeriousInjuryOutcome? RecordedOutcome(int index = 0) =>
        (SeriousInjuryOutcome?)_injuryCalls.CallsTo(nameof(IInjuryService.RecordInjuryAsync))[index][2];

    private static string Sentence(string key, params object[] args) => string.Format(Loc[key], args);

    private (WarriorOutcomeRow Row, InjuryStepsViewModel Vm) Injured(Warrior warrior, string roll)
    {
        var row = Row(warrior);
        var vm = Open([row]);
        row.IsOutOfAction = true;
        row.ManualRoll = roll;
        return (row, vm);
    }

    [Fact]
    public async Task Write_NothingDecided_WarriorFinishedUnchanged()
    {
        var vm = Open([Row(Hero())]);

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal([nameof(IInjuryService.FinishWarriorAsync)], InjuryMethods);
        Assert.Equal(false, FinishedChanged);
        Assert.Empty(context.Sentences);
    }

    [Fact]
    public async Task Write_ChangedByTheProgressionAndTheInjuries()
    {
        var (_, vm) = Injured(Hero(), "22");
        _injuryCalls.Returns(nameof(IInjuryService.RecordInjuryAsync), true);
        vm.ApplyProgressionAsync = (_, _) => Task.FromResult(true);

        await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_MainRoll_ResolvedInTheHistoryLanguage_WithItsEffect()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "22");
        _injuryCalls.Returns(nameof(IInjuryService.ResolveInjuryAsync), LegWound);

        var context = await SaveWarriorOutcomesAsync(vm, "en");

        Assert.Equal([22, true, row.ResolvedInjuryText, "en", null], _injuryCalls.CallsTo(nameof(IInjuryService.ResolveInjuryAsync)).Single());
        var recorded = _injuryCalls.CallsTo(nameof(IInjuryService.RecordInjuryAsync)).Single();
        Assert.Same(hero, recorded[0]);
        Assert.Same(LegWound, recorded[1]);
        Assert.Equal(new SeriousInjuryOutcome { Kind = SeriousInjuryEffectKind.CharacteristicPenalty, Field = CharacteristicField.Movement }, recorded[2]);
        Assert.Equal([Sentence("HistoryInjurySentence", hero.Name, row.ResolvedInjuryText)], context.Sentences);
        Assert.Equal(false, FinishedChanged);
    }

    [Fact]
    public async Task Write_Death_StatusThenInjury()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "11");

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(WarriorStatus.Dead, hero.Status);
        Assert.Null(RecordedOutcome());
        Assert.Equal([Sentence("HistoryDeathSentence", hero.Name), Sentence("HistoryInjurySentence", hero.Name, row.ResolvedInjuryText)],
            context.Sentences);
        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_Branch_ResolvedWithItsSubRoll()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "23");
        row.InjuryBranchSubRoll = "2";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(2, _injuryCalls.CallsTo(nameof(IInjuryService.ResolveInjuryAsync)).Single()[4]);
        Assert.Equal(SeriousInjuryEffectKind.MissNextGame, RecordedOutcome()!.Kind);
        Assert.Equal([Sentence("HistoryInjurySentence", hero.Name, Loc["InjurySerious23Light"])], context.Sentences);
    }

    [Fact]
    public async Task Write_DeepWound_GamesMissedFromTheD3()
    {
        var (row, vm) = Injured(Hero(), "35");
        row.DeepWoundSubRoll = "3";

        await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(new SeriousInjuryOutcome { Kind = SeriousInjuryEffectKind.MissGamesRollD3, Value = 3 }, RecordedOutcome());
    }

    [Fact]
    public async Task Write_DeepWound_WithoutTheD3_RolledForThePlayer()
    {
        var (_, vm) = Injured(Hero(), "35");

        await SaveWarriorOutcomesAsync(vm);

        Assert.InRange(RecordedOutcome()!.Value!.Value, 1, 3);
    }

    [Fact]
    public async Task Write_SecondEyeLost_ForcesRetirement()
    {
        var hero = Hero();
        hero.Injuries = [new WarriorInjury { Item = new Injury { Id = 130, Name = "Œil crevé", Category = InjuryCategory.Hero, RollRange = "31" } }];
        var (_, vm) = Injured(hero, "31");

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(SeriousInjuryEffectKind.ForcedRetirement, RecordedOutcome()!.Kind);
        Assert.Equal(Sentence("HistoryForcedRetirementSentence", hero.Name), context.Sentences[1]);
    }

    [Fact]
    public async Task Write_MultipleInjuries_TwoEyesLost_TheSecondForcesRetirement()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[0].ManualRoll = "31";
        row.MultipleInjuryRolls[1].ManualRoll = "31";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Null(RecordedOutcome(0));
        Assert.Equal(CharacteristicField.BallisticSkill, RecordedOutcome(1)!.Field);
        Assert.Equal(SeriousInjuryEffectKind.ForcedRetirement, RecordedOutcome(2)!.Kind);
        Assert.Equal(Sentence("HistoryForcedRetirementSentence", hero.Name), context.Sentences.Last());
    }

    /// <summary>Un œil perdu, tué aux Fosses, puis le second œil : l'Historique n'annonce pas la retraite d'un mort.</summary>
    [Fact]
    public async Task Write_MultipleInjuries_AlreadyDead_RetirementNotAnnounced()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "16");
        row.MultipleInjuryCountRoll = "3";
        row.MultipleInjuryRolls[0].ManualRoll = "31";
        row.MultipleInjuryRolls[1].ManualRoll = "65";
        row.MultipleInjuryRolls[1].SoldToPitsRerollRoll.Single().ManualRoll = "12";
        row.MultipleInjuryRolls[2].ManualRoll = "31";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(WarriorStatus.Dead, hero.Status);
        Assert.Equal(SeriousInjuryEffectKind.ForcedRetirement,
            ((SeriousInjuryOutcome?)_injuryCalls.CallsTo(nameof(IInjuryService.RecordInjuryAsync)).Last()[2])!.Kind);
        Assert.DoesNotContain(Sentence("HistoryForcedRetirementSentence", hero.Name), context.Sentences);
    }

    [Fact]
    public async Task Write_Hatred_FreeTextTarget()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "56");
        row.HatredSubRoll = "5";
        row.HatredTargetFreeTextInput = "Les Rats";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal([hero, null, "Les Rats"], _injuryCalls.CallsTo(nameof(IInjuryService.AddHatredAsync)).Single());
        Assert.Equal(Sentence("HistoryInjurySentence", hero.Name, Sentence("WarriorsHatredChipFormat", "Les Rats")), context.Sentences[1]);
    }

    [Fact]
    public async Task Write_Hatred_WarbandArchetypeTarget()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "56");
        row.HatredSubRoll = "6";
        row.SetHatredTarget(new WarbandArchetype { Id = 9, Name = "Skavens" });

        await SaveWarriorOutcomesAsync(vm);

        Assert.Equal([hero, 9, null], _injuryCalls.CallsTo(nameof(IInjuryService.AddHatredAsync)).Single());
    }

    [Fact]
    public async Task Write_Captured_Ransomed()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "61");
        row.IsRansomed = true;
        row.RansomAmount = "30";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal([_warband, hero, 30], _injuryCalls.CallsTo(nameof(IInjuryService.CaptureAsync)).Single());
        Assert.Equal(Sentence("HistoryCapturedRansomedSentence", hero.Name, 30), context.Sentences.Last());
        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_Captured_Lost()
    {
        var hero = Hero();
        var (_, vm) = Injured(hero, "61");

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal([_warband, hero, null], _injuryCalls.CallsTo(nameof(IInjuryService.CaptureAsync)).Single());
        Assert.Equal(Sentence("HistoryCapturedLostSentence", hero.Name), context.Sentences.Last());
    }

    [Fact]
    public async Task Write_PitFight_Won()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "65");
        row.WonPitFight = true;

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal([_warband, hero], _injuryCalls.CallsTo(nameof(IInjuryService.WinPitFight)).Single());
        Assert.Equal(Sentence("HistorySoldToPitsWonSentence", hero.Name), context.Sentences.Last());
        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_PitFight_LostThenSurvived_LosesWeaponsAndArmour()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "65");
        var reroll = row.SoldToPitsRerollRoll.Single();
        reroll.ManualRoll = "35";
        reroll.DeepWoundSubRoll = "2";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal([35, true, reroll.InjuryResultText, "fr", null], _injuryCalls.CallsTo(nameof(IInjuryService.ResolveInjuryAsync))[1]);
        Assert.Equal(new SeriousInjuryOutcome { Kind = SeriousInjuryEffectKind.MissGamesRollD3, Value = 2 }, RecordedOutcome(1));
        Assert.Equal([hero], _injuryCalls.CallsTo(nameof(IInjuryService.LosePitFightAsync)).Single());
        Assert.Equal(
        [
            Sentence("HistoryInjurySentence", hero.Name, row.ResolvedInjuryText),
            Sentence("HistorySoldToPitsRerollSentence", hero.Name, reroll.InjuryResultText),
            Sentence("HistorySoldToPitsLostSentence", hero.Name),
        ], context.Sentences);
        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_PitFight_LostThenKilled()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "65");
        row.SoldToPitsRerollRoll.Single().ManualRoll = "12";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(WarriorStatus.Dead, hero.Status);
        Assert.Equal(Sentence("HistoryDeathSentence", hero.Name), context.Sentences.Last());
        Assert.DoesNotContain(nameof(IInjuryService.LosePitFightAsync), InjuryMethods);
    }

    [Fact]
    public async Task Write_PitFight_LostThenCaptured()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "65");
        var reroll = row.SoldToPitsRerollRoll.Single();
        reroll.ManualRoll = "61";
        reroll.IsRansomed = true;
        reroll.RansomAmount = "20";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal([_warband, hero, 20], _injuryCalls.CallsTo(nameof(IInjuryService.CaptureAsync)).Single());
        Assert.Equal(Sentence("HistoryCapturedRansomedSentence", hero.Name, 20), context.Sentences.Last());
    }

    [Fact]
    public async Task Write_PitFight_RerollNotEntered_NothingMore()
    {
        var (_, vm) = Injured(Hero(), "65");

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Single(context.Sentences);
        Assert.Single(_injuryCalls.CallsTo(nameof(IInjuryService.RecordInjuryAsync)));
    }

    [Fact]
    public async Task Write_MultipleInjuries_EachSubRollAsAFullRoll()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "16");
        row.MultipleInjuryCountRoll = "6";
        var subs = row.MultipleInjuryRolls;
        subs[0].ManualRoll = "22";
        subs[1].ManualRoll = "61";
        subs[1].IsRansomed = true;
        subs[1].RansomAmount = "10";
        subs[2].ManualRoll = "65";
        subs[2].WonPitFight = true;
        subs[3].ManualRoll = "65";
        subs[3].SoldToPitsRerollRoll.Single().ManualRoll = "41";
        subs[4].ManualRoll = "56";
        subs[4].HatredSubRoll = "1";
        subs[4].HatredTargetFreeTextInput = "Bob";

        var context = await SaveWarriorOutcomesAsync(vm);

        var reroll = subs[3].SoldToPitsRerollRoll.Single();
        Assert.Equal(
        [
            Sentence("HistoryInjurySentence", hero.Name, row.ResolvedInjuryText),
            Sentence("HistoryInjurySentence", hero.Name, subs[0].ResolvedInjuryText),
            Sentence("HistoryInjurySentence", hero.Name, subs[1].ResolvedInjuryText),
            Sentence("HistoryCapturedRansomedSentence", hero.Name, 10),
            Sentence("HistoryInjurySentence", hero.Name, subs[2].ResolvedInjuryText),
            Sentence("HistorySoldToPitsWonSentence", hero.Name),
            Sentence("HistoryInjurySentence", hero.Name, subs[3].ResolvedInjuryText),
            Sentence("HistorySoldToPitsRerollSentence", hero.Name, reroll.ResolvedInjuryText),
            Sentence("HistorySoldToPitsLostSentence", hero.Name),
            Sentence("HistoryInjurySentence", hero.Name, subs[4].ResolvedInjuryText),
            Sentence("HistoryInjurySentence", hero.Name, Sentence("WarriorsHatredChipFormat", "Bob")),
        ], context.Sentences);
        Assert.Equal([hero, null, "Bob"], _injuryCalls.CallsTo(nameof(IInjuryService.AddHatredAsync)).Single());
        Assert.Equal(7, _injuryCalls.CallsTo(nameof(IInjuryService.RecordInjuryAsync)).Count);
        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_MultipleInjuries_SubRollBranchAndDeepWound()
    {
        var (row, vm) = Injured(Hero(), "16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[0].ManualRoll = "25";
        row.MultipleInjuryRolls[0].InjuryBranchSubRoll = "3";
        row.MultipleInjuryRolls[1].ManualRoll = "35";
        row.MultipleInjuryRolls[1].DeepWoundSubRoll = "1";

        await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(3, _injuryCalls.CallsTo(nameof(IInjuryService.ResolveInjuryAsync))[1][4]);
        Assert.Equal(SeriousInjuryEffectKind.MissNextGame, RecordedOutcome(1)!.Kind);
        Assert.Equal(new SeriousInjuryOutcome { Kind = SeriousInjuryEffectKind.MissGamesRollD3, Value = 1 }, RecordedOutcome(2));
    }

    [Fact]
    public async Task Write_MultipleInjuries_DeadlySubRoll()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[0].ManualRoll = "12";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(WarriorStatus.Dead, hero.Status);
        Assert.Equal(Sentence("HistoryDeathSentence", hero.Name), context.Sentences.Last());
        Assert.Equal(2, _injuryCalls.CallsTo(nameof(IInjuryService.RecordInjuryAsync)).Count);
        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_MultipleInjuries_CapturedSubRoll_ChangesTheWarrior()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "16");
        row.MultipleInjuryCountRoll = "1";
        row.MultipleInjuryRolls[0].ManualRoll = "61";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal([_warband, hero, null], _injuryCalls.CallsTo(nameof(IInjuryService.CaptureAsync)).Single());
        Assert.Equal(Sentence("HistoryCapturedLostSentence", hero.Name), context.Sentences.Last());
        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_MultipleInjuries_PitFightOnASubRoll_ChangesTheWarrior()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "16");
        row.MultipleInjuryCountRoll = "1";
        row.MultipleInjuryRolls[0].ManualRoll = "65";
        row.MultipleInjuryRolls[0].WonPitFight = true;

        await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_MultipleInjuries_PitFightLostOnASubRoll_ThenKilledOrCaptured()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[0].ManualRoll = "65";
        row.MultipleInjuryRolls[0].SoldToPitsRerollRoll.Single().ManualRoll = "61";
        row.MultipleInjuryRolls[1].ManualRoll = "65";
        row.MultipleInjuryRolls[1].SoldToPitsRerollRoll.Single().ManualRoll = "13";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal([_warband, hero, null], _injuryCalls.CallsTo(nameof(IInjuryService.CaptureAsync)).Single());
        Assert.Equal(Sentence("HistoryDeathSentence", hero.Name), context.Sentences.Last());
        Assert.Equal(WarriorStatus.Dead, hero.Status);
    }

    [Fact]
    public async Task Write_MultipleInjuries_AnEyeAfterAnotherInjury_StillAPenalty()
    {
        var hero = Hero();
        var (row, vm) = Injured(hero, "16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[0].ManualRoll = "22";
        row.MultipleInjuryRolls[1].ManualRoll = "31";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(CharacteristicField.BallisticSkill, RecordedOutcome(2)!.Field);
        Assert.DoesNotContain(Sentence("HistoryForcedRetirementSentence", hero.Name), context.Sentences);
    }

    [Fact]
    public async Task Write_MultipleInjuries_PitFightLostOnASubRoll_RerollMade_ChangesTheWarrior()
    {
        var (row, vm) = Injured(Hero(), "16");
        row.MultipleInjuryCountRoll = "1";
        row.MultipleInjuryRolls[0].ManualRoll = "65";
        row.MultipleInjuryRolls[0].SoldToPitsRerollRoll.Single().ManualRoll = "41";

        await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_DeathAndInjuryRecorded_Changed()
    {
        var (_, vm) = Injured(Hero(), "12");
        _injuryCalls.Returns(nameof(IInjuryService.RecordInjuryAsync), true);

        await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(true, FinishedChanged);
    }

    [Theory]
    [InlineData("22", false)]
    [InlineData("65", true)]
    public async Task Write_EveryRecordedRollKeepsTheWarriorChanged(string subRoll, bool wonPitFight)
    {
        var (row, vm) = Injured(Hero(), "16");
        row.MultipleInjuryCountRoll = "1";
        row.MultipleInjuryRolls[0].ManualRoll = subRoll;
        row.MultipleInjuryRolls[0].WonPitFight = wonPitFight;
        _injuryCalls.Returns(nameof(IInjuryService.RecordInjuryAsync), true);

        await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_MultipleInjuries_UnresolvedSubRollsSkipped()
    {
        var (row, vm) = Injured(Hero(), "16");
        row.MultipleInjuryCountRoll = "2";
        row.MultipleInjuryRolls[1].ManualRoll = "65";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(2, _injuryCalls.CallsTo(nameof(IInjuryService.RecordInjuryAsync)).Count);
        Assert.Equal(2, context.Sentences.Count);
        Assert.Equal(false, FinishedChanged);
    }

    [Fact]
    public async Task Write_Henchmen_FiguresLost()
    {
        var group = Henchmen(headCount: 3);
        var row = Row(group);
        var vm = Open([row]);
        row.OutOfActionCount = 2;
        row.FigureInjuryRolls[0].ManualRoll = "1";
        row.FigureInjuryRolls[1].ManualRoll = "5";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(2, group.HeadCount);
        Assert.Equal([Sentence("HistoryHenchmanDeathSentence", group.Name, 1, 2)], context.Sentences);
        Assert.Equal(true, FinishedChanged);
    }

    [Fact]
    public async Task Write_Henchmen_WipedOut()
    {
        var group = Henchmen(headCount: 2);
        var row = Row(group);
        var vm = Open([row]);
        row.OutOfActionCount = 2;
        row.FigureInjuryRolls[0].ManualRoll = "1";
        row.FigureInjuryRolls[1].ManualRoll = "2";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(WarriorStatus.Dead, group.Status);
        Assert.Equal(Sentence("HistoryHenchmanWipedSentence", group.Name), context.Sentences.Last());
    }

    [Fact]
    public async Task Write_Henchmen_AllRecovered_Unchanged()
    {
        var group = Henchmen(headCount: 3);
        var row = Row(group);
        var vm = Open([row]);
        row.OutOfActionCount = 2;
        row.FigureInjuryRolls[0].ManualRoll = "4";

        var context = await SaveWarriorOutcomesAsync(vm);

        Assert.Equal(3, group.HeadCount);
        Assert.Empty(context.Sentences);
        Assert.Equal(false, FinishedChanged);
    }
}

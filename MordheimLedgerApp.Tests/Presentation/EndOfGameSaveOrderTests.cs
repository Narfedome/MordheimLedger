using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;

namespace MordheimLedgerApp.Tests.Presentation;

public class EndOfGameSaveOrderTests
{
    private static SaveContext Context() => new() { Language = "fr", FinalDraft = new WarbandDraft() };

    [Fact]
    public void Constructor_WrongOrder_Throws()
    {
        var steps = EndOfGameSaveOrder.Names.Reverse().Select(name => new SaveStep(name, _ => Task.CompletedTask)).ToList();

        Assert.Throws<InvalidOperationException>(() => new EndOfGameSave(steps));
    }

    [Fact]
    public void Constructor_MissingStep_Throws()
    {
        var steps = EndOfGameSaveOrder.Names.Skip(1).Select(name => new SaveStep(name, _ => Task.CompletedTask)).ToList();

        var error = Assert.Throws<InvalidOperationException>(() => new EndOfGameSave(steps));
        Assert.Contains("attendues : ScenarioRewards, ExplorationOutcome,", error.Message);
        Assert.Contains("reçues : ExplorationOutcome, WarriorOutcomes,", error.Message);
    }

    [Fact]
    public async Task ApplyAsync_RunsStepsInOrder()
    {
        var ran = new List<SaveStepName>();
        var steps = EndOfGameSaveOrder.Names.Select(name => new SaveStep(name, context =>
        {
            ran.Add(name);
            return Task.CompletedTask;
        })).ToList();

        await new EndOfGameSave(steps).ApplyAsync(Context());

        Assert.Equal(
        [
            SaveStepName.ScenarioRewards,
            SaveStepName.ExplorationOutcome,
            SaveStepName.WarriorOutcomes,
            SaveStepName.CapturedEnemies,
            SaveStepName.WyrdstoneSale,
            SaveStepName.AvailableVeterans,
            SaveStepName.RareItemSearch,
            SaveStepName.TomeOfMagic,
            SaveStepName.ClearDramatisPersonaCooldowns,
            SaveStepName.WandererDepartures,
            SaveStepName.DramatisPersonaUpkeep,
            SaveStepName.PairEquipmentSeizure,
            SaveStepName.PairDuel,
            SaveStepName.HiredSwordUpkeep,
            SaveStepName.Dismissals,
            SaveStepName.EquipmentTrading,
            SaveStepName.LeaderSuccession,
            SaveStepName.Recruitment,
            SaveStepName.HenchmanRecruitment,
            SaveStepName.HaggleSavings,
            SaveStepName.SicknessLifecycle,
            SaveStepName.EquipmentReallocation,
            SaveStepName.Reserve,
            SaveStepName.RehiredLeader,
            SaveStepName.SingleUse,
            SaveStepName.EndGame,
            SaveStepName.ArchiveWarband,
            SaveStepName.History,
        ], ran);
    }
}

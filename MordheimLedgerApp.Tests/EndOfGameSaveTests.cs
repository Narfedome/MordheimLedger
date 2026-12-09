using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;

namespace MordheimLedgerApp.Tests;

/// <summary>Garde-fou du jalon : après l'enregistrement de la Fin de partie, la bande relue en base est égale au
/// brouillon final. Couvre ici la réserve.</summary>
public class EndOfGameSaveTests(SeededDatabaseFixture fixture) : IClassFixture<SeededDatabaseFixture>
{
    private const string Language = "en";

    private async Task<EquipmentItem> ItemAsync(string officialId) =>
        (await fixture.Library.GetEquipmentItemsAsync(Language)).First(i => i.OfficialId == officialId);

    private static List<SaveStep> StepsDoingNothing() =>
        EndOfGameSaveOrder.Names.Select(name => new SaveStep(name, _ => Task.CompletedTask)).ToList();

    [Fact]
    public async Task Reserve_SavedEqualsFinalDraft()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors", "Marksmen"]))!;
        var sword = await ItemAsync("equipment.sword");
        var axe = await ItemAsync("equipment.axe");
        await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, sword, quantity: 2);
        var soldAxe = await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, axe);

        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales,
            draft => draft.Reserve.Add(sword, null, 1, ReserveLineOrigin.Purchase)));
        session.Register(new DelegateDraftContributor(DraftStage.AfterSales,
            draft => draft.Reserve.RemoveByKey(new ReserveLineKey(soldAxe.Id, axe.Id, null, null, ReserveLineOrigin.PreExisting), 1)));
        var steps = EndOfGameSaveOrder.Names
            .Select(name => name == SaveStepName.Reserve
                ? ReserveSaveStep.Create(new PostBattleTradingService(fixture.Warbands), session.Opening)
                : new SaveStep(name, _ => Task.CompletedTask))
            .ToList();
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(steps).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Empty(WarbandDraftComparison.Differences(session.Draft(DraftStage.Final), saved));
        Assert.Equal(3, saved.Reserve.Single().Quantity);
    }

    [Fact]
    public async Task Opening_LeavesOutItemsTakenFromTheReserveForTheGame()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors"]))!;
        var ale = await ItemAsync("equipment.bugman-s-ale");
        var garlic = await ItemAsync("equipment.garlic");
        var sword = await ItemAsync("equipment.sword");
        var aleStored = await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, ale, quantity: 2);
        var garlicStored = await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, garlic);
        await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, sword);
        await fixture.Warbands.ReplaceGameItemUsesAsync(warband.Id, new List<GameItemUse>
        {
            new() { EquipmentItemId = ale.Id, WarbandEquipmentId = aleStored.Id },
            new() { EquipmentItemId = garlic.Id, WarbandEquipmentId = garlicStored.Id },
            new() { EquipmentItemId = sword.Id },
        });
        warband.GameInProgress = true;
        await fixture.Warbands.SaveWarbandAsync(warband);

        var opening = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);

        Assert.Equal(1, opening.Reserve.Single(l => l.Item.Id == ale.Id).Quantity);
        Assert.Equal(1, opening.Reserve.Single(l => l.Item.Id == sword.Id).Quantity);
        Assert.DoesNotContain(opening.Reserve, l => l.Item.Id == garlic.Id);
    }

    [Fact]
    public async Task Differences_ReportLinesTheSaveDidNotWrite()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors"]))!;
        var axe = await ItemAsync("equipment.axe");
        var sword = await ItemAsync("equipment.sword");
        var axeStored = await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, axe);
        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        session.Register(new DelegateDraftContributor(DraftStage.AfterSales, draft => draft.Reserve.RemoveSource(axeStored.Id)));
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales, draft => draft.Reserve.Add(sword, null, 1, ReserveLineOrigin.Purchase)));
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(StepsDoingNothing()).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Equal(new[] { $"Réserve, {axe.Name} : 0 dans le brouillon, 1 en base.", $"Réserve, {sword.Name} : 1 dans le brouillon, 0 en base." },
            WarbandDraftComparison.Differences(finalDraft, saved).Order());
    }
}

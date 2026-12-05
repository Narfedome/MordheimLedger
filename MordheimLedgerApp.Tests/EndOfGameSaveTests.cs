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
            .Select(name => name == "Reserve"
                ? ReserveSaveStep.Create(new PostBattleTradingService(fixture.Warbands), session.Opening)
                : new SaveStep(name, _ => Task.CompletedTask))
            .ToList();
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(steps).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Empty(WarbandDraftComparison.Differences(session.Draft(DraftStage.Final), saved));
        Assert.Equal(3, saved.Reserve.Single().Quantity);
    }
}

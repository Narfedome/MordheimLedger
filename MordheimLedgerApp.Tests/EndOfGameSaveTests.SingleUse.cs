using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame.Save;

namespace MordheimLedgerApp.Tests;

/// <summary>Un objet consommé pendant la partie (pris au début, utilisé en bataille, perdu hors de combat) n'est plus à rendre, à
/// racheter, à vendre ni à déplacer. Tout ce que la vraie base garde est écrit en dur.</summary>
public partial class EndOfGameSaveTests
{
    private async Task CarryAsync(IReadOnlyList<Warrior> warriors, string name, string itemOfficialId, int quantity = 1) =>
        await fixture.Warbands.AddWarriorEquipmentAsync(warriors.Single(w => w.Name == name).Id, await ItemAsync(itemOfficialId), quantity);

    private static void UseInBattle(FullGame game, params string[] carriers)
    {
        foreach (var entry in game.Result.UsedInBattleEntries.Where(e => carriers.Contains(e.Who))) entry.IsUsed = true;
    }

    /// <summary>Le chef est hors de combat, son jet détruit ses Habits de soie.</summary>
    private static void LoseSilkClothes(FullGame game)
    {
        game.ResultRoster.OutOfAction.Add(game.Row("Gunther Hassel").Warrior);
        game.Result.BuildAfterBattleRolls();
        game.Result.OutOfActionLosses.Single().Roll = "1";
    }

    private static List<(string Name, int Quantity)> ReserveOf(TradingSaved result) =>
        result.Saved.Reserve.GroupBy(l => l.Item.Name).Select(g => (g.Key, g.Sum(l => l.Quantity))).Order().ToList();

    /// <summary>Klaus a utilisé une de ses deux Herbes ; chaque Guerrier a pris son Ail au début de la partie : renvoyés, Klaus et un
    /// Guerrier ne rendent que ce qui reste.</summary>
    [Fact]
    public Task Dismissal_ConsumedItems_NotReturned() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync(prepare: async warriors =>
        {
            await CarryAsync(warriors, "Klaus", "equipment.healing-herbs", 2);
            await CarryAsync(warriors, "Warriors", "equipment.garlic");
            var group = (await fixture.Warbands.GetWarriorsAsync(warriors[0].WarbandId, Language)).Single(w => w.Name == "Warriors");
            var garlic = group.Equipment.Single(e => e.Item.OfficialId == "equipment.garlic");
            await fixture.Warbands.ReplaceGameItemUsesAsync(group.WarbandId,
                [new GameItemUse { WarbandId = group.WarbandId, WarriorId = group.Id, EquipmentItemId = garlic.Item.Id, WarriorEquipmentId = garlic.Id }]);
        });
        UseInBattle(game, "Klaus");
        game.Recruitment.IncrementDismissCommand.Execute(game.Row("Klaus"));
        game.Recruitment.IncrementDismissCommand.Execute(game.Row("Warriors"));

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal([("Axe", 1), ("Dagger", 2), ("Healing Herbs", 1), ("Shield", 1), ("Spear", 1), ("Sword", 4)], ReserveOf(result));
        Assert.Equal(["Axe", "Dagger", "Shield"], CarriedBy(result, "Warriors"));
        Assert.Equal(500, result.Saved.Treasury);
    });

    /// <summary>Chaque Guerrier a pris son Ail au début de la partie : le promu ne repart pas avec le sien.</summary>
    [Fact]
    public Task Promotion_ConsumedItem_NotCopied() => InEnglishAsync(async () =>
    {
        var skill = (await fixture.Library.GetSkillsAsync(Language)).First(s => s.Category == SkillCategory.Combat);
        var game = await OpenFullGameAsync(prepare: async warriors =>
        {
            await CarryAsync(warriors, "Warriors", "equipment.garlic");
            var group = (await fixture.Warbands.GetWarriorsAsync(warriors[0].WarbandId, Language)).Single(w => w.Name == "Warriors");
            var garlic = group.Equipment.Single(e => e.Item.OfficialId == "equipment.garlic");
            await fixture.Warbands.ReplaceGameItemUsesAsync(group.WarbandId,
                [new GameItemUse { WarbandId = group.WarbandId, WarriorId = group.Id, EquipmentItemId = garlic.Item.Id, WarriorEquipmentId = garlic.Id }]);
        });
        await PromoteAsync(game.Rows, game.Advances, _tradingDialogs, "Warriors", "Otto", skill);
        game.Advances.SyncPromotedHeroRows();

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Axe", "Dagger", "Shield"], CarriedBy(result, "Warriors"));
        Assert.Equal(["Axe", "Dagger", "Shield"], CarriedBy(result, "Otto"));
    });

    /// <summary>Le chef, hors de combat, a perdu ses Habits de soie : renvoyé, il ne les rend pas.</summary>
    [Fact]
    public Task Dismissal_ItemLostOutOfAction_NotReturned() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync(prepare: warriors => CarryAsync(warriors, "Gunther Hassel", "equipment.cathayan-silk-clothes"));
        LoseSilkClothes(game);
        game.Recruitment.IncrementDismissCommand.Execute(game.Row("Gunther Hassel"));

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.DoesNotContain("Cathayan Silk Clothes", ReserveOf(result).Select(l => l.Name));
        Assert.Contains(("Bow", 3), ReserveOf(result));
        Assert.Contains("Gunther Hassel's Cathayan Silk Clothes are ruined", result.Sentences);
    });

    /// <summary>Le jet dit « perdu », puis le joueur revient décocher « hors de combat » : la perte est ignorée, le chef renvoyé rend
    /// ses Habits.</summary>
    [Fact]
    public Task Dismissal_LossOfACarrierNoLongerOutOfAction_ItemReturned() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync(prepare: warriors => CarryAsync(warriors, "Gunther Hassel", "equipment.cathayan-silk-clothes"));
        LoseSilkClothes(game);
        game.ResultRoster.OutOfAction.Clear();
        game.Recruitment.IncrementDismissCommand.Execute(game.Row("Gunther Hassel"));

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Contains(("Cathayan Silk Clothes", 1), ReserveOf(result));
    });

    /// <summary>Le Capitaine recruté reprend la tête avant que les pertes soient écrites : celle de l'ancien chef l'est quand même.</summary>
    [Fact]
    public Task ItemLostOutOfAction_LeaderReplaced_StillLost() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync("warrior.reiklanders.champion", warriors => CarryAsync(warriors, "Gunther Hassel", "equipment.cathayan-silk-clothes"));
        LoseSilkClothes(game);
        var captain = game.Recruitment.HeroRecruitRows.Single(r => r.Archetype.IsLeader);
        game.Recruitment.IncrementRecruitCommand.Execute(captain);
        captain.NameSlots.Single().Name = "Magnus";

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Magnus"], result.Warriors.Where(w => w.IsLeader).Select(w => w.Name));
        Assert.DoesNotContain("Cathayan Silk Clothes", CarriedBy(result, "Gunther Hassel"));
        Assert.Contains("Gunther Hassel's Cathayan Silk Clothes are ruined", result.Sentences);
    });

    /// <summary>Le groupe a utilisé ses Herbes : deux vétérans le rejoignent sans, celles de la réserve y restent et rien n'est payé
    /// pour elles (25 CO, hache et bouclier chacun).</summary>
    [Fact]
    public Task TopUp_ConsumedItems_NotServedNorPaid() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync(prepare: async warriors =>
        {
            await CarryAsync(warriors, "Warriors", "equipment.healing-herbs");
            await fixture.Warbands.AddWarbandEquipmentAsync(warriors[0].WarbandId, await ItemAsync("equipment.healing-herbs"));
        });
        UseInBattle(game, "Warriors");
        game.Recruitment.VeteranExperienceRoll = "9";
        var topUp = game.Recruitment.ExistingHenchmanTopUps.Single(t => t.Name == "Warriors");
        for (var i = 0; i < 2; i++) game.Recruitment.IncrementHenchmanTopUpCommand.Execute(topUp);

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal([("Healing Herbs", 1), ("Sword", 4)], ReserveOf(result));
        Assert.Equal(["Axe", "Dagger", "Shield"], CarriedBy(result, "Warriors"));
        Assert.Equal(4, result.Warriors.Single(w => w.Name == "Warriors").HeadCount);
        Assert.Equal(430, result.Saved.Treasury);
    });

    /// <summary>Trois Herbes dont une utilisée : deux à vendre ou à déplacer, et le reliquat ne compte plus celle qui a servi.</summary>
    [Fact]
    public Task SaleAndReallocation_ConsumedItem_NeitherOfferedNorKept() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync(prepare: async warriors =>
        {
            foreach (var name in new[] { "Gunther Hassel", "Klaus" }) await CarryAsync(warriors, name, "equipment.healing-herbs", 3);
        });
        UseInBattle(game, "Gunther Hassel", "Klaus");

        Sell(game.Trading, "Gunther Hassel", "Healing Herbs", 1);
        game.Trading.BeginReallocation();
        Move(game.Trading, "Klaus", "Healing Herbs x2", "Ulrike Brandt", 1);
        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Contains("Healing Herbs", CarriedBy(result, "Gunther Hassel"));
        Assert.Contains("Healing Herbs", CarriedBy(result, "Klaus"));
        Assert.Contains("Healing Herbs", CarriedBy(result, "Ulrike Brandt"));
        Assert.Equal([("Sword", 4)], ReserveOf(result));
        Assert.Equal(510, result.Saved.Treasury);
    });

    /// <summary>La même ligne vendue, déplacée et utilisée : il n'en reste rien au chef.</summary>
    [Fact]
    public Task SaleThenReallocation_SameConsumedLine_NothingLeft() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync(prepare: warriors => CarryAsync(warriors, "Gunther Hassel", "equipment.healing-herbs", 3));
        UseInBattle(game, "Gunther Hassel");

        Sell(game.Trading, "Gunther Hassel", "Healing Herbs", 1);
        game.Trading.BeginReallocation();
        Move(game.Trading, "Gunther Hassel", "Healing Herbs", "Ulrike Brandt");
        Assert.DoesNotContain("Healing Herbs", game.Trading.ReallocationCarriers.Single(c => c.Name == "Gunther Hassel").Items.Select(i => i.Name));
        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.DoesNotContain(CarriedBy(result, "Gunther Hassel"), name => name.StartsWith("Healing Herbs"));
        Assert.Contains("Healing Herbs", CarriedBy(result, "Ulrike Brandt"));
        Assert.Equal(510, result.Saved.Treasury);
    });
}

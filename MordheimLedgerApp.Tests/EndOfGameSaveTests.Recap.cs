using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;

namespace MordheimLedgerApp.Tests;

/// <summary>Groupe Récapitulatif : la valeur projetée est celle de la bande enregistrée. Avant la partie, la bande d'exemple vaut 63 :
/// Gunther 5 + 20, Ulrike 5 + 8, Klaus 5, deux Guerriers et deux Tireurs à 5.</summary>
public partial class EndOfGameSaveTests
{
    /// <summary>Enregistre et vérifie la valeur : celle annoncée par le récapitulatif, puis celle relue en base.</summary>
    private async Task<TradingSaved> AssertRatingSavedAsync(FullGame game, int expected)
    {
        var projected = game.Recap.ProjectedWarbandRating;

        var result = await FinishAsync(game);

        Assert.Equal((expected, expected), (projected, await fixture.Warbands.GetWarbandRatingAsync(game.Session.Opening.WarbandId)));
        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        return result;
    }

    private async Task<HiredSword> HiredSwordAsync(string officialId) =>
        (await fixture.Library.GetHiredSwordsAsync(Language)).Single(h => h.OfficialId == officialId);

    /// <summary>L'Ogre (valeur 25) engagé avec son lot de deux Épées, pour 80 CO.</summary>
    [Fact]
    public Task Rating_NewHiredSword_EqualsSaved() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        _tradingDialogs.LoadoutChoice = _ => 1;
        game.Mercenaries.SelectedNewHiredSwordOption =
            game.Mercenaries.AvailableHiredSwordRecruitOptions.Single(o => o.HiredSword?.OfficialId == "hiredsword.ogre-bodyguard");
        game.Mercenaries.NewHiredSwordName = " Grom ";

        var result = await AssertRatingSavedAsync(game, 88);

        Assert.Equal(420, result.Saved.Treasury);
        Assert.Equal(["Light Armour", "Sword x2"], CarriedBy(result, "Grom"));
        Assert.Equal(["Grom the Ogre Bodyguard joins the warband."], result.Sentences);
    });

    /// <summary>Marquand et Ulli valent 30 chacun.</summary>
    [Fact]
    public Task Rating_RecruitedPair_CountsBothHalves() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        await MeetAsync(game.Trading, "persona.marquand-volker");

        await AssertRatingSavedAsync(game, 123);
    });

    /// <summary>Un des deux Guerriers devient Héros : chacun garde les 2 XP du groupe.</summary>
    [Fact]
    public Task Rating_PromotedHero_EqualsSaved() => InEnglishAsync(async () =>
    {
        var skill = (await fixture.Library.GetSkillsAsync(Language)).First(s => s.Category == SkillCategory.Combat);
        var game = await OpenFullGameAsync();
        await PromoteAsync(game.Rows, game.Advances, _tradingDialogs, "Warriors", "Otto", skill);
        game.Advances.SyncPromotedHeroRows();

        await AssertRatingSavedAsync(game, 67);
    });

    /// <summary>Klaus, Indisponible depuis la partie d'avant, compte toujours : il redevient Actif.</summary>
    [Fact]
    public Task Rating_UnavailableWarrior_EqualsSaved() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync(prepare: async warriors =>
        {
            var klaus = warriors.Single(w => w.Name == "Klaus");
            (klaus.Status, klaus.SickGamesRemaining) = (WarriorStatus.Sick, 1);
            await fixture.Warbands.SaveWarriorAsync(klaus);
        });

        var result = await AssertRatingSavedAsync(game, 63);

        Assert.Equal(WarriorStatus.Active, result.Warriors.Single(w => w.Name == "Klaus").Status);
    });

    /// <summary>Un Champion (8 XP de départ) et deux Bretteurs.</summary>
    [Fact]
    public Task Rating_Recruits_EqualsSaved() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        var champion = game.Recruitment.HeroRecruitRows.Single(r => r.Name == "Champion");
        game.Recruitment.IncrementRecruitCommand.Execute(champion);
        champion.NameSlots.Single().Name = "Otto";
        var swordsman = game.Recruitment.HenchmanRecruitRows.Single(r => r.Name == "Swordsman");
        for (var i = 0; i < 2; i++) game.Recruitment.IncrementHenchmanGroupCommand.Execute(swordsman);

        await AssertRatingSavedAsync(game, 86);
    });

    /// <summary>Le Gladiateur (valeur 22, 3 XP) dont la solde est refusée quitte la bande ; payée, il compte.</summary>
    [Theory]
    [InlineData(1, 88)]
    [InlineData(2, 63)]
    public Task Rating_HiredSwordUpkeep_EqualsSaved(int choice, int rating) => InEnglishAsync(async () =>
    {
        var pitFighter = await HiredSwordAsync("hiredsword.pit-fighter");
        var game = await OpenFullGameAsync(prepare: async warriors =>
        {
            var grom = await fixture.Warbands.RecruitHiredSwordAsync(warriors[0].WarbandId, pitFighter, "Grom", []);
            grom.Experience = 3;
            await fixture.Warbands.SaveWarriorAsync(grom);
        });
        var upkeep = game.Mercenaries.LivingHiredSwordUpkeepEntries.Single();
        upkeep.SelectedChoiceLabel = upkeep.ChoiceLabels[choice];

        await AssertRatingSavedAsync(game, rating);
    });

    /// <summary>480 CO de corruption, puis la solde du Gladiateur (15 CO) : il reste 5 CO, l'Ogre (80 CO) est refusé. La corruption reste
    /// payée en or : ni duel, ni épée de la réserve saisie.</summary>
    [Fact]
    public Task Rating_HireRefusedAfterACorruption_EqualsSaved() => InEnglishAsync(async () =>
    {
        var pitFighter = await HiredSwordAsync("hiredsword.pit-fighter");
        var game = await OpenFullGameAsync(prepare: async warriors =>
            await fixture.Warbands.RecruitHiredSwordAsync(warriors[0].WarbandId, pitFighter, "Grom", []));
        var pair = game.Mercenaries.ActiveFistfulOfCrownsEntries.Single(e => e.Name.Contains("Ulli"));
        pair.WantsToRecordCorruption = true;
        pair.CorruptionAmount = "480";
        var upkeep = game.Mercenaries.LivingHiredSwordUpkeepEntries.Single();
        upkeep.SelectedChoiceLabel = upkeep.ChoiceLabels[1];
        _tradingDialogs.LoadoutChoice = _ => 1;
        game.Mercenaries.SelectedNewHiredSwordOption =
            game.Mercenaries.AvailableHiredSwordRecruitOptions.Single(o => o.HiredSword?.OfficialId == "hiredsword.ogre-bodyguard");
        game.Mercenaries.NewHiredSwordName = "Brok";

        Assert.False(game.Mercenaries.WantsDuel);
        Assert.False(game.Mercenaries.CanGoNext(StepKind.HiredSwords));
        game.Mercenaries.SelectedNewHiredSwordOption = game.Mercenaries.AvailableHiredSwordRecruitOptions[0];
        Assert.True(game.Mercenaries.CanGoNext(StepKind.HiredSwords));
        var result = await AssertRatingSavedAsync(game, 85);

        Assert.Equal((5, 4), (result.Saved.Treasury, result.Saved.Reserve.Single().Quantity));
        Assert.Equal(WarriorStatus.Active, result.Warriors.Single(w => w.IsLeader).Status);
    });

    /// <summary>Marquand et Ulli, passés à l'adversaire, repartent comme tout Vagabond : ils ne comptent plus.</summary>
    [Fact]
    public Task Rating_HostilePair_LeavesTheWarband() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync(prepare: async warriors =>
        {
            foreach (var persona in (await fixture.Library.GetDramatisPersonaeAsync(Language)).Where(p => p.PairedWithDramatisPersonaId is not null))
            {
                var warrior = await fixture.Warbands.RecruitDramatisPersonaAsync(warriors[0].WarbandId, persona, persona.Name, [], []);
                warrior.IsHostileThisBattle = true;
                await fixture.Warbands.SaveWarriorAsync(warrior);
            }
        });

        var result = await AssertRatingSavedAsync(game, 63);

        Assert.Equal([WarriorStatus.Retired, WarriorStatus.Retired], result.Warriors.Where(w => w.IsDramatisPersona).Select(w => w.Status));
    });

    /// <summary>Les phrases de toutes les étapes forment une seule entrée d'Historique, chacune ponctuée.</summary>
    [Fact]
    public Task History_OneEntryWithEverySentence() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        game.Row("Klaus").ExperienceGainedText = "1";
        game.Row("Marksmen").DismissCount = 1;

        await FinishAsync(game);

        var entry = Assert.Single(await fixture.Warbands.GetHistoryEntriesAsync(game.Session.Opening.WarbandId));
        Assert.Equal("Klaus gained 1 XP. Marksmen: 1 of 2 model(s) dismissed, their equipment joins the stash.", entry.Text);
    });
}

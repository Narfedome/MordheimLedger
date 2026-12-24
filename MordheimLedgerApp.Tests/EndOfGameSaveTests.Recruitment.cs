using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame.Save;

namespace MordheimLedgerApp.Tests;

/// <summary>Groupe Recrutement.</summary>
public partial class EndOfGameSaveTests
{
    /// <summary>Klaus est renvoyé : sa dague équipe le renfort des Guerriers, sa lance reste en réserve. Un Champion prend une épée dans la réserve et achète une
    /// hache ; deux Bretteurs achètent la leur. La bande enregistrée est celle du brouillon, recrues
    /// comprises.</summary>
    [Fact]
    public Task Recruitment_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        var recruitment = game.Recruitment;
        var (sword, axe) = (await ItemAsync("equipment.sword"), await ItemAsync("equipment.axe"));
        recruitment.VeteranExperienceRoll = "9";
        game.Row("Klaus").IsDismissed = true;
        recruitment.IncrementHenchmanTopUpCommand.Execute(recruitment.ExistingHenchmanTopUps.Single(t => t.Name == "Warriors"));

        var champion = recruitment.HeroRecruitRows.Single(r => r.Name == "Champion");
        recruitment.IncrementRecruitCommand.Execute(champion);
        var hero = champion.NameSlots.Single();
        hero.Name = "Otto";
        _tradingDialogs.PickedEquipment = () => [sword, axe];
        recruitment.AddRecruitEquipmentCommand.Execute(hero);

        var swordsman = recruitment.HenchmanRecruitRows.Single(r => r.Name == "Swordsman");
        recruitment.IncrementHenchmanGroupCommand.Execute(swordsman);
        recruitment.IncrementHenchmanGroupCommand.Execute(swordsman);
        _tradingDialogs.PickedEquipment = () => [axe];
        recruitment.AddRecruitEquipmentCommand.Execute(swordsman.HenchmanGroupDrafts.Single());

        var result = await FinishAsync(game);

        // Renfort 25 + 5 + 5 (sa dague vient de Klaus), Champion 35 + 5, Bretteurs 2 × (35 + 5).
        Assert.Equal((345, 345), (result.FinalDraft.Treasury, result.Saved.Treasury));
        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal([("Spear", 1), ("Sword", 3)], result.Saved.Reserve.GroupBy(l => l.Item.Name).Select(g => (g.Key, g.Sum(l => l.Quantity))).Order());
        string[] history =
        [
            "Veterans available today to reinforce Henchman groups: 9 XP (doesn't carry over).",
            "Klaus was dismissed, their equipment joins the stash.",
            "Otto the Champion joins the warband (recruitment).",
            "1 new recruit(s) added to the Warriors group.",
            "Swordsman the Swordsman joins the warband (recruitment).",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal(["Axe", "Sword"], CarriedBy(result, "Otto"));
        Assert.Equal((2, 3), (result.Warriors.Single(w => w.Name == "Swordsman").HeadCount, result.Warriors.Single(w => w.Name == "Warriors").HeadCount));
        Assert.Equal(["Axe"], CarriedBy(result, "Swordsman"));
    });

    /// <summary>Trois Bretteurs en deux groupes, armés d'épées de la réserve ; un des deux Tireurs est renvoyé avec son arc et sa
    /// dague.</summary>
    [Fact]
    public Task NewGroups_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        var recruitment = game.Recruitment;
        var sword = await ItemAsync("equipment.sword");
        recruitment.IncrementDismissCommand.Execute(game.Row("Marksmen"));
        var swordsman = recruitment.HenchmanRecruitRows.Single(r => r.Name == "Swordsman");
        for (var i = 0; i < 3; i++) recruitment.IncrementHenchmanGroupCommand.Execute(swordsman);
        _tradingDialogs.PromptAnswer = "1";
        recruitment.SplitHenchmanGroupDraftCommand.Execute(swordsman.HenchmanGroupDrafts.Single());
        var (blades, duelists) = (swordsman.HenchmanGroupDrafts[0], swordsman.HenchmanGroupDrafts[1]);
        (blades.Name, duelists.Name) = (" Blades ", "Duelists");
        _tradingDialogs.PickedEquipment = () => [sword];
        recruitment.AddRecruitEquipmentCommand.Execute(blades);

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "Marksmen: 1 of 2 model(s) dismissed, their equipment joins the stash.",
            "Blades the Swordsman joins the warband (recruitment).",
            "Duelists the Swordsman joins the warband (recruitment).",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal([("Blades", 2), ("Duelists", 1), ("Marksmen", 1), ("Warriors", 2)],
            result.Warriors.Where(w => !w.IsHero).Select(w => (w.Name, w.HeadCount)).Order());
        Assert.Equal(["Sword"], CarriedBy(result, "Blades"));
        Assert.Equal(395, result.Saved.Treasury);
    });

    /// <summary>Les Guerriers vendent leurs haches (2 × 2 CO) puis reçoivent un vétéran : 25 CO et un bouclier à 5 CO, sans
    /// hache.</summary>
    [Fact]
    public Task TopUpAfterSale_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        game.Recruitment.VeteranExperienceRoll = "9";
        Sell(game.Trading, "Warriors", "Axe", 1);
        game.Recruitment.IncrementHenchmanTopUpCommand.Execute(game.Recruitment.ExistingHenchmanTopUps.Single(t => t.Name == "Warriors"));

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "Veterans available today to reinforce Henchman groups: 9 XP (doesn't carry over).",
            "Axe × 2 sold for 4 gc.",
            "1 new recruit(s) added to the Warriors group.",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal((474, 3), (result.Saved.Treasury, result.Warriors.Single(w => w.Name == "Warriors").HeadCount));
        Assert.Equal(["Dagger", "Shield"], CarriedBy(result, "Warriors"));
    });

    /// <summary>Les Guerriers reçoivent un vétéran, puis sont tous renvoyés : personne ne les rejoint et rien n'est débité.</summary>
    [Fact]
    public Task TopUpOfADismissedGroup_NotSaved() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        game.Recruitment.VeteranExperienceRoll = "9";
        game.Recruitment.IncrementHenchmanTopUpCommand.Execute(game.Recruitment.ExistingHenchmanTopUps.Single(t => t.Name == "Warriors"));
        for (var i = 0; i < 2; i++) game.Recruitment.IncrementDismissCommand.Execute(game.Row("Warriors"));

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        var group = result.Warriors.Single(w => w.Name == "Warriors");
        Assert.Equal((WarriorStatus.Retired, 2, 500), (group.Status, group.HeadCount, result.Saved.Treasury));
    });

    /// <summary>Ulrike gagne son combat de gladiateur (65) : ses +2 XP la font passer devant Klaus, à égalité de Commandement.</summary>
    [Fact]
    public Task LeaderDead_PitFightExperienceCounts() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        var gunther = OutOfAction(game.Rows, "Gunther Hassel", "11");
        (game.RecruitmentRoster.SurvivingLeader, game.RecruitmentRoster.LeaderDeadThisGame) = (null, gunther.Warrior);
        OutOfAction(game.Rows, "Ulrike Brandt", "65").WonPitFight = true;
        var klaus = game.Row("Klaus");
        klaus.ExperienceGainedText = "9";
        var advance = klaus.AdvanceRolls.First();
        advance.ManualRoll = "8";
        advance.ManualSubRoll = "6";

        game.Recruitment.BuildLeaderCandidates();

        Assert.Equal([("Ulrike Brandt", 7, 10, true), ("Klaus", 7, 9, false)],
            game.Recruitment.LeaderCandidates.Select(c => (c.Name, c.Leadership, c.Experience, c.IsProposed)));
    });

    /// <summary>Gunther meurt ; Ulrike et Klaus finissent à égalité de Commandement grâce à la progression de Klaus, et ses 3 XP de la
    /// partie, moins que ceux d'Ulrike, ne lui donnent pas la tête : elle est à Ulrike, une fois enregistrée.</summary>
    [Fact]
    public Task LeaderDead_SuccessorSaved() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        var gunther = OutOfAction(game.Rows, "Gunther Hassel", "11");
        (game.RecruitmentRoster.SurvivingLeader, game.RecruitmentRoster.LeaderDeadThisGame) = (null, gunther.Warrior);
        var klaus = game.Row("Klaus");
        klaus.ExperienceGainedText = "3";
        var advance = klaus.AdvanceRolls.First();
        advance.ManualRoll = "8";
        advance.ManualSubRoll = "6";
        game.Recruitment.BuildLeaderCandidates();

        Assert.Equal([("Ulrike Brandt", 7, 8), ("Klaus", 7, 3)], game.Recruitment.LeaderCandidates.Select(c => (c.Name, c.Leadership, c.Experience)));

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Ulrike Brandt"], result.Warriors.Where(w => w.IsLeader).Select(w => w.Name));
        Assert.Equal("Ulrike Brandt takes command of the warband.", result.Sentences.Last());
        Assert.Equal((7, 3), (result.Warriors.Single(w => w.Name == "Klaus").Leadership, result.Warriors.Single(w => w.Name == "Klaus").Experience));
    });

    /// <summary>Gunther est renvoyé : la bande n'a plus de chef, Ulrike (Cd 7, 8 XP) lui succède.</summary>
    [Fact]
    public Task LeaderDismissed_SuccessorSaved() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        game.Row("Gunther Hassel").IsDismissed = true;

        Assert.True(game.Recruitment.NeedsLeaderSuccession);
        game.Recruitment.BuildLeaderCandidates();
        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Ulrike Brandt"], result.Warriors.Where(w => w.IsLeader).Select(w => w.Name));
        Assert.Equal(["Gunther Hassel was dismissed, their equipment joins the stash.", "Ulrike Brandt takes command of the warband."], result.Sentences);
    });

    /// <summary>Un successeur, Champion, mène la bande ; un Capitaine racheté lui reprend la tête.</summary>
    [Fact]
    public Task RehiredLeader_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync(actingLeaderTypeOfficialId: "warrior.reiklanders.champion");
        var captain = game.Recruitment.HeroRecruitRows.Single(r => r.Archetype.IsLeader);
        captain.Archetype.CanBeRehiredAfterDeath = true;
        game.Recruitment.IncrementRecruitCommand.Execute(captain);
        captain.NameSlots.Single().Name = "Magnus";

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Magnus"], result.Warriors.Where(w => w.IsLeader).Select(w => w.Name));
        Assert.Equal(["Magnus the Mercenary Captain joins the warband (recruitment).", "Magnus takes command of the warband."], result.Sentences);
        Assert.Equal(440, result.Saved.Treasury);
    });

    /// <summary>Gunther est renvoyé ou meurt, Ulrike lui succède, puis un Capitaine est recruté : le message annonce qu'il lui prend la
    /// tête, et c'est lui le chef en base.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task LeaderReplacedThenRehired_MessageMatchesTheSave(bool isDismissed) => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        if (isDismissed)
        {
            game.Row("Gunther Hassel").IsDismissed = true;
        }
        else
        {
            var gunther = OutOfAction(game.Rows, "Gunther Hassel", "11");
            (game.RecruitmentRoster.SurvivingLeader, game.RecruitmentRoster.LeaderDeadThisGame) = (null, gunther.Warrior);
        }
        game.Recruitment.BuildLeaderCandidates();
        var captain = game.Recruitment.HeroRecruitRows.Single(r => r.Archetype.IsLeader);
        game.Recruitment.IncrementRecruitCommand.Execute(captain);
        captain.NameSlots.Single().Name = "Magnus";

        Assert.Equal("The Mercenary Captain takes command back: Ulrike Brandt loses the Leader rule.", game.Recruitment.LeaderRehireInfoText);
        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Magnus"], result.Warriors.Where(w => w.IsLeader).Select(w => w.Name));
    });

    /// <summary>Klaus rate le test du Puits ; renvoyé ensuite, il quitte la bande, sinon il est Indisponible.</summary>
    [Theory]
    [InlineData(true, WarriorStatus.Retired, 0)]
    [InlineData(false, WarriorStatus.Sick, 1)]
    public Task WellSickHero_SavedEqualsFinalDraft(bool isDismissed, WarriorStatus status, int sickGames) => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        var klaus = game.Row("Klaus");
        game.InjuryRoster.WellSickHero = klaus.Warrior;
        klaus.IsDismissed = isDismissed;

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        var saved = result.Warriors.Single(w => w.Name == "Klaus");
        Assert.Equal((status, sickGames), (saved.Status, saved.SickGamesRemaining));
    });

    /// <summary>Trois Guerriers dont un, Otto, devient Héros : il en reste deux à renvoyer, qui rendent chacun leur hache, leur dague et
    /// leur bouclier. Otto garde les siens.</summary>
    [Fact]
    public Task DismissalAfterAPromotion_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var skill = (await fixture.Library.GetSkillsAsync(Language)).First(s => s.Category == SkillCategory.Combat);
        var game = await OpenFullGameAsync(prepare: warriors =>
        {
            var group = warriors.Single(w => w.Name == "Warriors");
            group.HeadCount = 3;
            return fixture.Warbands.SaveWarriorAsync(group);
        });
        await PromoteAsync(game.Rows, game.Advances, _tradingDialogs, "Warriors", "Otto", skill);
        var row = game.Row("Warriors");
        for (var i = 0; i < 3; i++) game.Recruitment.IncrementDismissCommand.Execute(row);
        Assert.Equal((2, "0/2"), (row.DismissCount, row.DismissLabel));

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal([("Axe", 2), ("Dagger", 2), ("Shield", 2), ("Sword", 4)],
            result.Saved.Reserve.GroupBy(l => l.Item.Name).Select(g => (g.Key, g.Sum(l => l.Quantity))).Order());
        Assert.Equal((WarriorStatus.Retired, WarriorStatus.Active),
            (result.Warriors.Single(w => w.Name == "Warriors").Status, result.Warriors.Single(w => w.Name == "Otto").Status));
        Assert.Equal(["Axe", "Dagger", "Shield"], CarriedBy(result, "Otto"));
        Assert.Equal("Warriors was dismissed, their equipment joins the stash.", result.Sentences.Last());
    });

    /// <summary>Gunther meurt ; Otto, sorti des Guerriers sur « Ce gars est doué », est choisi à la place du Héros du livre.</summary>
    [Fact]
    public Task PromotedLeader_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var skill = (await fixture.Library.GetSkillsAsync(Language)).First(s => s.Category == SkillCategory.Combat);
        var game = await OpenFullGameAsync();
        var gunther = OutOfAction(game.Rows, "Gunther Hassel", "11");
        (game.RecruitmentRoster.SurvivingLeader, game.RecruitmentRoster.LeaderDeadThisGame) = (null, gunther.Warrior);
        await PromoteAsync(game.Rows, game.Advances, _tradingDialogs, "Warriors", "Otto", skill);
        game.Advances.SyncPromotedHeroRows();
        var promoted = game.Advances.PromotedHeroRows.Single();
        game.RecruitmentRoster.PromotedHeroRows.Add(promoted);
        game.RecruitmentRoster.PromotedDraftIds[promoted] = game.Advances.PromotedDraftIdOf(promoted);
        game.Recruitment.BuildLeaderCandidates();
        game.Recruitment.SelectLeaderCandidateCommand.Execute(game.Recruitment.LeaderCandidates.Single(c => c.Name == "Otto"));

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Otto"], result.Warriors.Where(w => w.IsLeader).Select(w => w.Name));
        string[] history =
        [
            "Gunther Hassel died.",
            "Gunther Hassel was taken out of action: Dead. The warrior is lost, all their equipment is lost.",
            "Warriors gained 2 XP.",
            "Warriors: a group member becomes a Hero (Otto)!",
            $"Otto advanced: Skill gained: {skill.Name}",
            "Warriors advanced: S +1",
            "Otto takes command of the warband.",
        ];
        Assert.Equal(history, result.Sentences);
    });
}

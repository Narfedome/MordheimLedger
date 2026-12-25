using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.Text;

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

    // --- Par l'assistant, avec le Codex de la bande ------------------------------------------------------------------------

    /// <summary>Joue une partie tranquille où seules les étapes de <paramref name="decisions"/> changent quelque chose.</summary>
    private async Task<PlayedGame> AssertWizardRatingSavedAsync(Warband warband, Decisions decisions, int expected)
    {
        var all = QuietGame();
        foreach (var (step, decide) in decisions) all[step] = decide;

        var game = await PlayFullGameAsync(warband, Language, all);

        Assert.Equal((expected, expected), (game.ProjectedRating, game.SavedRating));
        Assert.Empty(WarbandDraftComparison.Differences(game.FinalDraft, game.Saved));
        return game;
    }

    private async Task<Warband> CreateInGameAsync(WarbandArchetype archetype)
    {
        var warband = await fixture.Warbands.CreateWarbandAsync("The Night Watch", archetype);
        warband.GameInProgress = true;
        await fixture.Warbands.SaveWarbandAsync(warband);
        return warband;
    }

    /// <summary>Johann le Couteau (bonus 60, solde 30 CO) : payé, il compte ; refusé, il quitte la bande.</summary>
    [Theory]
    [InlineData(1, 123, -30)]
    [InlineData(2, 63, 0)]
    public async Task Rating_DramatisPersonaUpkeep_EqualsSaved(int choice, int rating, int treasury)
    {
        var warband = await CreateSampleInGameAsync(Language);
        var johann = (await fixture.Library.GetDramatisPersonaeAsync(Language)).Single(p => p.OfficialId == "persona.johann-the-knife");
        await fixture.Warbands.RecruitDramatisPersonaAsync(warband.Id, johann, johann.Name, [], []);

        var game = await AssertWizardRatingSavedAsync(warband, new Decisions
        {
            {
                StepKind.DramatisPersonae, w =>
                {
                    var upkeep = w.Mercenaries.LivingDramatisPersonaUpkeepEntries.Single();
                    upkeep.SelectedChoiceLabel = upkeep.ChoiceLabels[choice];
                }
            },
        }, rating);

        Assert.Equal(treasury, game.Saved.Treasury - warband.Treasury);
    }

    /// <summary>Morts-Vivants : un Vampire (5 + 20 XP) et un captif tué, relevé en Zombie (5).</summary>
    [Fact]
    public async Task Rating_CaptiveTurnedIntoAZombie_EqualsSaved()
    {
        var undead = (await fixture.Library.GetWarbandArchetypesAsync(Language)).Single(a => a.OfficialId == "warband.undead");
        var vampire = (await fixture.Library.GetWarriorArchetypesAsync(undead.Id, Language)).Single(a => a.OfficialId == "warrior.undead.vampire");
        var warband = await CreateInGameAsync(undead);
        await fixture.Warbands.RecruitWarriorAsync(warband.Id, vampire, "Vlad");

        await AssertWizardRatingSavedAsync(warband, new Decisions
        {
            {
                StepKind.Captives, w =>
                {
                    w.Injuries.HasCapturedEnemies = true;
                    w.Injuries.CapturedEnemyCount = 1;
                    w.Injuries.CapturedEnemies.Single().SelectedFateLabel = AppText.Instance["CapturedEnemyFateKilledForZombie"];
                }
            },
        }, 30);
    }

    /// <summary>Un chef sans XP (5) et un groupe de deux Grandes créatures à 3 XP, rejoint par une troisième : 3 × (20 + 3).</summary>
    [Fact]
    public async Task Rating_LargeCreaturesReinforced_EqualsSaved()
    {
        var archetype = new WarbandArchetype { Name = "Corsairs", StartingTreasury = 500 };
        await fixture.Library.SaveWarbandArchetypeAsync(archetype, Language);
        await fixture.Library.SaveWarriorArchetypeAsync(
            new WarriorArchetype { WarbandArchetypeId = archetype.Id, Name = "Bosun", IsHero = true, IsLeader = true, GainsExperience = true }, Language);
        await fixture.Library.SaveWarriorArchetypeAsync(
            new WarriorArchetype { WarbandArchetypeId = archetype.Id, Name = "Kraken", IsLargeCreature = true, Cost = 50, GainsExperience = true }, Language);
        var types = await fixture.Library.GetWarriorArchetypesAsync(archetype.Id, Language);
        var warband = await CreateInGameAsync(archetype);
        await fixture.Warbands.RecruitWarriorAsync(warband.Id, types.Single(t => t.Name == "Bosun"), "Rolf");
        var krakens = await fixture.Warbands.RecruitWarriorAsync(warband.Id, types.Single(t => t.Name == "Kraken"), "Krakens", headCount: 2);
        krakens.Experience = 3;
        await fixture.Warbands.SaveWarriorAsync(krakens);

        await AssertWizardRatingSavedAsync(warband, new Decisions
        {
            { StepKind.RecruitVeteranTopUp, w => w.Recruitment.IncrementHenchmanTopUpCommand.Execute(w.Recruitment.ExistingHenchmanTopUps.Single()) },
        }, 74);
    }

    /// <summary>Gunther, Indisponible depuis la partie d'avant, reste le chef : le sacrifice du Traînard (double 4) lui donne 1 XP.</summary>
    [Fact]
    public async Task Rating_ExplorationExperienceOfAnUnavailableLeader_EqualsSaved()
    {
        var warband = await CreateSampleInGameAsync(Language);
        var gunther = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.IsLeader);
        (gunther.Status, gunther.SickGamesRemaining) = (WarriorStatus.Sick, 1);
        await fixture.Warbands.SaveWarriorAsync(gunther);

        await AssertWizardRatingSavedAsync(warband, new Decisions
        {
            { StepKind.ExplorationRoll, w => RollExploration(w, "4", "4", "1") },
            {
                StepKind.ExplorationResult, w => w.Exploration.SelectWarbandBranchCommand.Execute(
                    w.Exploration.WarbandBranchOptions.Single(o => o.Outcome.GrantsLeaderExperience > 0))
            },
        }, 64);
    }

    /// <summary>Otto, promu des Guerriers à l'étape Expérience, tombe malade au Puits (double 1) : absent la prochaine partie, il compte
    /// toujours. Dévoré par la Fosse (six 1), il ne compte plus : 5 + 2 XP de moins.</summary>
    [Theory]
    [InlineData(false, 67, WarriorStatus.Sick)]
    [InlineData(true, 60, WarriorStatus.Dead)]
    public async Task Rating_PromotedHeroLostInExploration_EqualsSaved(bool isDevoured, int rating, WarriorStatus status)
    {
        var warband = await CreateSampleInGameAsync(Language);
        var skill = (await fixture.Library.GetSkillsAsync(Language)).First(s => s.Category == SkillCategory.Combat);

        var game = await AssertWizardRatingSavedAsync(warband, new Decisions
        {
            {
                StepKind.Experience, async w =>
                {
                    GainExperience(w);
                    await PromoteAsync(w.WarriorRows, w.Advances, _wizardDialogs, "Warriors", "Otto", skill);
                }
            },
            {
                StepKind.ExplorationRoll, w =>
                {
                    while (isDevoured && w.Exploration.ExplorationDice.Count < 6) w.Exploration.IncrementExplorationDiceCommand.Execute(null);
                    RollExploration(w, w.Exploration.ExplorationDice.Select((_, i) => isDevoured || i < 2 ? "1" : $"{i}").ToArray());
                }
            },
            {
                StepKind.ExplorationResult, w =>
                {
                    if (isDevoured)
                    {
                        w.Exploration.SelectedSentHeroOption = w.Exploration.SentHeroOptions.Single(o => o.DisplayName == "Otto");
                        w.Exploration.ExplorationSubRoll = "1";
                    }
                    else
                    {
                        w.Exploration.SelectedStatTestHeroOption = w.Exploration.StatTestHeroOptions.Single(o => o.DisplayName == "Otto");
                        w.Exploration.StatTestRoll = "6";
                    }
                }
            },
        }, rating);

        Assert.Equal(status, game.FinalDraft.Warriors.Single(w => w.CreationKey.Name == "Otto").Status);
        Assert.Equal(status, (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.Name == "Otto").Status);
    }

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

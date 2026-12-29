using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Tests.Presentation;

namespace MordheimLedgerApp.Tests;

/// <summary>Groupe Commerce : objets rares, personnages spéciaux et Grimoire.</summary>
public partial class EndOfGameSaveTests
{
    private readonly FakeEndOfGameDialogs _tradingDialogs = new();

    /// <summary>Enregistre les décisions du groupe Commerce de la bande d'exemple (son chef cherche), avec
    /// 500 CO et 1 pierre. <paramref name="prepare"/> la complète avant l'ouverture. Les Héros tirent leurs
    /// sorts en Magie Mineure si <paramref name="casters"/>. <paramref name="advanceLeader"/> pose l'XP et les progressions du
    /// chef, écrites par WarriorOutcomes avant le Commerce.</summary>
    private async Task<TradingSaved> SaveTradingAsync(Func<TradingStepsViewModel, Task> decide, Func<Warband, Task>? prepare = null, bool casters = true,
        Action<WarriorOutcomeRow>? advanceLeader = null)
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors", "Marksmen"]))!;
        warband.Treasury = 500;
        warband.WyrdstoneShards = 1;
        await fixture.Warbands.SaveWarbandAsync(warband);
        if (prepare is not null) await prepare(warband);

        var schools = await fixture.Library.GetMagicSchoolsAsync(Language);
        var warriors = await fixture.Warbands.GetWarriorsAsync(warband.Id, Language);
        var rows = warriors.Select(w => new WarriorOutcomeRow(AppText.Instance, w, w.Name, w.GainsExperience)).ToList();
        var roster = new FakeTradingRoster();
        roster.LivingWarriors.AddRange(warriors.Where(w => w.IsHero).Select(w => new TradingWarrior(w, w.Name,
            casters ? [schools.Single(s => s.OfficialId == OfficialIds.LesserMagicSchool)] : [])));

        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var postBattleTrading = new PostBattleTradingService(fixture.Warbands);
        var trading = new TradingStepsViewModel(session, AppText.Instance, _tradingDialogs, postBattleTrading,
            new SpellLearningService(fixture.Warbands), new RosterChangeService(fixture.Warbands));
        var advances = new AdvanceStepsViewModel(session, AppText.Instance, new FakeEndOfGameDialogs(), new AdvancementService(fixture.Warbands), fixture.Warbands);
        advances.Load(warband, rows, new AdvanceCatalog(new PromotionContext(() => 6, []), new Dictionary<string, int>(), 0), new FakeAdvanceRoster());
        foreach (var contributor in rows.SelectMany(r => r.Contributors).Concat(advances.Contributors)) session.Register(contributor);
        advanceLeader?.Invoke(rows.Single(r => r.Warrior.IsLeader));
        foreach (var contributor in trading.Contributors.Concat(trading.ReserveContributors).Concat(trading.EquipmentContributors)) session.Register(contributor);
        trading.Load(warband, rows, new TradingCatalog(warband.WarbandArchetypeId, await fixture.Library.GetEquipmentItemsAsync(Language), [])
        {
            GetSpellsAsync = async () => await fixture.Library.GetSpellsAsync(Language),
            GetMagicSchoolsAsync = () => Task.FromResult<IReadOnlyList<MagicSchool>>(schools),
        }, roster, new FakeTradingRecruits());

        await decide(trading);

        // La réduction de Marchandage est enregistrée avec la bande, par l'étape EndGame du groupe Résultat.
        var steps = AllSteps([.. trading.SaveSteps, ReserveSaveStep.Create(postBattleTrading, session.Opening),
            new SaveStep(SaveStepName.WarriorOutcomes, async c =>
            {
                foreach (var row in rows)
                    if (await advances.ApplyProgressionAsync(row, c)) await fixture.Warbands.SaveWarriorAsync(row.Warrior);
            }),
            new SaveStep(SaveStepName.EndGame, _ => fixture.Warbands.SaveWarbandAsync(warband))]);
        var context = new SaveContext
        {
            Language = Language,
            FinalDraft = session.Draft(DraftStage.Final),
            HaggleSavings = trading.CurrentHaggleSavings(),
        };
        await new EndOfGameSave(steps).ApplyAsync(context);

        return new TradingSaved(context.FinalDraft, await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language),
            await fixture.Warbands.GetWarriorsAsync(warband.Id, Language), context.Sentences);
    }

    private sealed record TradingSaved(WarbandDraft FinalDraft, WarbandSnapshot Saved, IReadOnlyList<Warrior> Warriors, IReadOnlyList<string> Sentences)
    {
        public Warrior Leader => Warriors.Single(w => w.IsLeader);
    }

    /// <summary>Vend cette quantité de l'objet nommé, porté par <paramref name="carrier"/> (null = la réserve).</summary>
    private void Sell(TradingStepsViewModel trading, string? carrier, string item, int quantity)
    {
        _tradingDialogs.Sell = lines => lines.Single(l => l.CarrierName == carrier && l.Name == item).SelectedQuantity = quantity;
        trading.AddSaleEquipmentCommand.Execute(null);
    }

    private void Move(TradingStepsViewModel trading, string from, string item, string to, int? quantity = null)
    {
        _tradingDialogs.PromptAnswer = quantity?.ToString();
        _tradingDialogs.ActionSheetChoice = names => names.ToList().IndexOf(to);
        trading.MoveReallocationItemCommand.Execute(trading.ReallocationCarriers.Single(c => c.Name == from).Items.Single(i => i.Name == item));
    }

    private static List<string> CarriedBy(TradingSaved result, string warrior) =>
        result.Warriors.Single(w => w.Name == warrior).Equipment.Select(e => e.NameDisplay).Order().ToList();

    private static RareItemSearchEntry LeaderSearch(TradingStepsViewModel trading) => trading.RareItemSearchEntries.Single(e => e.Hero.Warrior.IsLeader);

    private async Task FindAsync(TradingStepsViewModel trading, string itemOfficialId)
    {
        var search = LeaderSearch(trading);
        search.SelectedItem = await ItemAsync(itemOfficialId);
        search.Roll = "12";
    }

    private async Task<RareItemSearchEntry> MeetAsync(TradingStepsViewModel trading, string personaOfficialId)
    {
        var search = LeaderSearch(trading);
        search.SetSearchModeCommand.Execute(true);
        search.SelectedCharacter = (await fixture.Library.GetDramatisPersonaeAsync(Language)).Single(p => p.OfficialId == personaOfficialId);
        search.CharacterRoll = "1";
        return search;
    }

    /// <summary>Porte-bonheur à 10 CO, Marchandage de 7 CO.</summary>
    [Fact]
    public Task Trading_RareItemWithHaggle_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveTradingAsync(async trading =>
        {
            await FindAsync(trading, "equipment.lucky-charm");
            trading.PrepareHaggle();
            var haggle = LeaderSearch(trading).HaggleRows.Single();
            haggle.UseCommand.Execute(null);
            haggle.Usage.Roll = "7";
        }, async warband =>
        {
            var leader = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.IsLeader);
            var haggle = (await fixture.Library.GetSkillsAsync(Language)).Single(s => s.OfficialId == "skill.academic.haggle");
            await fixture.Warbands.AddWarriorSkillAsync(leader.Id, haggle);
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal([$"{result.Leader.Name} finds a rare item: Lucky Charm.", "Haggle: 7 gc saved on Lucky Charm."], result.Sentences);
        Assert.Equal(497, result.Saved.Treasury);
        var bought = Assert.Single(result.Saved.Reserve);
        Assert.Equal(("Lucky Charm", 1), (bought.Item.Name, bought.Quantity));
    });

    /// <summary>Johann payé en or, puis contre l'Ombre cramoisie de la réserve.</summary>
    [Theory]
    [InlineData(false, 430, 1, "70 gc")]
    [InlineData(true, 500, 0, "Crimson Shade")]
    public Task Trading_PersonaPaidInGoldOrItem_SavedEqualsFinalDraft(bool withItem, int treasury, int shadesLeft, string payment) => InEnglishAsync(async () =>
    {
        var result = await SaveTradingAsync(
            async trading => (await MeetAsync(trading, "persona.johann-the-knife")).WantsToPayWithAlternativeItem = withItem,
            async warband => await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, await ItemAsync("equipment.crimson-shade")));

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        var verb = withItem ? "in exchange for" : "for";
        Assert.Equal([$"{result.Leader.Name} tracks down Johann the Knife, who joins the warband {verb} {payment}."], result.Sentences);
        Assert.Equal((treasury, shadesLeft), (result.Saved.Treasury, result.Saved.Reserve.Sum(l => l.Quantity)));
        var johann = result.Warriors.Single(w => w.Name == "Johann the Knife");
        Assert.Equal(3, johann.Equipment.Sum(e => e.Quantity));
    });

    /// <summary>Nicodemus est payé d'un éclat de pierre magique, jamais en or.</summary>
    [Fact]
    public Task Trading_PersonaPaidInWyrdstone_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveTradingAsync(trading => MeetAsync(trading, "persona.nicodemus-the-cursed-pilgrim"));

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal([$"{result.Leader.Name} tracks down Nicodemus, the Cursed Pilgrim, who joins the warband in exchange for a wyrdstone shard."], result.Sentences);
        Assert.Equal((500, 0), (result.Saved.Treasury, result.Saved.Wyrdstone));
    });

    /// <summary>Marquand et Ulli rejoignent la bande ensemble, pour un seul prix de 30 CO.</summary>
    [Fact]
    public Task Trading_PersonaPair_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveTradingAsync(trading => MeetAsync(trading, "persona.marquand-volker"));

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal([$"{result.Leader.Name} tracks down Marquand Volker and Ulli Leitpold, who join the warband for 30 gc."], result.Sentences);
        Assert.Equal(470, result.Saved.Treasury);
        Assert.Equal(["Marquand Volker", "Ulli Leitpold"], result.Warriors.Where(w => w.IsDramatisPersona).Select(w => w.Name).Order());
    });

    /// <summary>Un lanceur gagne un sort ; il le connaît déjà, sa difficulté baisse de 1.</summary>
    [Theory]
    [InlineData(false, "{0} learns Fires of U'Zhul from the Tome of Magic.", 0)]
    [InlineData(true, "The Tome of Magic lowers the difficulty of Fires of U'Zhul by 1 for {0}.", 1)]
    public Task Trading_TomeOfMagic_SavedEqualsFinalDraft(bool alreadyKnown, string sentence, int reduction) => InEnglishAsync(async () =>
    {
        var result = await SaveTradingAsync(RollTheTomeAsync, async warband =>
        {
            if (!alreadyKnown) return;
            var leader = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.IsLeader);
            await fixture.Warbands.AddWarriorSpellAsync(leader.Id, (await fixture.Library.GetSpellsAsync(Language)).Single(s => s.Name == "Fires of U'Zhul"));
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal([$"{result.Leader.Name} finds a rare item: Tome of Magic.", string.Format(sentence, result.Leader.Name)], result.Sentences);
        var spell = Assert.Single(result.Leader.Spells);
        Assert.Equal(("Fires of U'Zhul", reduction), (spell.Item.Name, spell.DifficultyReduction));
        Assert.Equal(290, result.Saved.Treasury);
    });

    /// <summary>Sans lanceur, le chef qui a Savoir Arcanique apprend la Magie Mineure et son premier sort.</summary>
    [Fact]
    public Task Trading_TomeOfMagicWithArcaneLore_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveTradingAsync(RollTheTomeAsync, async warband =>
        {
            var leader = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.IsLeader);
            var arcaneLore = (await fixture.Library.GetSkillsAsync(Language)).Single(s => s.OfficialId == OfficialIds.ArcaneLoreSkill);
            await fixture.Warbands.AddWarriorSkillAsync(leader.Id, arcaneLore);
        }, casters: false);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal($"{result.Leader.Name} learns Lesser Magic from the Tome of Magic, and the spell Fires of U'Zhul.", result.Sentences[1]);
        var lesserMagic = (await fixture.Library.GetMagicSchoolsAsync(Language)).Single(s => s.OfficialId == OfficialIds.LesserMagicSchool);
        Assert.Equal(lesserMagic.Id, result.Leader.ExtraMagicSchoolId);
    });

    /// <summary>Le livre reste en réserve, marqué déjà utilisé (l'avertissement s'affiche quand on le donne : inventaire,
    /// Réallouer, correction), et la Fin de partie suivante n'ouvre plus d'étape Grimoire pour lui.</summary>
    [Fact]
    public Task Tome_GivenLater_WarnsAlreadyUsed() => InEnglishAsync(async () =>
    {
        var result = await SaveTradingAsync(RollTheTomeAsync);

        var tome = Assert.Single(await fixture.Warbands.GetWarbandEquipmentAsync(result.Leader.WarbandId, Language));
        Assert.True(tome.IsSpentTome);

        var nextGame = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, result.Leader.WarbandId, Language));
        var trading = new TradingStepsViewModel(nextGame, AppText.Instance, new FakeEndOfGameDialogs(),
            new PostBattleTradingService(fixture.Warbands), new SpellLearningService(fixture.Warbands), new RosterChangeService(fixture.Warbands));
        Assert.Equal(0, trading.TomeAcquiredCount);
    });

    private async Task RollTheTomeAsync(TradingStepsViewModel trading)
    {
        await FindAsync(trading, OfficialIds.TomeOfMagicItem);
        LeaderSearch(trading).PriceRoll = "10";
        await trading.BuildTomeEntriesAsync();
        var tome = trading.TomeEntries.Single();
        trading.SelectTomeUserCommand.Execute(tome.Users.Single(u => u.Warrior.IsLeader));
        tome.Roll = "1";
    }

    /// <summary>Le chef (Initiative 4) cherche Johann sur un 4 : introuvable. Le +1 en Initiative de cette Fin de partie est écrit
    /// avant les recherches et ne change pas ce résultat.</summary>
    [Fact]
    public Task Trading_InitiativeRaisedThisGame_SearchStaysFailed() => InEnglishAsync(async () =>
    {
        TradingStepsViewModel? opened = null;
        var result = await SaveTradingAsync(async trading =>
        {
            opened = trading;
            (await MeetAsync(trading, "persona.johann-the-knife")).CharacterRoll = "4";
            Assert.False(LeaderSearch(trading).IsFound);
        }, advanceLeader: leader =>
        {
            leader.ExperienceGainedText = "4";
            var advance = leader.AdvanceRolls.Single();
            advance.ManualRoll = "8";
            advance.ManualSubRoll = "1";
        });

        Assert.Equal(5, result.Leader.Initiative);
        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.DoesNotContain(result.Warriors, w => w.IsDramatisPersona);
        Assert.Equal(500, result.Saved.Treasury);
        Assert.DoesNotContain(result.Sentences, s => s.Contains("Johann"));
        // « Une Poignée d'Or » relit les engagements après cette écriture.
        Assert.False(LeaderSearch(opened!).IsRecruited);
    });

    /// <summary>Un arc acheté (10 CO), l'épée du chef vendue (5 CO) et les haches des deux Guerriers (2 CO chacune).</summary>
    [Fact]
    public Task EquipmentTrading_PurchaseAndCarriedSales_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var bow = await ItemAsync("equipment.bow");
        var result = await SaveTradingAsync(trading =>
        {
            _tradingDialogs.PickedEquipment = () => [bow];
            trading.AddReserveEquipmentCommand.Execute(null);
            Sell(trading, "Gunther Hassel", "Sword", 1);
            Sell(trading, "Warriors", "Axe", 1);
            return Task.CompletedTask;
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Bow bought and added to the stash.", "Sword sold for 5 gc.", "Axe × 2 sold for 4 gc."], result.Sentences);
        Assert.Equal(499, result.Saved.Treasury);
        Assert.Equal([("Bow", 1)], result.Saved.Reserve.Select(l => (l.Item.Name, l.Quantity)));
        Assert.Equal(["Dagger", "Light Armour"], CarriedBy(result, "Gunther Hassel"));
        Assert.Equal(["Dagger", "Shield"], CarriedBy(result, "Warriors"));
    });

    [Fact]
    public Task EquipmentTrading_SaleFromTheReserve_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveTradingAsync(trading =>
        {
            Sell(trading, null, "Sword", 2);
            return Task.CompletedTask;
        }, async warband => await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, await ItemAsync("equipment.sword"), 3));

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Sword × 2 sold for 10 gc."], result.Sentences);
        Assert.Equal(510, result.Saved.Treasury);
        Assert.Equal([("Sword", 1)], result.Saved.Reserve.Select(l => (l.Item.Name, l.Quantity)));
    });

    [Fact]
    public Task Reallocation_BetweenHeroesAndToTheReserve_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveTradingAsync(trading =>
        {
            trading.BeginReallocation();
            Move(trading, "Gunther Hassel", "Sword", "Ulrike Brandt");
            Move(trading, "Klaus", "Spear", "Stash");
            return Task.CompletedTask;
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Sword moves to Ulrike Brandt.", "Spear moves to Stash."], result.Sentences);
        Assert.Equal(500, result.Saved.Treasury);
        Assert.Equal(["Dagger", "Light Armour"], CarriedBy(result, "Gunther Hassel"));
        Assert.Equal(["Dagger", "Double-handed weapon", "Sword"], CarriedBy(result, "Ulrike Brandt"));
        Assert.Equal(["Dagger"], CarriedBy(result, "Klaus"));
        Assert.Equal([("Spear", 1)], result.Saved.Reserve.Select(l => (l.Item.Name, l.Quantity)));
    });

    /// <summary>De quatre arcs du chef, deux sont vendus en deux fois et un passe à Klaus : il lui en reste un.</summary>
    /// <summary>Le retour d'un joueur : une arme achetée se donne aux Hommes de main, une par figurine. La hache des Guerriers fait le
    /// chemin inverse, une pour Ulrike et l'autre pour la réserve.</summary>
    [Fact]
    public Task Reallocation_Henchmen_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var sling = await ItemAsync("equipment.sling");
        var result = await SaveTradingAsync(trading =>
        {
            _tradingDialogs.PickedEquipment = () => [sling, sling, sling];
            trading.AddReserveEquipmentCommand.Execute(null);
            Sell(trading, "Warriors", "Shield", 1);
            trading.BeginReallocation();
            Move(trading, "Stash", "Sling x3", "Warriors ×2");
            Move(trading, "Warriors", "Axe", "Ulrike Brandt");
            return Task.CompletedTask;
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Dagger", "Sling"], CarriedBy(result, "Warriors"));
        Assert.Contains("Axe", CarriedBy(result, "Ulrike Brandt"));
        Assert.Equal([("Axe", 1), ("Sling", 1)], result.Saved.Reserve.Select(l => (l.Item.Name, l.Quantity)).Order());
        Assert.Contains("Sling moves to Warriors.", result.Sentences);
    });

    [Fact]
    public Task Reallocation_AfterSellingPartOfTheStack_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveTradingAsync(trading =>
        {
            Sell(trading, "Gunther Hassel", "Bow", 1);
            Sell(trading, "Gunther Hassel", "Bow", 1);
            trading.BeginReallocation();
            Move(trading, "Gunther Hassel", "Bow x2", "Klaus", 1);
            return Task.CompletedTask;
        }, async warband =>
        {
            var leader = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.IsLeader);
            await fixture.Warbands.AddWarriorEquipmentAsync(leader.Id, await ItemAsync("equipment.bow"), 4);
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["Bow sold for 5 gc.", "Bow sold for 5 gc.", "Bow moves to Klaus."], result.Sentences);
        Assert.Equal(["Bow", "Dagger", "Light Armour", "Sword"], CarriedBy(result, "Gunther Hassel"));
        Assert.Equal(["Bow", "Dagger", "Spear"], CarriedBy(result, "Klaus"));
    });

    // --- Fin de partie entière -------------------------------------------------------------------------------------------

    /// <summary>Tous les groupes extraits sur une même session, enregistrés dans l'ordre de l'assistant (EndOfGameWizardViewModel.StartSession
    /// puis InitializeAsync) : la bande d'exemple avec 500 CO, dont le chef a Marchandage et trois arcs, et quatre épées en
    /// réserve. Avec <c>actingLeaderTypeOfficialId</c>, ce chef est un successeur de ce type.</summary>
    private sealed record FullGame(EndOfGameSession Session, IReadOnlyList<WarriorOutcomeRow> Rows, InjuryStepsViewModel Injuries,
        AdvanceStepsViewModel Advances, ExplorationStepsViewModel Exploration, MercenaryStepsViewModel Mercenaries, TradingStepsViewModel Trading,
        ResultStepsViewModel Result, RecruitmentStepsViewModel Recruitment, FakeRecruitmentRoster RecruitmentRoster, FakeInjuryRoster InjuryRoster,
        FakeResultRoster ResultRoster, RecapStepsViewModel Recap)
    {
        public WarriorOutcomeRow Row(string name) => Rows.Single(r => r.Warrior.Name == name);
    }

    /// <param name="prepare">Ce que le test ajoute à la bande enregistrée avant de l'ouvrir.</param>
    private async Task<FullGame> OpenFullGameAsync(string? actingLeaderTypeOfficialId = null, Func<IReadOnlyList<Warrior>, Task>? prepare = null)
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors", "Marksmen"]))!;
        warband.Treasury = 500;
        await fixture.Warbands.SaveWarbandAsync(warband);
        var captain = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.IsLeader);
        var archetypes = await fixture.Library.GetWarriorArchetypesAsync([warband.WarbandArchetypeId], Language);
        if (actingLeaderTypeOfficialId is not null)
        {
            captain.WarriorArchetypeId = archetypes.Single(a => a.OfficialId == actingLeaderTypeOfficialId).Id;
            await fixture.Warbands.SaveWarriorAsync(captain);
        }
        await fixture.Warbands.AddWarriorSkillAsync(captain.Id,
            (await fixture.Library.GetSkillsAsync(Language)).Single(s => s.OfficialId == "skill.academic.haggle"));
        await fixture.Warbands.AddWarriorEquipmentAsync(captain.Id, await ItemAsync("equipment.bow"), 3);
        await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, await ItemAsync("equipment.sword"), 4);
        if (prepare is not null) await prepare(await fixture.Warbands.GetWarriorsAsync(warband.Id, Language));

        var equipment = await fixture.Library.GetEquipmentItemsAsync(Language);
        var injuryCatalog = await fixture.Library.GetInjuriesAsync(Language);
        var warriors = await fixture.Warbands.GetWarriorsAsync(warband.Id, Language);
        var promotion = new PromotionContext(() => HeroPlaces(warriors), [SkillCategory.Combat, SkillCategory.Shooting]);
        // Comme la page : un guerrier Indisponible ne joue pas la bataille, il n'a pas de ligne.
        var engaged = warriors.Where(w => w.Status == WarriorStatus.Active).ToList();
        var rows = engaged.Select(w => new WarriorOutcomeRow(AppText.Instance, w, w.Name, w.GainsExperience, promotion: promotion,
            injuryCatalog: injuryCatalog)).ToList();

        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var sequence = new PostBattleSequenceService(fixture.Warbands);
        var connected = new FakeConnectedGame();
        var result = new ResultStepsViewModel(session, AppText.Instance, _tradingDialogs, fixture.Warbands, sequence,
            new SingleUseService(fixture.Warbands, fixture.Library), connected);
        var advances = new AdvanceStepsViewModel(session, AppText.Instance, _tradingDialogs, new AdvancementService(fixture.Warbands), fixture.Warbands);
        var injuries = new InjuryStepsViewModel(session, AppText.Instance, _tradingDialogs, new InjuryService(fixture.Warbands, fixture.Library),
            sequence, connected)
        {
            ApplyProgressionAsync = advances.ApplyProgressionAsync,
        };
        var mercenaries = new MercenaryStepsViewModel(session, AppText.Instance, _tradingDialogs, fixture.Warbands, sequence, connected);
        var exploration = new ExplorationStepsViewModel(session, AppText.Instance, _tradingDialogs, new ExplorationRewardService(fixture.Warbands), sequence);
        var trading = new TradingStepsViewModel(session, AppText.Instance, _tradingDialogs, new PostBattleTradingService(fixture.Warbands),
            new SpellLearningService(fixture.Warbands), new RosterChangeService(fixture.Warbands));
        var recruitment = new RecruitmentStepsViewModel(session, AppText.Instance, _tradingDialogs, new RosterChangeService(fixture.Warbands),
            new LeaderSuccessionService(fixture.Warbands), fixture.Warbands);

        IDraftContributor[] pageOrder =
        [
            .. exploration.Contributors, .. mercenaries.Contributors, .. trading.Contributors, exploration.ReserveItemsContributor,
            .. result.Contributors, .. trading.ReserveContributors, recruitment.DismissalContributor, .. trading.EquipmentContributors,
            .. recruitment.Contributors,
        ];
        foreach (var contributor in pageOrder) session.Register(contributor);
        var injuryRoster = new FakeInjuryRoster
        {
            SurvivingLeader = warriors.Single(w => w.IsLeader),
            Henchmen = warriors.Where(w => !w.IsHero),
            PreviouslySick = warriors.Where(w => w.Status == WarriorStatus.Sick).ToList(),
        };
        injuries.Load(warband, rows, new InjuryCatalog(injuryCatalog, _ => Task.FromResult<IReadOnlyList<WarbandArchetype>>([]), null,
            IsUndeadWarband: false, IsPossessedWarband: false), injuryRoster);
        foreach (var contributor in injuries.Contributors) session.Register(contributor);
        advances.Load(warband, rows, new AdvanceCatalog(promotion, new Dictionary<string, int>(), 0), new FakeAdvanceRoster());
        foreach (var contributor in advances.Contributors) session.Register(contributor);
        mercenaries.Load(warband, new MercenaryCatalog(await fixture.Library.GetHiredSwordsAsync(Language),
            await fixture.Library.GetDramatisPersonaeAsync(Language),
            (await fixture.Library.GetSpecialRulesAsync(Language)).Single(r => r.OfficialId == OfficialIds.FistfulOfCrownsRule).Id, new Dictionary<int, List<EquipmentQuantityChip>>(), equipment),
            new FakeMercenaryRoster(engaged));
        var recruitmentRoster = new FakeRecruitmentRoster { SurvivingLeader = warriors.Single(w => w.IsLeader) };
        recruitmentRoster.ActiveWarriors.AddRange(warriors);
        recruitment.Load(warband, rows, new RecruitmentCatalog((await fixture.Library.GetWarbandArchetypeAsync(warband.WarbandArchetypeId, Language))!,
            archetypes), recruitmentRoster, trading.RecruitedWith);
        var resultRoster = new FakeResultRoster();
        resultRoster.Warriors.AddRange(warriors);
        result.Load(warband, new ResultCatalog(equipment, [], await fixture.Warbands.GetGameItemUsesAsync(warband.Id)), resultRoster);
        exploration.Load(warband, rows, new ExplorationCatalog(await fixture.Library.GetExplorationResultsAsync(Language),
            equipment.Where(e => e.OfficialId is not null).ToDictionary(e => e.OfficialId!), new Dictionary<string, SpecialRule>(),
            archetypes.Where(a => a.OfficialId is not null).ToDictionary(a => a.OfficialId!), new Dictionary<string, string>(),
            SampleWarband.WarbandOfficialId, equipment, (_, _) => Task.FromResult<WarriorArchetype?>(null)),
            new FakeExplorationRoster { SurvivingLeader = warriors.Single(w => w.IsLeader) });
        trading.Load(warband, rows, new TradingCatalog(warband.WarbandArchetypeId, equipment, []), new FakeTradingRoster(), recruitment);
        var recap = new RecapStepsViewModel(session, AppText.Instance, _tradingDialogs, fixture.Warbands,
            new EndOfGameGroups(result, injuries, advances, exploration, trading, mercenaries, recruitment));
        return new FullGame(session, rows, injuries, advances, exploration, mercenaries, trading, result, recruitment, recruitmentRoster, injuryRoster, resultRoster, recap);
    }

    private async Task<TradingSaved> FinishAsync(FullGame game)
    {
        var context = new SaveContext
        {
            Language = Language,
            FinalDraft = game.Session.Draft(DraftStage.Final),
            HaggleSavings = game.Trading.CurrentHaggleSavings(),
            Recruitment = game.Recruitment.CurrentDecisions(),
        };
        await new EndOfGameSave(AllSteps([.. game.Result.SaveSteps, .. game.Exploration.SaveSteps, .. game.Injuries.SaveSteps,
            .. game.Mercenaries.SaveSteps, .. game.Trading.SaveSteps, .. game.Recruitment.SaveSteps, .. game.Recap.SaveSteps,
            ReserveSaveStep.Create(new PostBattleTradingService(fixture.Warbands), game.Session.Opening)])).ApplyAsync(context);

        var warbandId = game.Session.Opening.WarbandId;
        return new TradingSaved(context.FinalDraft, await WarbandSnapshot.LoadAsync(fixture.Warbands, warbandId, Language),
            await fixture.Warbands.GetWarriorsAsync(warbandId, Language), context.Sentences);
    }

    /// <summary>Klaus meurt, Ulrike progresse, un prisonnier équipé rejoint les Guerriers (8 CO d'escorte, 12 CO d'équipement).</summary>
    private static void PlayUntilTrading(FullGame game)
    {
        OutOfAction(game.Rows, "Klaus", "11");
        var ulrike = game.Row("Ulrike Brandt");
        ulrike.ExperienceGainedText = "3";
        var advance = ulrike.AdvanceRolls.Single();
        advance.ManualRoll = "7";
        advance.SelectedChoiceLabel = advance.ChoiceOptions[0];

        game.Exploration.PrepareRollStep();
        while (game.Exploration.ExplorationDice.Count < 3) game.Exploration.IncrementExplorationDiceCommand.Execute(null);
        foreach (var die in game.Exploration.ExplorationDice) die.ManualRoll = "3";
        game.Exploration.ExplorationGoldAmount = "8";
        game.Exploration.SelectedEquippedHenchmanGroupOption =
            game.Exploration.EquippedHenchmanGroupOptions.Single(o => o.Group?.Warrior.Name == "Warriors");
    }

    /// <summary>Porte-bonheur à 10 CO marchandé de 7 CO, un arc acheté 10 CO ; vendus : un des trois arcs du chef (5 CO), les haches
    /// des Guerriers, prisonnier compris (3 × 2 CO), deux des quatre épées de la réserve (10 CO). Puis un arc du chef va à la
    /// réserve et une épée de la réserve à Ulrike.</summary>
    private async Task TradeAsync(TradingStepsViewModel trading)
    {
        var bow = await ItemAsync("equipment.bow");
        await FindAsync(trading, "equipment.lucky-charm");
        trading.PrepareHaggle();
        var haggle = LeaderSearch(trading).HaggleRows.Single();
        haggle.UseCommand.Execute(null);
        haggle.Usage.Roll = "7";
        _tradingDialogs.PickedEquipment = () => [bow];
        trading.AddReserveEquipmentCommand.Execute(null);
        Sell(trading, "Gunther Hassel", "Bow", 1);
        Sell(trading, "Warriors", "Axe", 1);
        Sell(trading, null, "Sword", 2);
        trading.BeginReallocation();
        Move(trading, "Gunther Hassel", "Bow x2", "Stash", 1);
        Move(trading, "Stash", "Sword x2", "Ulrike Brandt", 1);
    }

    [Fact]
    public Task Trading_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var game = await OpenFullGameAsync();
        PlayUntilTrading(game);
        await TradeAsync(game.Trading);

        var result = await FinishAsync(game);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "The warband found 2 wyrdstone shard(s) while exploring.",
            "Treasury: +8 gc.",
            "A prisoner joins the Warriors group as a new Henchman (equipment: 12 gc).",
            "Ulrike Brandt gained 3 XP.",
            "Ulrike Brandt advanced: WS +1",
            "Klaus died.",
            "Klaus was taken out of action: Dead. The warrior is lost, all their equipment is lost.",
            "Gunther Hassel finds a rare item: Lucky Charm.",
            "Bow bought and added to the stash.",
            "Bow sold for 5 gc.",
            "Axe × 3 sold for 6 gc.",
            "Sword × 2 sold for 10 gc.",
            "Haggle: 7 gc saved on Lucky Charm.",
            "Sword moves to Ulrike Brandt.",
            "Bow moves to Stash.",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal((504, 2), (result.Saved.Treasury, result.Saved.Wyrdstone));
        Assert.Equal([("Bow", 2), ("Lucky Charm", 1), ("Sword", 1)], ReserveOf(result));
        Assert.Equal(["Bow", "Dagger", "Light Armour", "Sword"], CarriedBy(result, "Gunther Hassel"));
        Assert.Equal(["Dagger", "Double-handed weapon", "Sword"], CarriedBy(result, "Ulrike Brandt"));
        // Perdu pour la bande, mais gardé sur la fiche du mort (Mentions honorables).
        Assert.Equal(["Dagger", "Spear"], CarriedBy(result, "Klaus"));
        Assert.Equal(["Dagger", "Shield"], CarriedBy(result, "Warriors"));
        Assert.Equal(["Bow", "Dagger"], CarriedBy(result, "Marksmen"));
        Assert.Equal(WarriorStatus.Dead, result.Warriors.Single(w => w.Name == "Klaus").Status);
        Assert.Equal(3, result.Warriors.Single(w => w.Name == "Warriors").HeadCount);
    });
}

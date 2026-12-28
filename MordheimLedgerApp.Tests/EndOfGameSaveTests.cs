using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Tests.Presentation;

namespace MordheimLedgerApp.Tests;

/// <summary>Garde-fou du jalon : après l'enregistrement de la Fin de partie, la bande relue en base est égale au
/// brouillon final. Couvre ici la réserve, la trésorerie et la pierre magique.
/// Dans la collection AppText : Injuries_SavedEqualsFinalDraft fixe la langue pour lire l'Historique.</summary>
[Collection(AppTextCollection.Name)]
public partial class EndOfGameSaveTests(SeededDatabaseFixture fixture) : IClassFixture<SeededDatabaseFixture>
{
    private const string Language = "en";

    private async Task<EquipmentItem> ItemAsync(string officialId) =>
        (await fixture.Library.GetEquipmentItemsAsync(Language)).First(i => i.OfficialId == officialId);

    /// <summary>Toutes les étapes de l'enregistrement, dans l'ordre d'EndOfGameSaveOrder : celles du test, complétées par des
    /// étapes qui ne font rien.</summary>
    private static List<SaveStep> AllSteps(params IEnumerable<SaveStep> steps)
    {
        var stepsByName = steps.ToDictionary(s => s.Name);
        return EndOfGameSaveOrder.Names.Select(name => stepsByName.GetValueOrDefault(name) ?? new SaveStep(name, _ => Task.CompletedTask)).ToList();
    }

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
        var steps = AllSteps(ReserveSaveStep.Create(new PostBattleTradingService(fixture.Warbands), session.Opening));
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(steps).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Empty(WarbandDraftComparison.Differences(session.Draft(DraftStage.Final), saved));
        Assert.Equal(3, saved.Reserve.Single().Quantity);
    }

    [Fact]
    public async Task Mercenaries_SavedEqualsFinalDraft()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors", "Marksmen"]))!;
        var hiredSword = (await fixture.Library.GetHiredSwordsAsync(Language)).First(h => h.Upkeep > 0);
        var persona = (await fixture.Library.GetDramatisPersonaeAsync(Language))
            .First(p => p is { FeeKind: DramatisPersonaHireFeeKind.Gold, Upkeep: > 0 });
        var engagedHiredSword = await fixture.Warbands.RecruitHiredSwordAsync(warband.Id, hiredSword, "Grom", []);
        var engagedPersona = await fixture.Warbands.RecruitDramatisPersonaAsync(warband.Id, persona, persona.Name, [], []);
        warband = (await fixture.Warbands.GetWarbandAsync(warband.Id))!;

        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var trading = new PostBattleTradingService(fixture.Warbands);
        var mercenaries = new MercenaryStepsViewModel(session, AppText.Instance, new FakeEndOfGameDialogs(), fixture.Warbands,
            new PostBattleSequenceService(fixture.Warbands), new FakeConnectedGame());
        mercenaries.Load(warband, MercenaryCatalog.Empty with { HiredSwords = [hiredSword], DramatisPersonae = [persona] },
            new FakeMercenaryRoster([engagedHiredSword, engagedPersona]));
        foreach (var contributor in mercenaries.Contributors) session.Register(contributor);
        var hiredSwordUpkeep = mercenaries.LivingHiredSwordUpkeepEntries.Single();
        hiredSwordUpkeep.SelectedChoiceLabel = hiredSwordUpkeep.ChoiceLabels[1];
        var personaUpkeep = mercenaries.LivingDramatisPersonaUpkeepEntries.Single();
        personaUpkeep.SelectedChoiceLabel = personaUpkeep.ChoiceLabels[2];
        var steps = AllSteps([.. mercenaries.SaveSteps, ReserveSaveStep.Create(trading, session.Opening)]);
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(steps).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Empty(WarbandDraftComparison.Differences(finalDraft, saved));
        Assert.Equal(session.Opening.Treasury - hiredSword.Upkeep, saved.Treasury);
    }

    /// <summary>Nicodemus se paie en pierre magique : une pierre sur trois, aucun or.</summary>
    [Fact]
    public async Task Mercenaries_WyrdstoneUpkeep_SavedEqualsFinalDraft()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors", "Marksmen"]))!;
        warband.WyrdstoneShards = 3;
        await fixture.Warbands.SaveWarbandAsync(warband);
        var nicodemus = (await fixture.Library.GetDramatisPersonaeAsync(Language)).Single(p => p.OfficialId == "persona.nicodemus-the-cursed-pilgrim");
        var engaged = await fixture.Warbands.RecruitDramatisPersonaAsync(warband.Id, nicodemus, nicodemus.Name, [], []);
        warband = (await fixture.Warbands.GetWarbandAsync(warband.Id))!;
        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var mercenaries = new MercenaryStepsViewModel(session, AppText.Instance, new FakeEndOfGameDialogs(), fixture.Warbands,
            new PostBattleSequenceService(fixture.Warbands), new FakeConnectedGame());
        mercenaries.Load(warband, MercenaryCatalog.Empty with { DramatisPersonae = [nicodemus] }, new FakeMercenaryRoster([engaged]));
        foreach (var contributor in mercenaries.Contributors) session.Register(contributor);
        var upkeep = mercenaries.LivingDramatisPersonaUpkeepEntries.Single();
        upkeep.SelectedChoiceLabel = upkeep.ChoiceLabels[1];
        var steps = AllSteps(mercenaries.SaveSteps);
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(steps).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Empty(WarbandDraftComparison.Differences(finalDraft, saved));
        Assert.Equal((session.Opening.Treasury, 2), (saved.Treasury, saved.Wyrdstone));
    }

    /// <summary>Victoire, récompenses du scénario (20 CO, 2 pierres, une Épée qui rejoint la réserve) et Herbes curatives
    /// cochées comme utilisées pendant la bataille.</summary>
    [Fact]
    public async Task Result_SavedEqualsFinalDraft()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors"]))!;
        var sword = await ItemAsync("equipment.sword");
        var herbs = await ItemAsync("equipment.healing-herbs");
        var captain = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).First();
        await fixture.Warbands.AddWarriorEquipmentAsync(captain.Id, herbs);
        var roster = new FakeResultRoster();
        roster.Warriors.AddRange(await fixture.Warbands.GetWarriorsAsync(warband.Id, Language));

        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var dialogs = new FakeEndOfGameDialogs { PickedEquipment = () => [sword] };
        var result = new ResultStepsViewModel(session, AppText.Instance, dialogs, fixture.Warbands,
            new PostBattleSequenceService(fixture.Warbands), new SingleUseService(fixture.Warbands, fixture.Library), new FakeConnectedGame());
        result.Load(warband, new ResultCatalog(await fixture.Library.GetEquipmentItemsAsync(Language), [], []), roster);
        foreach (var contributor in result.Contributors) session.Register(contributor);
        result.ScenarioGoldText = "20";
        result.ScenarioWyrdstoneText = "2";
        await result.AddScenarioItemCommand.ExecuteAsync(null);
        result.UsedInBattleEntries.Single().IsUsed = true;
        var steps = AllSteps([.. result.SaveSteps, ReserveSaveStep.Create(new PostBattleTradingService(fixture.Warbands), session.Opening)]);
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(steps).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Empty(WarbandDraftComparison.Differences(finalDraft, saved));
        Assert.True(result.IsVictory);
        Assert.Equal((session.Opening.Treasury + 20, session.Opening.Wyrdstone + 2), (saved.Treasury, saved.Wyrdstone));
        Assert.Equal(sword.Id, saved.Reserve.Single().Item.Id);
        var savedCaptain = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.Id == captain.Id);
        Assert.DoesNotContain(savedCaptain.Equipment, e => e.Item.Id == herbs.Id);
    }

    /// <summary>Deux cartes « Une Poignée d'Or » réglées dans l'ordre : la première en or (PayPairAsync), la seconde, faute
    /// d'or restant, par saisie de la ligne la plus chère de la réserve (retirée par le contributeur, écrite par
    /// ReserveSaveStep).</summary>
    [Fact]
    public async Task FistfulOfCrowns_GoldThenSeizure_SavedEqualsFinalDraft()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors"]))!;
        var sword = await ItemAsync("equipment.sword");
        var axe = await ItemAsync("equipment.axe");
        await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, sword, foundValueOverride: 60);
        await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, axe, foundValueOverride: 5);
        var pair = (await fixture.Library.GetDramatisPersonaeAsync(Language))
            .Where(p => p.SpecialRules.Any(r => r.OfficialId == OfficialIds.FistfulOfCrownsRule)).ToList();
        var fistful = pair[0].SpecialRules.First(r => r.OfficialId == OfficialIds.FistfulOfCrownsRule);
        var aenur = new DramatisPersona { Id = int.MaxValue, Name = "Aenur", SpecialRules = [fistful] };

        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var mercenaries = new MercenaryStepsViewModel(session, AppText.Instance, new FakeEndOfGameDialogs(), fixture.Warbands,
            new PostBattleSequenceService(fixture.Warbands), new FakeConnectedGame());
        mercenaries.Load(warband, MercenaryCatalog.Empty with { DramatisPersonae = [.. pair, aenur], FistfulOfCrownsRuleId = fistful.Id },
            new FakeMercenaryRoster([]));
        foreach (var contributor in mercenaries.Contributors) session.Register(contributor);
        var (pairEntry, aenurEntry) = (mercenaries.FistfulOfCrownsEntries[0], mercenaries.FistfulOfCrownsEntries[1]);
        pairEntry.WantsToRecordCorruption = true;
        pairEntry.CorruptionAmount = (session.Opening.Treasury - 20).ToString();
        aenurEntry.WantsToRecordCorruption = true;
        aenurEntry.CorruptionAmount = "50";
        var steps = AllSteps([.. mercenaries.SaveSteps, ReserveSaveStep.Create(new PostBattleTradingService(fixture.Warbands), session.Opening)]);
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(steps).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Empty(WarbandDraftComparison.Differences(finalDraft, saved));
        Assert.Equal((PairDebtPayment.Gold, PairDebtPayment.SeizeEquipment), (pairEntry.Payment, aenurEntry.Payment));
        Assert.Equal(20, saved.Treasury);
        Assert.Equal(axe.Id, saved.Reserve.Single().Item.Id);
    }

    /// <summary>Le Capitaine gagne 3 XP, un autre Héros rate la prochaine partie (Blessure au bras, branche légère), un
    /// troisième gagne 2 XP puis est dévoré dans la Fosse (Exploration), une figurine du groupe des Guerriers meurt sur son
    /// jet. L'étape d'écriture du test reprend d'InjuryStepsViewModel.ApplyWarriorOutcomesAsync ce que le scénario traverse, avec les
    /// mêmes services Core (l'effet de la Blessure sans la blessure elle-même, que le brouillon ne porte pas encore).</summary>
    [Fact]
    public async Task Warriors_SavedEqualsFinalDraft()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors"]))!;
        var warriors = await fixture.Warbands.GetWarriorsAsync(warband.Id, Language);
        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var rows = warriors.Select(w => new WarriorOutcomeRow(AppText.Instance, w, w.Name, w.GainsExperience)).ToList();
        foreach (var contributor in rows.SelectMany(r => r.Contributors)) session.Register(contributor);
        var captain = rows.First(r => r.Warrior.IsLeader);
        var group = rows.First(r => r.Warrior.Name == "Warriors");
        var wounded = rows.First(r => r.Warrior.IsHero && !r.Warrior.IsLeader);
        captain.ExperienceGainedText = "3";
        wounded.IsOutOfAction = true;
        wounded.ManualRoll = "23";
        wounded.InjuryBranchSubRoll = "4";
        var devoured = rows.First(r => r.Warrior.IsHero && !r.Warrior.IsLeader && r != wounded);
        devoured.ExperienceGainedText = "2";
        devoured.IsKilledByExploration = true;
        group.OutOfActionCount = 1;
        group.FigureInjuryRolls.Single().ManualRoll = "1";
        var injuries = new InjuryService(fixture.Warbands, fixture.Library);
        var steps = AllSteps(
        [
            new SaveStep(SaveStepName.WarriorOutcomes, async _ =>
            {
                foreach (var row in rows)
                {
                    var changed = false;
                    if (row.ExperienceGained != 0 && !row.IsDead)
                    {
                        row.Warrior.Experience += row.ExperienceGained;
                        changed = true;
                    }
                    if (row.Status != row.Warrior.Status)
                    {
                        row.Warrior.Status = row.Status;
                        changed = true;
                    }
                    if (row.InjuryBranchOutcome is { } outcome)
                        changed |= await injuries.ApplyEffectAsync(row.Warrior, outcome);
                    var deaths = row.FigureInjuryRolls.Count(f => f.IsDeath);
                    InjuryService.RemoveDeadFigures(row.Warrior, deaths);
                    await injuries.FinishWarriorAsync(row.Warrior, changed || deaths > 0);
                }
            }),
            new SaveStep(SaveStepName.SicknessLifecycle, _ => new PostBattleSequenceService(fixture.Warbands).ApplySicknessAsync([], null, devoured.Warrior)),
        ]);
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(steps).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Empty(WarbandDraftComparison.Differences(finalDraft, saved));
        Assert.Equal(session.Opening.Warriors.Single(w => w.WarriorId == captain.Warrior.Id).Experience + 3,
            saved.Warriors.Single(w => w.WarriorId == captain.Warrior.Id).Experience);
        Assert.Equal(session.Opening.Warriors.Single(w => w.WarriorId == group.Warrior.Id).HeadCount - 1,
            saved.Warriors.Single(w => w.WarriorId == group.Warrior.Id).HeadCount);
        Assert.Equal(WarriorStatus.Sick, saved.Warriors.Single(w => w.WarriorId == wounded.Warrior.Id).Status);
        var savedDevoured = saved.Warriors.Single(w => w.WarriorId == devoured.Warrior.Id);
        Assert.Equal((WarriorStatus.Dead, session.Opening.Warriors.Single(w => w.WarriorId == devoured.Warrior.Id).Experience),
            (savedDevoured.Status, savedDevoured.Experience));
    }

    /// <summary>Groupes Blessures et Progression de bout en bout, sur la bande d'exemple augmentée d'un groupe de 2 Zombies :
    /// decide pose les décisions de Blessures, advance celles de Progression, puis l'enregistrement passe par les étapes du
    /// groupe Blessures (WarriorOutcomes, qui écrit la progression de chaque guerrier avant ses Blessures, CapturedEnemies,
    /// SicknessLifecycle) et EndGame, qui sauvegarde la bande. prepare complète la bande en base avant l'ouverture. Rend le
    /// brouillon final, la bande relue et les phrases d'Historique.</summary>
    private async Task<InjuriesSaved> SaveInjuriesAsync(Action<IReadOnlyList<WarriorOutcomeRow>, InjuryStepsViewModel> decide,
        Func<IReadOnlyList<WarriorOutcomeRow>, AdvanceStepsViewModel, FakeEndOfGameDialogs, Task>? advance = null,
        Func<IReadOnlyList<Warrior>, Task>? prepare = null)
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors", "Marksmen"]))!;
        var allArchetypes = await fixture.Library.GetWarriorArchetypesAsync(
            (await fixture.Library.GetWarbandArchetypesAsync(Language)).Select(a => a.Id), Language);
        var zombie = allArchetypes.First(a => a.OfficialId == OfficialIds.ZombieWarrior);
        var zombies = await fixture.Warbands.RecruitWarriorAsync(warband.Id, zombie, "Zombies", headCount: 2);
        if (prepare is not null) await prepare(await fixture.Warbands.GetWarriorsAsync(warband.Id, Language));
        var injuryCatalog = await fixture.Library.GetInjuriesAsync(Language);
        var warriors = await fixture.Warbands.GetWarriorsAsync(warband.Id, Language);
        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var promotion = new PromotionContext(() => HeroPlaces(warriors), [SkillCategory.Combat, SkillCategory.Strength, SkillCategory.Speed]);
        var rows = warriors.Select(w => new WarriorOutcomeRow(AppText.Instance, w, w.Name, w.GainsExperience, promotion: promotion,
            injuryCatalog: injuryCatalog)).ToList();
        var roster = new FakeInjuryRoster
        {
            SurvivingLeader = warriors.First(w => w.IsLeader),
            Henchmen = warriors.Where(w => !w.IsHero).ToList(),
        };
        var dialogs = new FakeEndOfGameDialogs();
        var advances = new AdvanceStepsViewModel(session, AppText.Instance, dialogs, new AdvancementService(fixture.Warbands), fixture.Warbands);
        var injuries = new InjuryStepsViewModel(session, AppText.Instance, dialogs,
            new InjuryService(fixture.Warbands, fixture.Library), new PostBattleSequenceService(fixture.Warbands), new FakeConnectedGame())
        {
            ApplyProgressionAsync = advances.ApplyProgressionAsync,
        };
        injuries.Load(warband, rows, new InjuryCatalog(injuryCatalog, _ => Task.FromResult<IReadOnlyList<WarbandArchetype>>([]), zombie,
            IsUndeadWarband: true, IsPossessedWarband: false), roster);
        foreach (var contributor in injuries.Contributors) session.Register(contributor);
        advances.Load(warband, rows, new AdvanceCatalog(promotion, new Dictionary<string, int>(), 0), new FakeAdvanceRoster());
        foreach (var contributor in advances.Contributors) session.Register(contributor);
        decide(rows, injuries);
        if (advance is not null) await advance(rows, advances, dialogs);
        advances.SyncPromotedHeroRows();
        // L'or des Blessures (rançon, combat de gladiateur) est posé sur la bande sans la sauvegarder : EndGame
        // (ResultStepsViewModel) la sauvegarde ensuite, comme à Terminer.
        var steps = AllSteps([.. injuries.SaveSteps, new SaveStep(SaveStepName.EndGame, _ => fixture.Warbands.SaveWarbandAsync(warband))]);
        var finalDraft = session.Draft(DraftStage.Final);
        var context = new SaveContext { Language = Language, FinalDraft = finalDraft };

        await new EndOfGameSave(steps).ApplyAsync(context);

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        return new InjuriesSaved(session.Opening, finalDraft, saved, context.Sentences, rows, zombies.Id);
    }

    private sealed record InjuriesSaved(WarbandSnapshot Opening, WarbandDraft FinalDraft, WarbandSnapshot Saved, IReadOnlyList<string> Sentences,
        IReadOnlyList<WarriorOutcomeRow> Rows, int ZombiesId)
    {
        public WarriorDraft OpeningOf(string name) => Opening.Warriors.Single(w => w.WarriorId == Row(name).Warrior.Id);

        public WarriorDraft SavedOf(string name) => Saved.Warriors.Single(w => w.WarriorId == Row(name).Warrior.Id);

        private WarriorOutcomeRow Row(string name) => Rows.Single(r => r.Warrior.Name == name);
    }

    private static int HeroPlaces(IEnumerable<Warrior> warriors) =>
        warriors.Count(w => PromotionRules.CountsTowardHeroLimit(PromotionRules.IsWarbandHero(w), w.Status));

    /// <summary>Langue de l'Historique fixée pour la durée du test.</summary>
    private static async Task InEnglishAsync(Func<Task> test)
    {
        var previousLanguage = AppText.Instance.Language;
        AppText.Instance.Language = Language;
        try
        {
            await test();
        }
        finally
        {
            AppText.Instance.Language = previousLanguage;
        }
    }

    private static WarriorOutcomeRow OutOfAction(IReadOnlyList<WarriorOutcomeRow> rows, string name, string roll)
    {
        var row = rows.Single(r => r.Warrior.Name == name);
        row.IsOutOfAction = true;
        row.ManualRoll = roll;
        return row;
    }

    /// <summary>Un Héros reçoit une Blessure à la jambe (22, Mouvement -1), une figurine des Guerriers meurt sur son jet, un
    /// captif est vendu aux esclavagistes (15 CO) et un autre, tué, rejoint le groupe de Zombies vivant. L'Historique suit
    /// l'ordre des guerriers, puis des captifs.</summary>
    [Fact]
    public Task Injuries_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveInjuriesAsync((rows, injuries) =>
        {
            OutOfAction(rows, "Ulrike Brandt", "22");
            var group = rows.Single(r => r.Warrior.Name == "Warriors");
            group.OutOfActionCount = 1;
            group.FigureInjuryRolls.Single().ManualRoll = "1";
            injuries.HasCapturedEnemies = true;
            injuries.CapturedEnemyCount = 2;
            injuries.CapturedEnemies[0].SelectedFateLabel = AppText.Instance["CapturedEnemyFateSoldToSlavers"];
            injuries.CapturedEnemies[0].GoldAmount = "15";
            injuries.CapturedEnemies[1].SelectedFateLabel = AppText.Instance["CapturedEnemyFateKilledForZombie"];
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "Ulrike Brandt was taken out of action: Leg wound: Movement permanently reduced by 1.",
            "Warriors loses 1 model(s), 1 remaining.",
            "An enemy prisoner was sold to slavers (15 gc).",
            "An enemy prisoner was killed and turned into a Zombie.",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal(result.OpeningOf("Ulrike Brandt").Profile.Movement - 1, result.SavedOf("Ulrike Brandt").Profile.Movement);
        Assert.Single(result.SavedOf("Ulrike Brandt").InjuryIds.Except(result.OpeningOf("Ulrike Brandt").InjuryIds));
        Assert.Equal(1, result.SavedOf("Warriors").HeadCount);
        Assert.Equal(3, result.Saved.Warriors.Single(w => w.WarriorId == result.ZombiesId).HeadCount);
        Assert.Equal(result.Opening.Treasury + 15, result.Saved.Treasury);
    });

    private const string CapturedText =
        "Captured: ransom, exchange, or sold as a slave (1D6x5 gc). Equipment kept if exchanged or sold back alive.";

    private const string SoldToThePitsText = "Sold to the pits: fights a gladiator (Hired Sword). Win: +50 gc, +2 XP, joins the warband "
        + "with their equipment. Loss: reroll keeping only 11-35; if they survive, joins the warband with no armor or weapons.";

    /// <summary>Capturé (61) : Ulrike est rachetée 30 CO et garde son équipement, Klaus n'est pas racheté, mort et sans
    /// équipement.</summary>
    [Fact]
    public Task Injuries_Captured_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveInjuriesAsync((rows, _) =>
        {
            var ransomed = OutOfAction(rows, "Ulrike Brandt", "61");
            ransomed.IsRansomed = true;
            ransomed.RansomAmount = "30";
            OutOfAction(rows, "Klaus", "61");
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            $"Ulrike Brandt was taken out of action: {CapturedText}",
            "Ulrike Brandt was captured and ransomed back for 30 gc.",
            $"Klaus was taken out of action: {CapturedText}",
            "Klaus was captured and never returned - considered dead.",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal(result.OpeningOf("Ulrike Brandt").Equipment, result.SavedOf("Ulrike Brandt").Equipment);
        Assert.Equal(WarriorStatus.Dead, result.SavedOf("Klaus").Status);
        Assert.Empty(result.SavedOf("Klaus").Equipment);
        Assert.Equal(result.Opening.Treasury - 30, result.Saved.Treasury);
    });

    /// <summary>Vendu aux Fosses (65), combat gagné : 50 CO et 2 XP, équipement gardé.</summary>
    [Fact]
    public Task Injuries_PitFightWon_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveInjuriesAsync((rows, _) => OutOfAction(rows, "Ulrike Brandt", "65").WonPitFight = true);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            $"Ulrike Brandt was taken out of action: {SoldToThePitsText}",
            "Ulrike Brandt won their gladiator fight and returns with +50 gc and +2 XP.",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal(result.OpeningOf("Ulrike Brandt").Experience + 2, result.SavedOf("Ulrike Brandt").Experience);
        Assert.Equal(result.OpeningOf("Ulrike Brandt").Equipment, result.SavedOf("Ulrike Brandt").Equipment);
        Assert.Equal(result.Opening.Treasury + 50, result.Saved.Treasury);
    });

    /// <summary>Vendu aux Fosses, combat perdu, relance sur 22 : Blessure à la jambe et plus d'équipement.</summary>
    [Fact]
    public Task Injuries_PitFightLost_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveInjuriesAsync((rows, _) =>
            OutOfAction(rows, "Klaus", "65").SoldToPitsRerollRoll.Single().ManualRoll = "22");

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            $"Klaus was taken out of action: {SoldToThePitsText}",
            "Klaus, reroll after losing in the Pits: Leg wound: Movement permanently reduced by 1.",
            "Klaus lost their gladiator fight but survives, returning with no armour or weapons.",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal(result.OpeningOf("Klaus").Profile.Movement - 1, result.SavedOf("Klaus").Profile.Movement);
        Assert.Empty(result.SavedOf("Klaus").Equipment);
        Assert.Equal(result.Opening.Treasury, result.Saved.Treasury);
    });

    /// <summary>Blessures multiples (16), trois sous-jets : 26 (Endurance -1), 36 (Dépouillée) et 65 gagné (50 CO, 2 XP ;
    /// l'objet perdu juste avant ne revient pas).</summary>
    [Fact]
    public Task Injuries_MultipleInjuries_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveInjuriesAsync((rows, _) =>
        {
            var row = OutOfAction(rows, "Ulrike Brandt", "16");
            row.MultipleInjuryCountRoll = "3";
            row.MultipleInjuryRolls[0].ManualRoll = "26";
            row.MultipleInjuryRolls[1].ManualRoll = "36";
            row.MultipleInjuryRolls[2].ManualRoll = "65";
            row.MultipleInjuryRolls[2].WonPitFight = true;
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "Ulrike Brandt was taken out of action: Multiple injuries: not dead. Roll 1D6 times more on this table (reroll any Dead, "
                + "Captured or further Multiple injuries) and stack every effect obtained.",
            "Ulrike Brandt was taken out of action: Chest wound: Toughness permanently reduced by 1.",
            "Ulrike Brandt was taken out of action: Robbed: escapes but loses all weapons, armor and equipment.",
            $"Ulrike Brandt was taken out of action: {SoldToThePitsText}",
            "Ulrike Brandt won their gladiator fight and returns with +50 gc and +2 XP.",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal(result.OpeningOf("Ulrike Brandt").Profile.Toughness - 1, result.SavedOf("Ulrike Brandt").Profile.Toughness);
        Assert.Equal(result.OpeningOf("Ulrike Brandt").Experience + 2, result.SavedOf("Ulrike Brandt").Experience);
        Assert.Empty(result.SavedOf("Ulrike Brandt").Equipment);
        Assert.Equal(result.Opening.Treasury + 50, result.Saved.Treasury);
    });

    /// <summary>Ulrike gagne 6 XP et deux progressions (7 : CC +1, puis une compétence) ; les Guerriers gagnent 2 XP et tirent
    /// « Ce gars est doué » : Otto, promu, prend une compétence, le reste du groupe gagne F +1. Le promu, créé en base à
    /// l'enregistrement, n'a dans le brouillon qu'un id provisoire.</summary>
    [Fact]
    public Task Advances_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var skills = (await fixture.Library.GetSkillsAsync(Language)).Where(s => s.Category == SkillCategory.Combat).Take(2).ToList();
        var result = await SaveInjuriesAsync((_, _) => { }, async (rows, advances, dialogs) =>
        {
            var ulrike = rows.Single(r => r.Warrior.Name == "Ulrike Brandt");
            ulrike.ExperienceGainedText = "6";
            Assert.Equal(2, ulrike.AdvanceRolls.Count);
            ulrike.AdvanceRolls[0].ManualRoll = "7";
            ulrike.AdvanceRolls[0].SelectedChoiceLabel = ulrike.AdvanceRolls[0].ChoiceOptions[0];
            Assert.Equal(CharacteristicField.WeaponSkill, ulrike.AdvanceRolls[0].ResolvedField);
            ulrike.AdvanceRolls[1].ManualRoll = "4";
            dialogs.PickedSkills = () => [skills[0]];
            await advances.PickAdvanceSkillCommand.ExecuteAsync(ulrike.AdvanceRolls[1]);

            var group = rows.Single(r => r.Warrior.Name == "Warriors");
            group.ExperienceGainedText = "2";
            var promotion = group.AdvanceRolls.Single();
            promotion.ManualRoll = "10";
            promotion.PromotedWarriorName = "Otto";
            promotion.SelectedPromotionCategoryLabel1 = promotion.SkillCategoryOptions[0];
            promotion.SelectedPromotionCategoryLabel2 = promotion.SkillCategoryOptions[1];
            promotion.NestedHeroRoll!.ManualRoll = "4";
            dialogs.PickedSkills = () => [skills[1]];
            await advances.PickAdvanceSkillCommand.ExecuteAsync(promotion.NestedHeroRoll);
            promotion.NestedHenchmanRoll!.ManualRoll = "5";
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "Ulrike Brandt gained 6 XP.",
            "Ulrike Brandt advanced: WS +1",
            $"Ulrike Brandt advanced: Skill gained: {skills[0].Name}",
            "Warriors gained 2 XP.",
            "Warriors: a group member becomes a Hero (Otto)!",
            $"Otto advanced: Skill gained: {skills[1].Name}",
            "Warriors advanced: S +1",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal(result.OpeningOf("Ulrike Brandt").Profile.WeaponSkill + 1, result.SavedOf("Ulrike Brandt").Profile.WeaponSkill);
        Assert.Equal(1, result.SavedOf("Warriors").HeadCount);
        var otto = result.Saved.Warriors.Single(w => result.Opening.Warriors.All(o => o.WarriorId != w.WarriorId));
        Assert.Equal([skills[1].Id], otto.SkillIds);
        Assert.Equal(result.OpeningOf("Warriors").Experience + 2, otto.Experience);
    });

    /// <summary>Tire « Ce gars est doué » pour le groupe (2 XP), promeut name et lui fait prendre skill.</summary>
    private static async Task PromoteAsync(IReadOnlyList<WarriorOutcomeRow> rows, AdvanceStepsViewModel advances,
        FakeEndOfGameDialogs dialogs, string group, string name, Skill skill)
    {
        var row = rows.Single(r => r.Warrior.Name == group);
        row.ExperienceGainedText = "2";
        var promotion = row.AdvanceRolls.Single();
        promotion.ManualRoll = "10";
        promotion.PromotedWarriorName = name;
        promotion.SelectedPromotionCategoryLabel1 = promotion.SkillCategoryOptions[0];
        promotion.SelectedPromotionCategoryLabel2 = promotion.SkillCategoryOptions[1];
        promotion.NestedHeroRoll!.ManualRoll = "4";
        dialogs.PickedSkills = () => [skill];
        await advances.PickAdvanceSkillCommand.ExecuteAsync(promotion.NestedHeroRoll);
        promotion.NestedHenchmanRoll!.ManualRoll = "5";
    }

    /// <summary>Deux promotions acceptées dans l'ordre inverse des lignes de leurs groupes : chaque promu du brouillon est
    /// comparé au guerrier créé pour lui, pas à celui créé au même rang.</summary>
    [Fact]
    public Task Advances_PromotionsAcceptedInReverseOrder_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var skills = (await fixture.Library.GetSkillsAsync(Language)).Where(s => s.Category == SkillCategory.Combat).Take(2).ToList();
        var result = await SaveInjuriesAsync((_, _) => { }, async (rows, advances, dialogs) =>
        {
            Assert.True(rows.ToList().FindIndex(r => r.Warrior.Name == "Warriors") < rows.ToList().FindIndex(r => r.Warrior.Name == "Marksmen"));
            await PromoteAsync(rows, advances, dialogs, "Marksmen", "Max", skills[1]);
            await PromoteAsync(rows, advances, dialogs, "Warriors", "Otto", skills[0]);
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        var created = result.Saved.Warriors.Where(w => result.Opening.Warriors.All(o => o.WarriorId != w.WarriorId)).ToList();
        Assert.Equal(2, created.Count);
    });

    /// <summary>Ulrike connaît un sort dont la difficulté a déjà baissé de 1 et le tire deux fois à ses progressions : la
    /// réduction passe à 3, dans le brouillon comme en base.</summary>
    [Fact]
    public Task Advances_DuplicateSpell_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var spell = (await fixture.Library.GetSpellsAsync(Language)).First();
        var result = await SaveInjuriesAsync((_, _) => { }, async (rows, advances, dialogs) =>
        {
            var ulrike = rows.Single(r => r.Warrior.Name == "Ulrike Brandt");
            ulrike.ExperienceGainedText = "6";
            foreach (var roll in ulrike.AdvanceRolls) roll.ManualRoll = "4";
            dialogs.RolledSpell = spell;
            await advances.PickAdvanceSpellCommand.ExecuteAsync(ulrike.AdvanceRolls[0]);
            await advances.PickAdvanceSpellCommand.ExecuteAsync(ulrike.AdvanceRolls[1]);
        }, async warriors =>
        {
            var known = await fixture.Warbands.AddWarriorSpellAsync(warriors.Single(w => w.Name == "Ulrike Brandt").Id, spell);
            known.DifficultyReduction = 1;
            await fixture.Warbands.SaveWarriorSpellAsync(known);
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(new Dictionary<int, int> { [spell.Id] = 3 }, result.SavedOf("Ulrike Brandt").SpellDifficultyReductions);
    });

    [Fact]
    public async Task Differences_ReportWarriorsTheSaveDidNotWrite()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors"]))!;
        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var captain = session.Opening.Warriors.First();
        var sword = await ItemAsync("equipment.sword");
        session.Register(new DelegateDraftContributor(DraftStage.AfterExperience, draft => draft.UpdateWarrior(captain.WarriorId, w => w with
        {
            Status = WarriorStatus.Dead,
            Experience = w.Experience + 3,
            HeadCount = 2,
            InjuryIds = [.. w.InjuryIds, 999],
            SkillIds = [.. w.SkillIds, 998],
            SpellIds = [.. w.SpellIds, 997],
            SpellDifficultyReductions = new Dictionary<int, int> { [997] = 1 },
            Equipment = [.. w.Equipment, (sword.Id, null, 1)],
            Profile = w.Profile with { WeaponSkill = w.Profile.WeaponSkill + 1 },
            IsLeader = false,
            RatingTraits = w.RatingTraits with { IsLargeCreature = true },
        })));
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(AllSteps()).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        var id = captain.WarriorId;
        var swordsInBase = captain.Equipment.Where(e => e.ItemId == sword.Id).Sum(e => e.Quantity);
        string[] expected =
        [
            $"Guerrier {id}, blessures : 999 en plus dans le brouillon.",
            $"Guerrier {id}, chef : non dans le brouillon, oui en base.",
            $"Guerrier {id}, compétences : 998 en plus dans le brouillon.",
            $"Guerrier {id}, effectif : 2 dans le brouillon, 1 en base.",
            $"Guerrier {id}, profil : {finalDraft.Warriors.First().Profile} dans le brouillon, {captain.Profile} en base.",
            $"Guerrier {id}, sorts : 997 en plus dans le brouillon.",
            $"Guerrier {id}, valeur : {finalDraft.Warriors.First().RatingTraits} dans le brouillon, {captain.RatingTraits} en base.",
            $"Guerrier {id}, sort 997, réduction de difficulté : 1 dans le brouillon, 0 en base.",
            $"Guerrier {id}, statut : Dead dans le brouillon, Active en base.",
            $"Guerrier {id}, XP : {captain.Experience + 3} dans le brouillon, {captain.Experience} en base.",
            $"Guerrier {id}, équipement {sword.Id} : {swordsInBase + 1} dans le brouillon, {swordsInBase} en base.",
        ];
        Assert.Equal(expected.Order(), WarbandDraftComparison.Differences(finalDraft, saved).Order());
    }

    /// <summary>Un promu n'a dans le brouillon qu'un id provisoire (-1) : il est comparé au guerrier que la base a en plus,
    /// et ses écarts sont signalés comme ceux des autres.</summary>
    [Fact]
    public async Task Differences_ReportPromotedHeroTheSaveWroteDifferently()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors"]))!;
        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var hero = (await fixture.Library.GetWarriorArchetypesAsync([warband.WarbandArchetypeId], Language)).First(a => a.IsHero);
        var created = await fixture.Warbands.RecruitWarriorAsync(warband.Id, hero, "Otto", headCount: 1);
        var inBase = (await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language)).Warriors.Single(w => w.WarriorId == created.Id);
        session.Register(new DelegateDraftContributor(DraftStage.AfterExperience,
            draft => draft.Warriors.Add(inBase with { WarriorId = -1, Experience = inBase.Experience + 3 })));
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(AllSteps()).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Equal([$"Guerrier -1 (créé {created.Id}), XP : {inBase.Experience + 3} dans le brouillon, {inBase.Experience} en base."],
            WarbandDraftComparison.Differences(finalDraft, saved));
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

        await new EndOfGameSave(AllSteps()).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Equal(new[] { $"Réserve, {axe.Name} : 0 dans le brouillon, 1 en base.", $"Réserve, {sword.Name} : 1 dans le brouillon, 0 en base." },
            WarbandDraftComparison.Differences(finalDraft, saved).Order());
    }

    [Fact]
    public async Task Differences_ReportTreasuryTheSaveDidNotWrite()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors"]))!;
        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales,
            draft => draft.TreasuryInput = draft.TreasuryInput with { RareItemsCost = 30 }));
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(AllSteps()).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Equal([$"Trésorerie : {saved.Treasury - 30} dans le brouillon, {saved.Treasury} en base."],
            WarbandDraftComparison.Differences(finalDraft, saved));
    }

    [Fact]
    public async Task Differences_ReportWyrdstoneTheSaveDidNotWrite()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors"]))!;
        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        session.Register(new DelegateDraftContributor(DraftStage.AfterInjuries, draft => draft.Wyrdstone += 2));
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(AllSteps()).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Equal([$"Pierre magique : {saved.Wyrdstone + 2} dans le brouillon, {saved.Wyrdstone} en base."],
            WarbandDraftComparison.Differences(finalDraft, saved));
    }

    [Fact]
    public async Task Differences_ReportFoundValueTheSaveDidNotWrite()
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors"]))!;
        var axe = await ItemAsync("equipment.axe");
        var axeStored = await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, axe);
        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales, draft =>
        {
            draft.Reserve.RemoveSource(axeStored.Id);
            draft.Reserve.Add(axe, null, 1, ReserveLineOrigin.Exploration, foundValueOverride: 3);
        }));
        var finalDraft = session.Draft(DraftStage.Final);

        await new EndOfGameSave(AllSteps()).ApplyAsync(new SaveContext { Language = Language, FinalDraft = finalDraft });

        var saved = await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language);
        Assert.Equal(new[] { $"Réserve, {axe.Name} : 0 dans le brouillon, 1 en base.", $"Réserve, {axe.Name}, valeur 3 : 1 dans le brouillon, 0 en base." },
            WarbandDraftComparison.Differences(finalDraft, saved).Order());
    }

    // --- Exploration et vente de pierre magique -------------------------------------------------------------------------

    /// <summary>Groupes Exploration et Blessures de bout en bout sur la bande d'exemple (trois Héros, donc trois dés, et deux
    /// groupes de 2) : dice est le jet d'Exploration, lu dans la table officielle, decide pose les choix de l'étape Résultat et
    /// de la vente. prepare complète la bande avant l'ouverture, warbandOfficialId fait passer la bande pour une autre
    /// (branches réservées). decideCaptives pose les décisions sur les captifs ; henchmen, les groupes qu'un captif tué peut
    /// rejoindre, par défaut ceux de la page : sans les groupes anéantis dans la bataille. trade achète et vend. L'enregistrement passe par les
    /// étapes des trois groupes et par la réserve.</summary>
    private async Task<ExplorationSaved> SaveExplorationAsync(int[] dice, Action<ExplorationStepsViewModel, IReadOnlyList<WarriorOutcomeRow>> decide,
        Func<Warband, Task>? prepare = null, string warbandOfficialId = "warband.reiklanders", FakeExplorationRoster? roster = null,
        Action<InjuryStepsViewModel>? decideCaptives = null, Func<IReadOnlyList<WarriorOutcomeRow>, IEnumerable<Warrior>>? henchmen = null,
        Action<TradingStepsViewModel>? trade = null)
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors", "Marksmen"]))!;
        if (prepare is not null) await prepare(warband);
        var equipment = await fixture.Library.GetEquipmentItemsAsync(Language);
        var archetypes = await fixture.Library.GetWarriorArchetypesAsync(
            (await fixture.Library.GetWarbandArchetypesAsync(Language)).Select(a => a.Id), Language);
        var warriors = await fixture.Warbands.GetWarriorsAsync(warband.Id, Language);
        var rows = warriors.Select(w => new WarriorOutcomeRow(AppText.Instance, w, w.Name, w.GainsExperience)).ToList();
        var session = new EndOfGameSession(await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language));
        var sequence = new PostBattleSequenceService(fixture.Warbands);
        var exploration = new ExplorationStepsViewModel(session, AppText.Instance, new FakeEndOfGameDialogs(),
            new ExplorationRewardService(fixture.Warbands), sequence);
        exploration.Load(warband, rows, new ExplorationCatalog(await fixture.Library.GetExplorationResultsAsync(Language),
            equipment.Where(e => e.OfficialId is not null).ToDictionary(e => e.OfficialId!),
            (await fixture.Library.GetSpecialRulesAsync(Language)).Where(r => r.OfficialId is not null).ToDictionary(r => r.OfficialId!),
            archetypes.Where(a => a.OfficialId is not null).ToDictionary(a => a.OfficialId!),
            new Dictionary<string, string>(), warbandOfficialId, equipment, (_, _) => Task.FromResult<WarriorArchetype?>(null)),
            roster ?? new FakeExplorationRoster { SurvivingLeader = warriors.Single(w => w.IsLeader) });
        var injuries = new InjuryStepsViewModel(session, AppText.Instance, new FakeEndOfGameDialogs(),
            new InjuryService(fixture.Warbands, fixture.Library), sequence, new FakeConnectedGame());
        injuries.Load(warband, rows, new InjuryCatalog([], _ => Task.FromResult<IReadOnlyList<WarbandArchetype>>([]),
            archetypes.First(a => a.OfficialId == OfficialIds.ZombieWarrior), IsUndeadWarband: warbandOfficialId == "warband.undead",
            IsPossessedWarband: false), new FakeInjuryRoster
            {
                Henchmen = henchmen?.Invoke(rows) ?? rows.Where(r => !r.Warrior.IsHero && !r.IsDead).Select(r => r.Warrior),
            });
        foreach (var contributor in exploration.Contributors.Append(exploration.ReserveItemsContributor).Concat(injuries.Contributors))
            session.Register(contributor);
        var postBattleTrading = new PostBattleTradingService(fixture.Warbands);
        var trading = new TradingStepsViewModel(session, AppText.Instance, _tradingDialogs, postBattleTrading,
            new SpellLearningService(fixture.Warbands), new RosterChangeService(fixture.Warbands));
        foreach (var contributor in trading.EquipmentContributors) session.Register(contributor);
        trading.Load(warband, rows, new TradingCatalog(warband.WarbandArchetypeId, equipment, []), new FakeTradingRoster(), new FakeTradingRecruits());
        exploration.PrepareRollStep();
        while (exploration.ExplorationDice.Count < dice.Length) exploration.IncrementExplorationDiceCommand.Execute(null);
        for (var i = 0; i < dice.Length; i++) exploration.ExplorationDice[i].ManualRoll = dice[i].ToString();

        decide(exploration, rows);
        decideCaptives?.Invoke(injuries);
        trade?.Invoke(trading);

        var steps = AllSteps([.. exploration.SaveSteps, .. injuries.SaveSteps, .. trading.SaveSteps,
            ReserveSaveStep.Create(postBattleTrading, session.Opening)]);
        var finalDraft = session.Draft(DraftStage.Final);
        var context = new SaveContext { Language = Language, FinalDraft = finalDraft };

        await new EndOfGameSave(steps).ApplyAsync(context);

        return new ExplorationSaved(session.Opening, finalDraft, await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, Language),
            (await fixture.Warbands.GetWarbandAsync(warband.Id))!, await fixture.Warbands.GetWarriorsAsync(warband.Id, Language), context.Sentences);
    }

    private sealed record ExplorationSaved(WarbandSnapshot Opening, WarbandDraft FinalDraft, WarbandSnapshot Saved, Warband Warband,
        IReadOnlyList<Warrior> Warriors, IReadOnlyList<string> Sentences);

    /// <summary>Boutique (2, 2) : 1 CO et, sur ce 1, un Porte-bonheur ; le total des dés (10) donne 2 pierres, dont une est
    /// vendue 35 CO par une bande de 7 guerriers.</summary>
    [Fact]
    public Task Exploration_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([2, 2, 6], (exploration, _) =>
        {
            exploration.ExplorationGoldAmount = "1";
            exploration.IncrementShardsToSellCommand.Execute(null);
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "The warband found 2 wyrdstone shard(s) while exploring.",
            "Treasury: +1 gc.",
            "The warband found 1x Lucky Charm (added to the inventory).",
            "The warband sells 1 wyrdstone shard(s) for 35 gc.",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal((result.Opening.Treasury + 1 + 35, result.Opening.Wyrdstone + 1), (result.Saved.Treasury, result.Saved.Wyrdstone));
        var found = Assert.Single(result.Saved.Reserve);
        Assert.Equal(("Lucky Charm", 1), (found.Item.Name, found.Quantity));
    });

    /// <summary>Bande de 7 dont le Capitaine perd le duel d'« Une Poignée d'Or », après la vente : la pierre reste vendue
    /// 35 CO, et non 40 comme par une bande de 6.</summary>
    [Fact]
    public Task WyrdstoneSale_LeaderKilledInDuel_SavedAtThePriceBeforeTheDuel() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([1, 2, 3], (exploration, rows) =>
        {
            exploration.IncrementShardsToSellCommand.Execute(null);
            rows.Single(r => r.Warrior.IsLeader).IsKilledInDuel = true;
        });

        Assert.Contains("The warband sells 1 wyrdstone shard(s) for 35 gc.", result.Sentences);
        Assert.Equal(result.Opening.Treasury + 35, result.Saved.Treasury);
        Assert.Equal(result.Opening.Treasury + 35, result.FinalDraft.Treasury);
    });

    private async Task<WarriorArchetype> ZombieAsync() => (await fixture.Library.GetWarriorArchetypesAsync(
        (await fixture.Library.GetWarbandArchetypesAsync(Language)).Select(a => a.Id), Language)).First(a => a.OfficialId == OfficialIds.ZombieWarrior);

    /// <summary>Prisonniers (3, 3, 3), Morts-Vivants : deux Zombies offerts à une bande qui n'en a pas forment un nouveau
    /// groupe.</summary>
    [Fact]
    public Task Exploration_FreeZombies_NewGroup() => InEnglishAsync(async () =>
    {
        var zombie = await ZombieAsync();

        var result = await SaveExplorationAsync([3, 3, 3], (exploration, _) => exploration.ExplorationItemQuantity = "2", warbandOfficialId: "warband.undead");

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["The warband found 2 wyrdstone shard(s) while exploring.", "The warband welcomes 2x Zombie for free."], result.Sentences);
        var group = result.Warriors.Single(w => w.WarriorArchetypeId == zombie.Id);
        Assert.Equal(("Zombie", 2, false), (group.Name, group.HeadCount, group.IsHero));
    });

    /// <summary>Les Zombies offerts rejoignent le groupe que la bande a déjà.</summary>
    [Fact]
    public Task Exploration_FreeZombies_JoinExistingGroup() => InEnglishAsync(async () =>
    {
        var zombie = await ZombieAsync();

        var result = await SaveExplorationAsync([3, 3, 3], (exploration, _) => exploration.ExplorationItemQuantity = "3",
            prepare: warband => fixture.Warbands.RecruitWarriorAsync(warband.Id, zombie, "The Dead", headCount: 2), warbandOfficialId: "warband.undead");

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Contains("The warband welcomes 3x Zombie for free.", result.Sentences);
        var group = result.Warriors.Single(w => w.WarriorArchetypeId == zombie.Id);
        Assert.Equal(("The Dead", 5), (group.Name, group.HeadCount));
    });

    /// <summary>Tout le groupe de Zombies de la bande meurt sur ses jets de Blessure ; le Zombie offert le rejoint avant que
    /// ces morts ne soient écrites, et le groupe survit avec cette seule figurine.</summary>
    [Fact]
    public Task Exploration_FreeZombies_JoinGroupWipedOutThisBattle() => InEnglishAsync(async () =>
    {
        var zombie = await ZombieAsync();

        var result = await SaveExplorationAsync([3, 3, 3], (exploration, rows) =>
        {
            var group = rows.Single(r => r.Warrior.Name == "The Dead");
            group.OutOfActionCount = 2;
            foreach (var figure in group.FigureInjuryRolls) figure.ManualRoll = "1";
            exploration.ExplorationItemQuantity = "1";
        }, prepare: warband => fixture.Warbands.RecruitWarriorAsync(warband.Id, zombie, "The Dead", headCount: 2), warbandOfficialId: "warband.undead");

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        var group = result.Warriors.Single(w => w.WarriorArchetypeId == zombie.Id);
        Assert.Equal((WarriorStatus.Active, 1), (group.Status, group.HeadCount));
    });

    /// <summary>Groupe de Zombies anéanti dans la bataille, puis reformé par un Zombie offert : un captif tué le rejoint, si
    /// la liste des groupes le contient encore. Deux figurines, dans le brouillon comme en base.</summary>
    [Fact]
    public Task Exploration_CaptiveZombie_JoinsGroupReformedByFreeZombie() => InEnglishAsync(async () =>
    {
        var result = await SaveWipedZombiesReformedWithCaptiveAsync(rows => rows.Where(r => !r.Warrior.IsHero).Select(r => r.Warrior));

        var group = Assert.Single(result.Warriors, w => w.Name == "The Dead");
        Assert.Equal((WarriorStatus.Active, 2), (group.Status, group.HeadCount));
        var projected = result.FinalDraft.Warriors.Single(w => w.WarriorId == group.Id);
        Assert.Equal((WarriorStatus.Active, 2), (projected.Status, projected.HeadCount));
        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
    });

    /// <summary>Même partie avec la liste des groupes de la page, qui exclut le groupe anéanti dans la bataille : le captif tué
    /// forme un nouveau groupe, à côté du groupe reformé.</summary>
    [Fact]
    public Task Exploration_CaptiveZombie_WithoutTheWipedOutGroup_FormsANewGroup() => InEnglishAsync(async () =>
    {
        var zombie = await ZombieAsync();

        var result = await SaveWipedZombiesReformedWithCaptiveAsync(henchmen: null);

        Assert.Equal([("The Dead", 1), ("Zombie", 1)],
            result.Warriors.Where(w => w.WarriorArchetypeId == zombie.Id).Select(w => (w.Name, w.HeadCount)).Order());
        Assert.Equal([("The Dead", 1), ("Zombie", 1)], ProjectedGroups(result, zombie));
        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
    });

    /// <summary>Bande sans Zombies : le premier captif tué crée le groupe, le second le rejoint.</summary>
    [Fact]
    public Task CaptiveZombies_WithoutZombies_FormOneGroup() => InEnglishAsync(async () =>
    {
        var zombie = await ZombieAsync();

        var result = await SaveExplorationAsync([1, 2, 4], (_, _) => { }, warbandOfficialId: "warband.undead",
            decideCaptives: injuries => KillCaptives(injuries, 2));

        var group = Assert.Single(result.Warriors, w => w.WarriorArchetypeId == zombie.Id);
        Assert.Equal(("Zombie", 2), (group.Name, group.HeadCount));
        Assert.Equal([("Zombie", 2)], ProjectedGroups(result, zombie));
        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
    });

    /// <summary>Bande sans Zombies : le Zombie offert par les Prisonniers (3, 3, 3) et les deux captifs tués forment deux groupes
    /// de même type et de même nom, celui de l'Exploration créé le premier.</summary>
    [Fact]
    public Task CaptiveZombies_BesideFreeZombies_FormTheirOwnGroup() => InEnglishAsync(async () =>
    {
        var zombie = await ZombieAsync();

        var result = await SaveExplorationAsync([3, 3, 3], (exploration, _) => exploration.ExplorationItemQuantity = "1",
            warbandOfficialId: "warband.undead", decideCaptives: injuries => KillCaptives(injuries, 2));

        Assert.Equal([("Zombie", 1), ("Zombie", 2)],
            result.Warriors.Where(w => w.WarriorArchetypeId == zombie.Id).OrderBy(w => w.Id).Select(w => (w.Name, w.HeadCount)));
        Assert.Equal([("Zombie", 1), ("Zombie", 2)], ProjectedGroups(result, zombie));
        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
    });

    private static void KillCaptives(InjuryStepsViewModel injuries, int count)
    {
        injuries.HasCapturedEnemies = true;
        injuries.CapturedEnemyCount = count;
        foreach (var captive in injuries.CapturedEnemies)
            captive.SelectedFateLabel = AppText.Instance["CapturedEnemyFateKilledForZombie"];
    }

    /// <summary>Nom et effectif des groupes de ce type dans le brouillon final.</summary>
    private static IEnumerable<(string Name, int HeadCount)> ProjectedGroups(ExplorationSaved result, WarriorArchetype archetype) =>
        result.FinalDraft.Warriors.Where(w => w.CreationKey.WarriorArchetypeId == archetype.Id).Select(w => (w.CreationKey.Name, w.HeadCount)).Order();

    /// <summary>Morts-Vivants : les deux Zombies de la bande meurent sur leurs jets, les Prisonniers (3, 3, 3) en offrent un, et
    /// un captif est tué.</summary>
    private async Task<ExplorationSaved> SaveWipedZombiesReformedWithCaptiveAsync(
        Func<IReadOnlyList<WarriorOutcomeRow>, IEnumerable<Warrior>>? henchmen)
    {
        var zombie = await ZombieAsync();
        return await SaveExplorationAsync([3, 3, 3], (exploration, rows) =>
        {
            var group = rows.Single(r => r.Warrior.Name == "The Dead");
            group.OutOfActionCount = 2;
            foreach (var figure in group.FigureInjuryRolls) figure.ManualRoll = "1";
            exploration.ExplorationItemQuantity = "1";
        }, prepare: warband => fixture.Warbands.RecruitWarriorAsync(warband.Id, zombie, "The Dead", headCount: 2), warbandOfficialId: "warband.undead",
        decideCaptives: injuries => KillCaptives(injuries, 1), henchmen: henchmen);
    }

    /// <summary>Prisonniers (3, 3, 3), autres bandes : 8 CO d'escorte, et un prisonnier rejoint les Guerriers contre le prix
    /// de leur équipement (Dague 2, Hache 5, Bouclier 5).</summary>
    [Fact]
    public Task Exploration_EquippedPrisoner_JoinsGroup() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([3, 3, 3], (exploration, _) =>
        {
            exploration.ExplorationGoldAmount = "8";
            exploration.SelectedEquippedHenchmanGroupOption = exploration.EquippedHenchmanGroupOptions.Single(o => o.Group?.Warrior.Name == "Warriors");
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "The warband found 2 wyrdstone shard(s) while exploring.",
            "Treasury: +8 gc.",
            "A prisoner joins the Warriors group as a new Henchman (equipment: 12 gc).",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal(3, result.Warriors.Single(w => w.Name == "Warriors").HeadCount);
        Assert.Equal(result.Opening.Treasury + 8 - 12, result.Saved.Treasury);
    });

    /// <summary>Quatre Guerriers dont un meurt, un prisonnier équipé les rejoint (12 CO, 8 CO d'escorte) : les quatre haches
    /// vendues ensuite sont payées 2 CO chacune.</summary>
    [Fact]
    public Task EquippedPrisoner_ThenGroupSale_EveryAxePaid() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([3, 3, 3], (exploration, rows) =>
        {
            var group = rows.Single(r => r.Warrior.Name == "Warriors");
            group.OutOfActionCount = 1;
            group.FigureInjuryRolls[0].ManualRoll = "1";
            exploration.ExplorationGoldAmount = "8";
            exploration.SelectedEquippedHenchmanGroupOption = exploration.EquippedHenchmanGroupOptions.Single(o => o.Group == group);
        }, async warband =>
        {
            var group = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.Name == "Warriors");
            group.HeadCount = 4;
            await fixture.Warbands.SaveWarriorAsync(group);
        }, trade: trading => Sell(trading, "Warriors", "Axe", 1));

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal("Axe × 4 sold for 8 gc.", result.Sentences[^1]);
        Assert.Equal(result.Opening.Treasury + 8 - 12 + 8, result.Saved.Treasury);
        var saved = result.Warriors.Single(w => w.Name == "Warriors");
        Assert.Equal(4, saved.HeadCount);
        Assert.Equal(["Dagger", "Shield"], saved.Equipment.Select(e => e.NameDisplay).Order());
    });

    /// <summary>Une Faveur Rendue (6, 6, 6) : l'Ogre rejoint la bande gratuitement, avec le lot choisi (deux Épées), sa solde
    /// de la prochaine partie déjà réglée.</summary>
    [Fact]
    public Task Exploration_FreeHiredSword_JoinsWithLoadoutAndPrepaidUpkeep() => InEnglishAsync(async () =>
    {
        var ogre = (await fixture.Library.GetHiredSwordsAsync(Language)).Single(h => h.OfficialId == "hiredsword.ogre-bodyguard");
        var equipment = await fixture.Library.GetEquipmentItemsAsync(Language);

        var result = await SaveExplorationAsync([6, 6, 6], (exploration, _) =>
        {
            exploration.FreeHiredSwordLoadout = HiredSwordLoadoutPick.For(ogre, 1, equipment);
            exploration.SelectedFreeHiredSword = ogre;
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "The warband found 4 wyrdstone shard(s) while exploring.",
            "Exploration: Returning a Favour.",
            "Ogre Bodyguard joins the warband free of charge for the next battle (Returning a Favour).",
        ];
        Assert.Equal(history, result.Sentences);
        var recruited = result.Warriors.Single(w => w.IsHiredSword);
        Assert.Equal((ogre.Id, true), (recruited.HiredSwordId, recruited.HiredSwordUpkeepPrepaid));
        Assert.Equal([("Light Armour", 1), ("Sword", 2)], recruited.Equipment.Select(e => (e.Item.Name, e.Quantity)).Order());
        Assert.Equal(result.Opening.Treasury, result.Saved.Treasury);
    });

    /// <summary>Sanctuaire (2, 2, 2, 2), Chasseurs de Sorcières : 9 CO de reliques et l'Épée du Capitaine bénie. La bénédiction
    /// n'est pas dans le brouillon : elle se lit en base.</summary>
    [Fact]
    public Task Exploration_WeaponBlessing_WrittenOnTheCarriedWeapon() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([2, 2, 2, 2], (exploration, _) =>
        {
            exploration.ExplorationGoldAmount = "9";
            exploration.SelectedWeaponBlessingOption = exploration.WeaponBlessingOptions
                .Single(o => o.Hero?.Warrior.Name == "Gunther Hassel" && o.Equipment?.Item.Name == "Sword");
        }, warbandOfficialId: "warband.witch-hunters");

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "The warband found 2 wyrdstone shard(s) while exploring.",
            "Treasury: +9 gc.",
            "Gunther Hassel blesses a weapon: Sword.",
        ];
        Assert.Equal(history, result.Sentences);
        var blessed = Assert.Single(result.Warriors.SelectMany(w => w.Equipment.Select(e => (w.Name, Line: e))), e => e.Line.BlessingRule is not null);
        Assert.Equal(("Gunther Hassel", "Sword", OfficialIds.BlessedWeaponRule), (blessed.Name, blessed.Line.Item.Name, blessed.Line.BlessingRule!.OfficialId));
    });

    /// <summary>Entrée des Catacombes (cinq 6) : la relance est acquise la première fois ; la suivante n'ajoute rien, pas même
    /// une phrase.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Exploration_Catacombs_RerollAcquiredOnce(bool alreadyAcquired) => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([6, 6, 6, 6, 6], (_, _) => { }, prepare: warband =>
        {
            warband.HasCatacombReroll = alreadyAcquired;
            return fixture.Warbands.SaveWarbandAsync(warband);
        });

        Assert.True(result.Warband.HasCatacombReroll);
        List<string> history = ["The warband found 5 wyrdstone shard(s) while exploring.", "Exploration: Entrance to the Catacombs."];
        if (!alreadyAcquired)
            history.Add("The warband discovers an Entrance to the Catacombs: it may now re-roll one dice on every future Exploration roll.");
        Assert.Equal(history, result.Sentences);
    });

    /// <summary>Traînard (4, 4), Possédés : 1 XP au chef.</summary>
    [Fact]
    public Task Exploration_LeaderExperience_Saved() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([4, 4, 1], (_, _) => { }, warbandOfficialId: "warband.cult-of-the-possessed");

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["The warband found 2 wyrdstone shard(s) while exploring.", "Gunther Hassel gains 1 Experience."], result.Sentences);
        var leader = result.Warriors.Single(w => w.IsLeader);
        Assert.Equal(result.Opening.Warriors.Single(w => w.WarriorId == leader.Id).Experience + 1, leader.Experience);
    });

    /// <summary>Le chef n'a pas survécu : le bonus est perdu, l'Historique garde la note du résultat.</summary>
    [Fact]
    public Task Exploration_LeaderAbsent_ExperienceLost() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([4, 4, 1], (_, _) => { },
            warbandOfficialId: "warband.cult-of-the-possessed", roster: new FakeExplorationRoster());

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal("The warband found 2 wyrdstone shard(s) while exploring.", result.Sentences[0]);
        Assert.StartsWith("Exploration: Possessed warbands can sacrifice the ", result.Sentences[1]);
        Assert.Matches(@"[^.]\.$", result.Sentences[1]);
        Assert.Equal(2, result.Sentences.Count);
        Assert.Equal(result.Opening.Warriors.Select(w => w.Experience), result.Saved.Warriors.Select(w => w.Experience));
    });

    /// <summary>Traînard, autres bandes : un dé de plus à la prochaine Exploration, et le rappel de la partie précédente est
    /// effacé.</summary>
    [Fact]
    public Task Exploration_Reminders_ReplacedByThisGame() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([4, 4, 1], (_, _) => { }, prepare: warband =>
        {
            warband.NextGameNote = "Old note";
            return fixture.Warbands.SaveWarbandAsync(warband);
        });
        Assert.Equal((true, null), (result.Warband.PendingExplorationBonusDie, result.Warband.NextGameNote));

        // Cimetière (5, 5, 5, 5) : la haine des Chasseurs de Sorcières, à la prochaine partie.
        var graveyard = await SaveExplorationAsync([5, 5, 5, 5], (exploration, _) => exploration.ExplorationGoldAmount = "10");
        Assert.False(graveyard.Warband.PendingExplorationBonusDie);
        Assert.Contains("Witch Hunters", graveyard.Warband.NextGameNote);
    });

    /// <summary>XP répartie (Prisonniers, Possédés) entre un Héros engagé et un promu : la phrase les annonce tous les deux,
    /// seule l'XP du Héros engagé est écrite ici (celle du promu l'est avec sa promotion).</summary>
    [Fact]
    public Task Exploration_DistributedExperience_PromotedHeroOnlyAnnounced() => InEnglishAsync(async () =>
    {
        var promoted = new WarriorOutcomeRow(AppText.Instance, new Warrior { Id = 9000, Name = "Otto", IsHero = true }, "Hero", gainsExperience: true);
        var roster = new FakeExplorationRoster();
        roster.PromotedHeroRows.Add(promoted);

        var result = await SaveExplorationAsync([3, 3, 3], (exploration, rows) =>
        {
            exploration.DistributedExperienceTotal = "3";
            var klaus = rows.Single(r => r.Warrior.Name == "Klaus");
            exploration.IncrementDistributedExperienceCommand.Execute(klaus);
            exploration.IncrementDistributedExperienceCommand.Execute(klaus);
            exploration.IncrementDistributedExperienceCommand.Execute(promoted);
        }, warbandOfficialId: "warband.cult-of-the-possessed", roster: roster);

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["The warband found 2 wyrdstone shard(s) while exploring.",
            "Experience distributed among the Heroes: Klaus (+2), Otto (+1)."], result.Sentences);
        var saved = result.Warriors.Single(w => w.Name == "Klaus");
        Assert.Equal(result.Opening.Warriors.Single(w => w.WarriorId == saved.Id).Experience + 2, saved.Experience);
    });

    /// <summary>Puits (1, 1) : raté, le Héros est malade ; réussi, une pierre de plus.</summary>
    [Theory]
    [InlineData("6", "Klaus is unavailable and will miss the next game.", 1)]
    [InlineData("1", "The warband found 1 shard(s) of wyrdstone.", 2)]
    public Task Exploration_Well_SickHeroOrShard(string roll, string sentence, int shards) => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([1, 1, 3], (exploration, _) =>
        {
            exploration.SelectedStatTestHeroOption = exploration.StatTestHeroOptions.Single(o => o.Hero?.Warrior.Name == "Klaus");
            exploration.StatTestRoll = roll;
        });

        Assert.Equal(["The warband found 1 wyrdstone shard(s) while exploring.", sentence], result.Sentences);
        Assert.Equal(result.Opening.Wyrdstone + shards, result.Saved.Wyrdstone);
    });

    /// <summary>La Fosse (six 1) : un Héros envoyé, sous-jet 1, est dévoré.</summary>
    [Fact]
    public Task Exploration_Pit_DevouredHeroAnnounced() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([1, 1, 1, 1, 1, 1], (exploration, _) =>
        {
            exploration.SelectedSentHeroOption = exploration.SentHeroOptions.Single(o => o.Hero?.Warrior.Name == "Klaus");
            exploration.ExplorationSubRoll = "1";
        });

        Assert.Equal(["The warband found 2 wyrdstone shard(s) while exploring.", "Klaus was sent into the Pit and devoured by its guardians."],
            result.Sentences);
    });

    /// <summary>Charrette renversée (5, 5) sur 5 : une Épée et une Dague ornées.</summary>
    [Fact]
    public Task Exploration_OverturnedCart_TwoItems() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([5, 5, 1], (exploration, _) => exploration.ExplorationSubRoll = "5");

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["The warband found 2 wyrdstone shard(s) while exploring.", "The warband found 1x Sword (added to the inventory).",
            "The warband found 1x Dagger (added to the inventory)."], result.Sentences);
        Assert.Equal(["Dagger", "Sword"], result.Saved.Reserve.Select(l => l.Item.Name).Order());
    });

    /// <summary>Villa d'un noble (six 6) sur 5 : un artefact tiré sur la table.</summary>
    [Fact]
    public Task Exploration_NobleVilla_Artefact() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([6, 6, 6, 6, 6, 6], (exploration, _) =>
        {
            exploration.ExplorationSubRoll = "5";
            exploration.ArtefactRoll = "1";
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["The warband found 7 wyrdstone shard(s) while exploring.", "The warband found 1x Boots and Rope of Pieter (added to the inventory)."], result.Sentences);
    });

    /// <summary>Bâtiment éventré (cinq 5) : 3 pierres, et le chef réussit son test, un Chien de
    /// guerre.</summary>
    [Fact]
    public Task Exploration_ShatteredBuilding_ShardsAndWardog() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([5, 5, 5, 5, 5], (exploration, _) =>
        {
            exploration.ExplorationWyrdstoneAmount = "3";
            exploration.BonusStatTestRoll = "2";
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Equal(["The warband found 5 wyrdstone shard(s) while exploring.", "The warband found 3 shard(s) of wyrdstone.",
            "The warband found 1x Wardog (added to the inventory)."], result.Sentences);
        Assert.Equal(result.Opening.Wyrdstone + 5 + 3, result.Saved.Wyrdstone);
    });

    /// <summary>Trésor caché (six 2) : chaque ligne passée a sa phrase, une ligne ratée n'en a pas.</summary>
    [Fact]
    public Task Exploration_HiddenTreasure_OneSentencePerPassedLine() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([2, 2, 2, 2, 2, 2], (exploration, _) =>
        {
            foreach (var entry in exploration.IndependentOutcomeEntries.Where(e => !e.IsAuto)) entry.CheckRoll = "1";
            exploration.IndependentOutcomeEntries.Single(e => e is { IsAuto: true, IsGold: true }).AmountRoll = "70";
            var shards = exploration.IndependentOutcomeEntries.Single(e => e.IsWyrdstone);
            shards.CheckRoll = "4";
            shards.AmountRoll = "2";
            exploration.IndependentOutcomeEntries.Single(e => e.Outcome.EquipmentItemOfficialId == "equipment.heavy-armour").CheckRoll = "5";
            var artefactLine = exploration.IndependentOutcomeEntries.Single(e => e.IsArtefact);
            artefactLine.CheckRoll = "6";
            artefactLine.ArtefactRoll = "2";
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        string[] history =
        [
            "The warband found 3 wyrdstone shard(s) while exploring.",
            "Treasury: +70 gc.",
            "The warband found 2 shard(s) of wyrdstone.",
            "The warband found 1x Heavy Armour (added to the inventory).",
            "The warband found 1x The Count of Ventimiglia's Misericordia (added to the inventory).",
        ];
        Assert.Equal(history, result.Sentences);
        Assert.Equal((result.Opening.Treasury + 70, result.Opening.Wyrdstone + 3 + 2), (result.Saved.Treasury, result.Saved.Wyrdstone));
    });

    /// <summary>Deux pierres choisies, puis le jet d'Exploration refait n'en trouve qu'une : une seule est vendue, 35 CO.</summary>
    [Fact]
    public Task Exploration_SaleBoundedByStock_SavedEqualsFinalDraft() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([1, 4, 6], (exploration, _) =>
        {
            exploration.IncrementShardsToSellCommand.Execute(null);
            exploration.IncrementShardsToSellCommand.Execute(null);
            exploration.ExplorationDice[1].ManualRoll = "2";
            exploration.ExplorationDice[2].ManualRoll = "2";
        });

        Assert.Empty(WarbandDraftComparison.Differences(result.FinalDraft, result.Saved));
        Assert.Contains("The warband sells 1 wyrdstone shard(s) for 35 gc.", result.Sentences);
        Assert.Equal(0, result.Saved.Wyrdstone);
    });

    [Fact]
    public Task Exploration_NothingSold_NoSentence() => InEnglishAsync(async () =>
    {
        var result = await SaveExplorationAsync([1, 4, 6], (_, _) => { });

        Assert.Equal(["The warband found 2 wyrdstone shard(s) while exploring."], result.Sentences);
        Assert.Equal((result.Opening.Treasury, result.Opening.Wyrdstone + 2), (result.Saved.Treasury, result.Saved.Wyrdstone));
    });
}

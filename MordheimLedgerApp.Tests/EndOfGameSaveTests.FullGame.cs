using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests;

/// <summary>Deux parties complètes sur la bande d'exemple, jouées d'étape en étape par l'assistant puis enregistrées. Tous les jets sont
/// saisis à la main. L'Historique attendu a été relevé en jouant les mêmes saisies avec EndOfGamePageViewModel, l'assistant d'avant la
/// tranche 11 (commit 64c67a4).</summary>
public partial class EndOfGameSaveTests
{
    /// <summary>Ce que le joueur saisit sur chaque étape avant Suivant.</summary>
    private sealed class Decisions : Dictionary<StepKind, Func<EndOfGameWizardViewModel, Task>>
    {
        public void Add(StepKind step, Action<EndOfGameWizardViewModel> decide) => Add(step, wizard =>
        {
            decide(wizard);
            return Task.CompletedTask;
        });
    }

    private sealed record PlayedGame(WarbandDraft FinalDraft, int ProjectedRating, int SavedRating, WarbandSnapshot Saved,
        string History);

    private async Task<Warband> CreateSampleInGameAsync(string language)
    {
        string[] groups = language == "fr" ? ["Guerriers", "Tireurs"] : ["Warriors", "Marksmen"];
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, language, "The Bleeding Roses", groups))!;
        warband.GameInProgress = true;
        await fixture.Warbands.SaveWarbandAsync(warband);
        return warband;
    }

    /// <summary>Joue la partie jusqu'au Récapitulatif, l'enregistre et relit la bande.</summary>
    private async Task<PlayedGame> PlayFullGameAsync(Warband warband, string language, Decisions decisions)
    {
        var previousLanguage = AppText.Instance.Language;
        try
        {
            AppText.Instance.Language = language;
            var entriesBefore = (await fixture.Warbands.GetHistoryEntriesAsync(warband.Id)).Select(e => e.Id).ToHashSet();
            var wizard = await OpenWizardAsync(warband.Id);
            var decided = new HashSet<StepKind>();
            while (!wizard.IsLastStep)
            {
                var kind = wizard.CurrentStepKind;
                if (decisions.TryGetValue(kind, out var decide))
                {
                    await decide(wizard);
                    decided.Add(kind);
                }
                var step = wizard.StepIndex;
                await wizard.NextCommand.ExecuteAsync(null);
                Assert.True(wizard.StepIndex == step + 1, $"Suivant n'avance pas de l'étape {kind}.");
            }
            Assert.Equal(decisions.Keys.Order(), decided.Order());

            var (draft, projected) = RecapOf(wizard);
            await wizard.FinishCommand.ExecuteAsync(null);

            return new PlayedGame(draft, projected, await fixture.Warbands.GetWarbandRatingAsync(warband.Id),
                await WarbandSnapshot.LoadAsync(fixture.Warbands, warband.Id, language),
                Assert.Single(await fixture.Warbands.GetHistoryEntriesAsync(warband.Id), e => !entriesBefore.Contains(e.Id)).Text);
        }
        finally
        {
            AppText.Instance.Language = previousLanguage;
        }
    }

    private static (WarbandDraft FinalDraft, int ProjectedRating) RecapOf(EndOfGameWizardViewModel wizard) =>
        (wizard.FinalDraft, wizard.Recap.ProjectedWarbandRating);

    private static WarriorOutcomeRow RowOf(EndOfGameWizardViewModel wizard, string warrior) => wizard.WarriorRows.Single(r => r.Warrior.Name == warrior);

    /// <summary>Une partie où rien ne se passe : des dés d'Exploration tous différents, 7 PX de vétérans, aucune XP.</summary>
    private static Decisions QuietGame() => new()
    {
        { StepKind.Experience, w => GainExperience(w) },
        { StepKind.ExplorationRoll, w => RollExploration(w, w.Exploration.ExplorationDice.Select((_, i) => $"{i + 1}").ToArray()) },
        { StepKind.AvailableVeterans, w => w.Recruitment.VeteranExperienceRoll = "7" },
    };

    /// <summary>L'XP saisie pour les guerriers nommés, 0 pour les autres (l'assistant en propose une à chacun).</summary>
    private static void GainExperience(EndOfGameWizardViewModel wizard, params (string Warrior, string Experience)[] gains)
    {
        foreach (var row in wizard.WarriorRows.Where(r => !r.IsDead)) row.ExperienceGainedText = "0";
        foreach (var (warrior, experience) in gains) RowOf(wizard, warrior).ExperienceGainedText = experience;
    }

    private static void RollExploration(EndOfGameWizardViewModel wizard, params string[] dice)
    {
        Assert.Equal(dice.Length, wizard.Exploration.ExplorationDice.Count);
        foreach (var (die, roll) in wizard.Exploration.ExplorationDice.Zip(dice)) die.ManualRoll = roll;
    }

    private async Task<EquipmentItem> ItemInAsync(string language, string officialId) =>
        (await fixture.Library.GetEquipmentItemsAsync(language)).Single(i => i.OfficialId == officialId);

    // --- Partie courante ------------------------------------------------------------------------------------------------

    /// <summary>Klaus blessé à la jambe ; Ulrike progresse ; une Boutique (1 CO et un Porte-bonheur) ; deux pierres vendues ; des Herbes
    /// curatives trouvées par le chef ; une hache achetée, la lance de Klaus vendue ; Otto, Champion, prend la hache et achète une épée ;
    /// un vétéran rejoint les Guerriers ; les Herbes passent à Klaus.</summary>
    private Decisions OrdinaryGame(string language) => new()
    {
        { StepKind.Result, w => w.Result.ScenarioName = "Skirmish" },
        {
            StepKind.ScenarioRewards, w =>
            {
                w.Result.ScenarioGoldText = "25";
                w.Result.ScenarioWyrdstoneText = "2";
            }
        },
        { StepKind.OutOfAction, w => RowOf(w, "Klaus").IsOutOfAction = true },
        { StepKind.Injury, w => w.CurrentInjuryWarrior!.ManualRoll = "22" },
        { StepKind.Experience, w => GainExperience(w, ("Gunther Hassel", "2"), ("Ulrike Brandt", "3"), ("Klaus", "1")) },
        {
            StepKind.Advance, w =>
            {
                var advance = w.CurrentAdvanceRolls!.Single();
                advance.ManualRoll = "7";
                advance.SelectedChoiceLabel = advance.ChoiceOptions[0];
            }
        },
        { StepKind.ExplorationRoll, w => RollExploration(w, "2", "2", "5") },
        { StepKind.ExplorationResult, w => w.Exploration.ExplorationGoldAmount = "1" },
        {
            StepKind.WyrdstoneSale, w =>
            {
                for (var i = 0; i < 2; i++) w.Exploration.IncrementShardsToSellCommand.Execute(null);
            }
        },
        { StepKind.AvailableVeterans, w => w.Recruitment.VeteranExperienceRoll = "9" },
        {
            StepKind.RareItems, async w =>
            {
                var search = w.Trading.RareItemSearchEntries.Single(e => e.HeroName == "Gunther Hassel");
                search.SelectedItem = await ItemInAsync(language, "equipment.healing-herbs");
                search.Roll = "12";
            }
        },
        { StepKind.RareItemPurchase, w => w.Trading.RareItemsWithResults.Single().PriceRoll = "5" },
        {
            StepKind.EquipmentTrading, async w =>
            {
                var axe = await ItemInAsync(language, "equipment.axe");
                _wizardDialogs.PickedEquipment = () => [axe];
                await w.Trading.AddReserveEquipmentCommand.ExecuteAsync(null);
                _wizardDialogs.Sell = lines => lines.Single(l => l.CarrierName == "Klaus" && l.Item.OfficialId == "equipment.spear").SelectedQuantity = 1;
                await w.Trading.AddSaleEquipmentCommand.ExecuteAsync(null);
            }
        },
        {
            StepKind.RecruitHeroesCount,
            w => w.Recruitment.IncrementRecruitCommand.Execute(w.Recruitment.HeroRecruitRows.Single(r => r.Archetype.OfficialId == "warrior.reiklanders.champion"))
        },
        {
            StepKind.RecruitHeroDetail, async w =>
            {
                var (axe, sword) = (await ItemInAsync(language, "equipment.axe"), await ItemInAsync(language, "equipment.sword"));
                w.CurrentRecruitHeroSlot!.Name = "Otto";
                _wizardDialogs.PickedEquipment = () => [axe, sword];
                await w.Recruitment.AddRecruitEquipmentCommand.ExecuteAsync(w.CurrentRecruitHeroSlot);
            }
        },
        {
            StepKind.RecruitVeteranTopUp,
            w => w.Recruitment.IncrementHenchmanTopUpCommand.Execute(w.Recruitment.ExistingHenchmanTopUps.Single(t => t.Name is "Warriors" or "Guerriers"))
        },
        {
            StepKind.EquipmentReallocation, async w =>
            {
                _wizardDialogs.ActionSheetChoice = names => names.ToList().IndexOf("Klaus");
                await w.Trading.MoveReallocationItemCommand.ExecuteAsync(w.Trading.ReallocationCarriers.Single(c => c.IsReserve).Items
                    .Single(i => i.Item.OfficialId == "equipment.healing-herbs"));
            }
        },
    };

    [Theory]
    [InlineData("fr",
        "Bataille (Skirmish) : Victoire. Le scénario a rapporté 25 CO. "
        + "Le scénario a rapporté 2 éclat(s) de pierre magique. "
        + "La bande a trouvé 2 éclat(s) de pierre magique en explorant. Trésorerie : +1 CO. "
        + "La bande a trouvé 1x Porte-Bonheur (ajouté à l'inventaire). Gunther Hassel a gagné 2 PX. "
        + "Ulrike Brandt a gagné 3 PX. Ulrike Brandt a progressé : CC +1. Klaus a gagné 1 PX. "
        + "Klaus a été mis hors de combat : Blessure à la jambe : Mouvement -1 de façon permanente. "
        + "La bande vend 2 éclat(s) de pierre magique pour 50 CO. "
        + "Vétérans disponibles ce jour pour renforcer les groupes d'Hommes de main : 9 PX (non cumulables). "
        + "Gunther Hassel déniche un objet rare : Herbes Curatives. Hache acheté et versé dans la réserve. "
        + "Lance vendu pour 5 CO. Otto le Champion rejoint la bande (recrutement). "
        + "1 recrue(s) supplémentaire(s) ajoutée(s) au groupe Guerriers. Herbes Curatives rejoint Klaus.")]
    [InlineData("en",
        "Battle (Skirmish): Victory. The scenario earned 25 gc. The scenario earned 2 wyrdstone shard(s). "
        + "The warband found 2 wyrdstone shard(s) while exploring. Treasury: +1 gc. "
        + "The warband found 1x Lucky Charm (added to the inventory). Gunther Hassel gained 2 XP. "
        + "Ulrike Brandt gained 3 XP. Ulrike Brandt advanced: WS +1. Klaus gained 1 XP. "
        + "Klaus was taken out of action: Leg wound: Movement permanently reduced by 1. "
        + "The warband sells 2 wyrdstone shard(s) for 50 gc. "
        + "Veterans available today to reinforce Henchman groups: 9 XP (doesn't carry over). "
        + "Gunther Hassel finds a rare item: Healing Herbs. Axe bought and added to the stash. Spear sold for 5 gc. "
        + "Otto the Champion joins the warband (recruitment). 1 new recruit(s) added to the Warriors group. "
        + "Healing Herbs moves to Klaus.")]
    public async Task FullGame_SavedEqualsFinalDraft(string language, string history)
    {
        var warband = await CreateSampleInGameAsync(language);

        var game = await PlayFullGameAsync(warband, language, OrdinaryGame(language));

        Assert.Empty(WarbandDraftComparison.Differences(game.FinalDraft, game.Saved));
        Assert.Equal(history, game.History);
        Assert.Equal((87, 87), (game.ProjectedRating, game.SavedRating));
        // Scénario 25, Boutique 1, pierres 50, Herbes -25, hache -5, lance 5, Otto -35 et son épée -10, vétéran -25, sa hache et son bouclier -10.
        Assert.Equal((-29, 2), (game.Saved.Treasury - warband.Treasury, game.Saved.Wyrdstone));
        var charm = Assert.Single(game.Saved.Reserve);
        Assert.Equal(("equipment.lucky-charm", 1), (charm.Item.OfficialId, charm.Quantity));
    }

    // --- Partie chargée -------------------------------------------------------------------------------------------------

    /// <summary>500 CO, quatre épées en réserve, Grom le Gladiateur engagé ; Klaus a pris une Ombre cramoisie avant la bataille.</summary>
    private async Task<Warband> CreateBusyWarbandAsync()
    {
        var warband = await CreateSampleInGameAsync(Language);
        warband.Treasury = 500;
        await fixture.Warbands.SaveWarbandAsync(warband);
        await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, await ItemAsync("equipment.sword"), 4);
        await fixture.Warbands.RecruitHiredSwordAsync(warband.Id,
            (await fixture.Library.GetHiredSwordsAsync(Language)).Single(h => h.OfficialId == "hiredsword.pit-fighter"), "Grom", []);
        var klaus = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.Name == "Klaus");
        await fixture.Warbands.AddWarriorEquipmentAsync(klaus.Id, await ItemAsync("equipment.crimson-shade"));
        var shade = (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.Name == "Klaus").Equipment
            .Single(e => e.Item.OfficialId == "equipment.crimson-shade");
        await fixture.Warbands.ReplaceGameItemUsesAsync(warband.Id,
            [new GameItemUse { WarbandId = warband.Id, WarriorId = klaus.Id, EquipmentItemId = shade.Item.Id, WarriorEquipmentId = shade.Id }]);
        return warband;
    }

    /// <summary>Gunther, le chef, meurt ; un captif est vendu ; l'Ombre cramoisie rend Klaus plus vif ; un des Guerriers, Otto, devient Héros et
    /// prend la tête de la bande ; la solde de Grom est payée et un Ogre engagé ; une épée de la réserve passe à Ulrike.</summary>
    private Decisions BusyGame(Skill skill) => new()
    {
        { StepKind.OutOfAction, w => RowOf(w, "Gunther Hassel").IsOutOfAction = true },
        { StepKind.Injury, w => w.CurrentInjuryWarrior!.ManualRoll = "11" },
        {
            StepKind.Captives, w =>
            {
                w.Injuries.HasCapturedEnemies = true;
                w.Injuries.CapturedEnemyCount = 1;
                var captive = w.Injuries.CapturedEnemies.Single();
                captive.SelectedFateLabel = AppText.Instance["CapturedEnemyFateSoldToSlavers"];
                captive.GoldAmount = "15";
            }
        },
        { StepKind.SingleUse, w => w.Result.AfterBattleRolls.Single().Roll = "12" },
        { StepKind.Experience, w => GainExperience(w, ("Ulrike Brandt", "2"), ("Klaus", "1"), ("Warriors", "2")) },
        {
            StepKind.Advance, async w =>
            {
                var promotion = w.CurrentAdvanceRolls!.Single();
                promotion.ManualRoll = "10";
                promotion.PromotedWarriorName = "Otto";
                promotion.SelectedPromotionCategoryLabel1 = promotion.SkillCategoryOptions[0];
                promotion.SelectedPromotionCategoryLabel2 = promotion.SkillCategoryOptions[1];
                promotion.NestedHeroRoll!.ManualRoll = "4";
                _wizardDialogs.PickedSkills = () => [skill];
                await w.Advances.PickAdvanceSkillCommand.ExecuteAsync(promotion.NestedHeroRoll);
                promotion.NestedHenchmanRoll!.ManualRoll = "5";
            }
        },
        { StepKind.ExplorationRoll, w => RollExploration(w, "1", "2", "4", "6") },
        { StepKind.AvailableVeterans, w => w.Recruitment.VeteranExperienceRoll = "7" },
        {
            StepKind.LeaderSuccession,
            w => w.Recruitment.SelectLeaderCandidateCommand.Execute(w.Recruitment.LeaderCandidates.Single(c => c.Name == "Otto"))
        },
        {
            StepKind.HiredSwords, w =>
            {
                var upkeep = w.Mercenaries.LivingHiredSwordUpkeepEntries.Single();
                upkeep.SelectedChoiceLabel = upkeep.ChoiceLabels[1];
                _wizardDialogs.LoadoutChoice = _ => 1;
                w.Mercenaries.SelectedNewHiredSwordOption =
                    w.Mercenaries.AvailableHiredSwordRecruitOptions.Single(o => o.HiredSword?.OfficialId == "hiredsword.ogre-bodyguard");
                w.Mercenaries.NewHiredSwordName = "Brok";
            }
        },
        {
            StepKind.EquipmentReallocation, async w =>
            {
                _wizardDialogs.PromptAnswer = "1";
                _wizardDialogs.ActionSheetChoice = names => names.ToList().IndexOf("Ulrike Brandt");
                await w.Trading.MoveReallocationItemCommand.ExecuteAsync(w.Trading.ReallocationCarriers.Single(c => c.IsReserve).Items.Single());
            }
        },
    };

    [Fact]
    public async Task BusyGame_SavedEqualsFinalDraft()
    {
        var warband = await CreateBusyWarbandAsync();
        var skill = (await fixture.Library.GetSkillsAsync(Language)).Single(s => s.OfficialId == "skill.combat.strike-to-injure");

        var game = await PlayFullGameAsync(warband, Language, BusyGame(skill));

        Assert.Empty(WarbandDraftComparison.Differences(game.FinalDraft, game.Saved));
        Assert.Equal("Battle: Victory. The warband found 3 wyrdstone shard(s) while exploring. Gunther Hassel died. "
            + "Gunther Hassel was taken out of action: Dead. The warrior is lost, all their equipment is lost. "
            + "Ulrike Brandt gained 2 XP. Klaus gained 1 XP. Warriors gained 2 XP. "
            + "Warriors: a group member becomes a Hero (Otto)! Otto advanced: Skill gained: Strike to Injure. "
            + "Warriors advanced: S +1. An enemy prisoner was sold to slavers (15 gc). "
            + "Veterans available today to reinforce Henchman groups: 7 XP (doesn't carry over). "
            + "Upkeep paid to Grom (15 GC). Brok the Ogre Bodyguard joins the warband. Otto takes command of the warband. "
            + "Sword moves to Ulrike Brandt. Klaus (Crimson Shade) : I +1 permanently.", game.History);
        Assert.Equal((92, 92), (game.ProjectedRating, game.SavedRating));
        // Captif 15, solde de Grom -15, Ogre -80.
        Assert.Equal((-80, 3), (game.Saved.Treasury - warband.Treasury, game.Saved.Wyrdstone));
    }

    // --- Réallouer aux Hommes de main -----------------------------------------------------------------------------------

    /// <summary>Un des Guerriers devient Héros et un vétéran le remplace, un des deux Tireurs est renvoyé, puis Réallouer donne une
    /// fronde à chaque Guerrier et reprend l'arc du Tireur restant. Ni le prix du vétéran, ni l'équipement rendu par le renvoyé, ni
    /// celui du promu ne suivent ces déplacements.</summary>
    [Fact]
    public async Task HenchmenReequipped_SavedEqualsFinalDraft()
    {
        var warband = await CreateSampleInGameAsync(Language);
        await fixture.Warbands.AddWarbandEquipmentAsync(warband.Id, await ItemAsync("equipment.sling"), 3);
        warband.Treasury = 200;
        await fixture.Warbands.SaveWarbandAsync(warband);
        var skill = (await fixture.Library.GetSkillsAsync(Language)).Single(s => s.OfficialId == "skill.combat.strike-to-injure");
        var decisions = QuietGame();
        decisions.Remove(StepKind.Experience);
        decisions.Add(StepKind.Experience, w => GainExperience(w, ("Warriors", "2")));
        decisions[StepKind.Advance] = async w =>
        {
            var promotion = w.CurrentAdvanceRolls!.Single();
            promotion.ManualRoll = "10";
            promotion.PromotedWarriorName = "Otto";
            promotion.SelectedPromotionCategoryLabel1 = promotion.SkillCategoryOptions[0];
            promotion.SelectedPromotionCategoryLabel2 = promotion.SkillCategoryOptions[1];
            promotion.NestedHeroRoll!.ManualRoll = "4";
            _wizardDialogs.PickedSkills = () => [skill];
            await w.Advances.PickAdvanceSkillCommand.ExecuteAsync(promotion.NestedHeroRoll);
            promotion.NestedHenchmanRoll!.ManualRoll = "5";
        };
        decisions.Add(StepKind.DismissWarriors, w => w.Recruitment.IncrementDismissCommand.Execute(RowOf(w, "Marksmen")));
        decisions.Add(StepKind.RecruitVeteranTopUp,
            w => w.Recruitment.IncrementHenchmanTopUpCommand.Execute(w.Recruitment.ExistingHenchmanTopUps.Single(t => t.Name == "Warriors")));
        decisions[StepKind.EquipmentReallocation] = async w =>
        {
            var gold = w.FinalDraft.Treasury;
            await MoveAsync(w, "Stash", "Sling x3", "Warriors ×2");
            await MoveAsync(w, "Marksmen", "Bow", "Stash");
            Assert.Equal(gold, w.FinalDraft.Treasury);
        };

        var game = await PlayFullGameAsync(warband, Language, decisions);

        Assert.Empty(WarbandDraftComparison.Differences(game.FinalDraft, game.Saved));
        var warriors = await fixture.Warbands.GetWarriorsAsync(warband.Id, Language);
        Assert.Contains("Sling", CarriedItems("Warriors"));
        Assert.DoesNotContain("Sling", CarriedItems("Otto"));
        Assert.DoesNotContain("Bow", CarriedItems("Marksmen"));
        // Trois frondes moins deux ; l'arc du renvoyé et celui du Tireur resté.
        Assert.Equal([("Bow", 2), ("Sling", 1)], game.Saved.Reserve.Where(l => l.Item.Name is "Bow" or "Sling")
            .GroupBy(l => l.Item.Name).Select(g => (g.Key, g.Sum(l => l.Quantity))).Order());

        IEnumerable<string> CarriedItems(string warrior) => warriors.Single(w => w.Name == warrior).Equipment.Select(e => e.Item.Name);

        Task MoveAsync(EndOfGameWizardViewModel w, string from, string item, string to)
        {
            _wizardDialogs.ActionSheetChoice = names => names.ToList().IndexOf(to);
            return w.Trading.MoveReallocationItemCommand.ExecuteAsync(w.Trading.ReallocationCarriers.Single(c => c.Name == from).Items.Single(i => i.Name == item));
        }
    }

    // --- Batailles manquées ---------------------------------------------------------------------------------------------

    /// <summary>Klaus, blessé au bras (23, blessure légère), manque la prochaine bataille : celle qui vient de se jouer ne compte pas.
    /// Absent de la suivante, il revient ensuite, sans sa blessure temporaire.</summary>
    [Fact]
    public async Task WoundedHero_MissesTheNextGame_ThenReturns()
    {
        var warband = await CreateSampleInGameAsync(Language);
        var wounded = QuietGame();
        wounded.Add(StepKind.OutOfAction, w => RowOf(w, "Klaus").IsOutOfAction = true);
        wounded.Add(StepKind.Injury, w =>
        {
            w.CurrentInjuryWarrior!.ManualRoll = "23";
            w.CurrentInjuryWarrior.InjuryBranchSubRoll = "4";
        });

        var first = await PlayFullGameAsync(warband, Language, wounded);

        Assert.Empty(WarbandDraftComparison.Differences(first.FinalDraft, first.Saved));
        var klaus = await KlausAsync();
        Assert.Equal((WarriorStatus.Sick, 1), (klaus.Status, klaus.SickGamesRemaining));
        Assert.Contains(klaus.Injuries, i => i.IsTemporary);

        await PlayFullGameAsync(warband, Language, QuietGame());

        klaus = await KlausAsync();
        Assert.Equal((WarriorStatus.Active, 0), (klaus.Status, klaus.SickGamesRemaining));
        Assert.DoesNotContain(klaus.Injuries, i => i.IsTemporary);

        async Task<Warrior> KlausAsync() =>
            (await fixture.Warbands.GetWarriorsAsync(warband.Id, Language)).Single(w => w.Name == "Klaus");
    }
}

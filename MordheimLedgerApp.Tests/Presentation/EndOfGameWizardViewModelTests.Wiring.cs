using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Ce qu'une décision change dans les autres groupes d'étapes, aussitôt prise : chaque test regarde ce que montrerait une vue
/// déjà construite, qui ne relit une propriété qu'à son annonce.</summary>
public partial class EndOfGameWizardViewModelTests
{
    /// <summary>Karl, blessé à l'étape ouverte, meurt sur son jet : les étapes suivantes ne le montrent plus, et le jet corrigé le
    /// ramène.</summary>
    [Fact]
    public async Task LeaderKilledOnTheInjuryStep_LeavesTheOtherSteps_UntilTheRollChanges()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.OutOfAction);
        RowOf(wizard, _karl).IsOutOfAction = true;
        await wizard.NextCommand.ExecuteAsync(null);
        var duelLeader = new Displayed<string?>(wizard.Mercenaries, nameof(wizard.Mercenaries.DuelLeader), () => wizard.Mercenaries.DuelLeader?.Name);
        var duelRow = new Displayed<string?>(wizard, nameof(wizard.DuelLeaderRow), () => wizard.DuelLeaderRow?.Name);
        var testedLeader = new Displayed<string?>(wizard.Exploration, nameof(wizard.Exploration.BonusStatTestLeader),
            () => wizard.Exploration.BonusStatTestLeader?.Name);
        var carriers = new Displayed<string>(wizard.Trading, nameof(wizard.Trading.ReallocationCarriers),
            () => string.Join(", ", wizard.Trading.ReallocationCarriers.Select(c => c.Name)));
        var dismissible = new Displayed<string>(wizard.Recruitment, nameof(wizard.Recruitment.DismissibleWarriorRows),
            () => string.Join(", ", wizard.Recruitment.DismissibleWarriorRows.Select(r => r.Name)));

        wizard.CurrentInjuryWarrior!.ManualRoll = "11";
        Assert.Equal((null, null, null), (duelLeader.Value, duelRow.Value, testedLeader.Value));
        Assert.Equal(("Réserve, Otto, Gardes", "Otto, Gardes"), (carriers.Value, dismissible.Value));

        wizard.CurrentInjuryWarrior.ManualRoll = "41";
        Assert.Equal(("Karl", "Karl", "Karl"), (duelLeader.Value, duelRow.Value, testedLeader.Value));
        Assert.Equal(("Réserve, Karl, Otto, Gardes", "Karl, Otto, Gardes"), (carriers.Value, dismissible.Value));
    }

    /// <summary>L'or dépensé dans une étape manque aussitôt aux autres.</summary>
    [Fact]
    public async Task GoldSpentOnRecruits_LeavesEveryOtherBalance()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.RecruitHeroesCount);
        var trading = new Displayed<int>(wizard.Trading, nameof(wizard.Trading.RemainingTreasury), () => wizard.Trading.RemainingTreasury);
        var prisoner = new Displayed<int>(wizard.Exploration, nameof(wizard.Exploration.EquippedHenchmanTreasuryAfter),
            () => wizard.Exploration.EquippedHenchmanTreasuryAfter);
        Assert.Equal((500, 500), (trading.Value, prisoner.Value));

        wizard.Recruitment.IncrementRecruitCommand.Execute(wizard.Recruitment.HeroRecruitRows.Single(r => r.Name == "Champion"));

        Assert.Equal((465, 465), (trading.Value, prisoner.Value));
    }

    /// <summary>L'or des pierres vendues est disponible pour les soldes et les corruptions, qui suivent.</summary>
    [Fact]
    public async Task WyrdstoneSold_RaisesTheGoldOfTheDramatisPersonae()
    {
        _personae.Add(Aenur);
        _warband.WyrdstoneShards = 1;
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.WyrdstoneSale);
        var gold = new Displayed<string>(wizard.Mercenaries, nameof(wizard.Mercenaries.DramatisPersonaeBaselineTreasuryDisplay),
            () => wizard.Mercenaries.DramatisPersonaeBaselineTreasuryDisplay);
        Assert.Contains("500", gold.Value);

        wizard.Exploration.IncrementShardsToSellCommand.Execute(null);

        // Une pierre vendue par une bande de cinq guerriers : 40 CO.
        Assert.Contains("540", gold.Value);
    }

    /// <summary>L'XP pré-remplie est posée à l'arrivée sur l'étape, d'après le résultat de la partie : survie, et chef vainqueur.</summary>
    [Theory]
    [InlineData("Victoire", "2")]
    [InlineData("Défaite", "1")]
    public async Task ExperienceStep_PrefilledOnArrival(string result, string leaderExperience)
    {
        var wizard = await OpenAsync();
        wizard.Result.SelectedResult = result;

        await PlayToAsync(wizard, StepKind.Experience);

        Assert.Equal((leaderExperience, "1", "1"), (RowOf(wizard, _karl).ExperienceGainedText, RowOf(wizard, _otto).ExperienceGainedText,
            RowOf(wizard, _guards).ExperienceGainedText));
    }

    /// <summary>Aenur engagé sur la carte de recherche : la corruption n'est plus proposée, sans attendre l'étape suivante ; recherche
    /// ratée, elle revient.</summary>
    [Fact]
    public async Task PersonaFound_CorruptionWithdrawnAtOnce()
    {
        _personae.Add(Aenur);
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.RareItems);
        var offered = new Displayed<bool>(wizard.Mercenaries, nameof(wizard.Mercenaries.HasFistfulOfCrownsStep),
            () => wizard.Mercenaries.HasFistfulOfCrownsStep);
        Assert.True(offered.Value);
        var search = wizard.Trading.RareItemSearchEntries[0];
        search.SetSearchModeCommand.Execute(true);
        search.SelectedCharacter = Aenur;

        search.CharacterRoll = "1";
        Assert.False(offered.Value);

        search.CharacterRoll = "6";
        Assert.True(offered.Value);
    }

    /// <summary>Hans, promu à la Progression, peut être envoyé dans la Fosse ; sa promotion annulée, plus personne ne l'est.</summary>
    [Fact]
    public async Task PromotedHero_SentToThePit_NobodyOnceUndone()
    {
        DoubleThreeGives(new ExplorationOutcome { SubRollMin = 1, SubRollMax = 6, Kind = ExplorationOutcomeKind.None }).RequiresSentHero = true;
        var wizard = await OpenAsync();
        var choices = new Displayed<string>(wizard.Exploration, nameof(wizard.Exploration.SentHeroEligibleHeroes),
            () => string.Join(", ", wizard.Exploration.SentHeroEligibleHeroes.Select(h => h.Name)));
        AdvanceRollEntry? promotion = null;
        await PlayToAsync(wizard, StepKind.ExplorationResult, new Decisions
        {
            [StepKind.Experience] = w => RowOf(w, _guards).ExperienceGainedText = "3",
            [StepKind.Advance] = w =>
            {
                promotion = w.CurrentAdvanceRolls!.Single();
                promotion.ManualRoll = "10";
                promotion.PromotedWarriorName = "Hans";
                promotion.SelectedPromotionCategoryLabel1 = promotion.SkillCategoryOptions[0];
                promotion.SelectedPromotionCategoryLabel2 = promotion.SkillCategoryOptions[1];
                ChooseWeaponSkill(promotion.NestedHeroRoll!);
                promotion.NestedHenchmanRoll!.ManualRoll = "2";
            },
            // Un dé de plus pour Hans : 3, 3, 1, 2. Sans lui, les trois premiers donnent encore le double 3.
            [StepKind.ExplorationRoll] = w =>
            {
                Assert.Equal("Karl, Otto, Hans", choices.Value);
                foreach (var (die, roll) in w.Exploration.ExplorationDice.Zip(["3", "3", "1", "2"])) die.ManualRoll = roll;
            },
        });
        wizard.Exploration.SelectedSentHeroOption = wizard.Exploration.SentHeroOptions.Single(o => o.DisplayName == "Hans");
        var sent = new Displayed<string?>(wizard.Exploration, nameof(wizard.Exploration.SentHero), () => wizard.Exploration.SentHero?.Name);
        Assert.Equal("Hans", sent.Value);

        await wizard.BackCommand.ExecuteAsync(null);
        await wizard.BackCommand.ExecuteAsync(null);
        promotion!.ManualRoll = "2";
        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal(("Karl, Otto", null), (choices.Value, sent.Value));
    }

    /// <summary>Joue jusqu'au résultat d'Exploration avec Hans, promu des Gardes à la Progression, et un double 3.</summary>
    private async Task<EndOfGameWizardViewModel> PlayToExplorationWithHansAsync()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.ExplorationResult, new Decisions
        {
            [StepKind.Experience] = w => RowOf(w, _guards).ExperienceGainedText = "3",
            [StepKind.Advance] = w =>
            {
                var promotion = w.CurrentAdvanceRolls!.Single();
                promotion.ManualRoll = "10";
                promotion.PromotedWarriorName = "Hans";
                promotion.SelectedPromotionCategoryLabel1 = promotion.SkillCategoryOptions[0];
                promotion.SelectedPromotionCategoryLabel2 = promotion.SkillCategoryOptions[1];
                ChooseWeaponSkill(promotion.NestedHeroRoll!);
                promotion.NestedHenchmanRoll!.ManualRoll = "2";
            },
            [StepKind.ExplorationRoll] = w =>
            {
                foreach (var (die, roll) in w.Exploration.ExplorationDice.Zip(["3", "3", "1", "2"])) die.ManualRoll = roll;
            },
        });
        return wizard;
    }

    private static WarriorStatus HansInTheFinalDraft(EndOfGameWizardViewModel wizard) =>
        wizard.FinalDraft.Warriors.Single(w => w.CreationKey.Name == "Hans").Status;

    /// <summary>Hans dévoré par la Fosse sort de la bande : effectif, barème de la vente et effectif du recrutement (4 figurines, puis 3).
    /// Le jet changé, il revient.</summary>
    [Fact]
    public async Task PromotedHeroDevouredByThePit_LeavesTheWarband_UntilUndone()
    {
        DoubleThreeGives(
            new ExplorationOutcome { SubRollMin = 1, SubRollMax = 1, Kind = ExplorationOutcomeKind.None, CausesDeath = true },
            new ExplorationOutcome { SubRollMin = 2, SubRollMax = 6, Kind = ExplorationOutcomeKind.None }).RequiresSentHero = true;
        _guards.HeadCount = 2;
        var wizard = await PlayToExplorationWithHansAsync();
        var headCount = new Displayed<string>(wizard.Recruitment, nameof(wizard.Recruitment.RecruitmentRosterCountDisplay),
            () => wizard.Recruitment.RecruitmentRosterCountDisplay);
        Assert.Equal("4/15", headCount.Value);

        wizard.Exploration.SelectedSentHeroOption = wizard.Exploration.SentHeroOptions.Single(o => o.DisplayName == "Hans");
        wizard.Exploration.ExplorationSubRoll = "1";
        Assert.Equal((WarriorStatus.Dead, "3/15"), (HansInTheFinalDraft(wizard), headCount.Value));
        await wizard.NextCommand.ExecuteAsync(null);
        wizard.Exploration.IncrementShardsToSellCommand.Execute(null);
        Assert.Equal((StepKind.WyrdstoneSale, 45), (wizard.CurrentStepKind, wizard.Exploration.WyrdstoneSaleValue));

        await wizard.BackCommand.ExecuteAsync(null);
        wizard.Exploration.ExplorationSubRoll = "2";
        Assert.Equal((WarriorStatus.Active, "4/15", 40), (HansInTheFinalDraft(wizard), headCount.Value, wizard.Exploration.WyrdstoneSaleValue));
    }

    /// <summary>Hans dévoré, puis sa promotion annulée : le Garde n'a jamais quitté son groupe, personne ne manque.</summary>
    [Fact]
    public async Task PromotedHeroDevouredThenUnpromoted_NobodyMissing()
    {
        DoubleThreeGives(new ExplorationOutcome { SubRollMin = 1, SubRollMax = 6, Kind = ExplorationOutcomeKind.None, CausesDeath = true }).RequiresSentHero = true;
        var wizard = await PlayToExplorationWithHansAsync();
        var headCount = new Displayed<string>(wizard.Recruitment, nameof(wizard.Recruitment.RecruitmentRosterCountDisplay),
            () => wizard.Recruitment.RecruitmentRosterCountDisplay);
        wizard.Exploration.SelectedSentHeroOption = wizard.Exploration.SentHeroOptions.Single(o => o.DisplayName == "Hans");
        wizard.Exploration.ExplorationSubRoll = "1";
        Assert.Equal("4/15", headCount.Value);

        await wizard.BackCommand.ExecuteAsync(null);
        await wizard.BackCommand.ExecuteAsync(null);
        wizard.CurrentAdvanceRolls!.Single().ManualRoll = "2";
        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal("5/15", headCount.Value);
    }

    /// <summary>Hans rate le test du Puits : Indisponible au brouillon final, et plus si le jet change.</summary>
    [Fact]
    public async Task PromotedHeroSickenedByTheWell_Unavailable_UntilUndone()
    {
        DoubleThreeGives(new ExplorationOutcome { StatTestPass = false, Kind = ExplorationOutcomeKind.None, CausesSickness = true }).StatTestField = ExplorationStatField.Toughness;
        _guards.Toughness = 3;
        var wizard = await PlayToExplorationWithHansAsync();

        wizard.Exploration.SelectedStatTestHeroOption = wizard.Exploration.StatTestHeroOptions.Single(o => o.DisplayName == "Hans");
        wizard.Exploration.StatTestRoll = "6";
        Assert.Equal(WarriorStatus.Sick, HansInTheFinalDraft(wizard));

        wizard.Exploration.StatTestRoll = "1";
        Assert.Equal(WarriorStatus.Active, HansInTheFinalDraft(wizard));
    }
}

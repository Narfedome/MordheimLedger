using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Tests.Presentation;

namespace MordheimLedgerApp.Tests;

/// <summary>Terminer, de l'assistant ouvert sur une vraie bande jusqu'à la base.</summary>
public partial class EndOfGameSaveTests
{
    private readonly FakeEndOfGameDialogs _wizardDialogs = new();
    private readonly FakeEndOfGameErrors _wizardErrors = new();

    private PostBattleServices RealServices() => new(new InjuryService(fixture.Warbands, fixture.Library),
        new AdvancementService(fixture.Warbands), new RosterChangeService(fixture.Warbands), new PostBattleSequenceService(fixture.Warbands),
        new PostBattleTradingService(fixture.Warbands), new ExplorationRewardService(fixture.Warbands), new LeaderSuccessionService(fixture.Warbands),
        new SingleUseService(fixture.Warbands, fixture.Library), new SpellLearningService(fixture.Warbands));

    private async Task<EndOfGameWizardViewModel> OpenWizardAsync(int warbandId, PostBattleServices? services = null)
    {
        var wizard = new EndOfGameWizardViewModel(AppText.Instance, _wizardDialogs, _wizardErrors, _ => new FakeConnectedGame(),
            new EndOfGameLoader(fixture.Warbands, fixture.Library, AppText.Instance).LoadAsync, fixture.Warbands, services ?? RealServices());
        await wizard.InitializeAsync(warbandId);
        return wizard;
    }

    /// <summary>La bande d'exemple, en partie, et l'assistant à l'étape Récapitulatif : 25 CO et 2 pierres de scénario, rien d'autre.</summary>
    private async Task<(Warband Warband, EndOfGameWizardViewModel Wizard)> PlayToRecapAsync(PostBattleServices services)
    {
        var warband = (await SampleWarband.CreateAsync(fixture.Warbands, fixture.Library, Language, "The Bleeding Roses", ["Warriors", "Marksmen"]))!;
        warband.GameInProgress = true;
        await fixture.Warbands.SaveWarbandAsync(warband);
        var wizard = await OpenWizardAsync(warband.Id, services);

        while (!wizard.IsLastStep)
        {
            if (wizard.CurrentStepKind == StepKind.ScenarioRewards)
            {
                wizard.Result.ScenarioGoldText = "25";
                wizard.Result.ScenarioWyrdstoneText = "2";
            }
            // Des dés tous différents : aucun résultat d'Exploration.
            foreach (var (die, i) in wizard.Exploration.ExplorationDice.Select((d, i) => (d, i))) die.ManualRoll = $"{i + 1}";
            wizard.Recruitment.VeteranExperienceRoll = "7";
            var step = wizard.StepIndex;
            await wizard.NextCommand.ExecuteAsync(null);
            Assert.True(wizard.StepIndex == step + 1, $"Suivant n'avance pas de l'étape {wizard.CurrentStepKind}.");
        }
        return (warband, wizard);
    }

    private async Task<(int Treasury, int Wyrdstone, bool GameInProgress, List<string> History)> SavedAsync(int warbandId)
    {
        var saved = (await fixture.Warbands.GetWarbandAsync(warbandId))!;
        return (saved.Treasury, saved.WyrdstoneShards, saved.GameInProgress,
            (await fixture.Warbands.GetHistoryEntriesAsync(warbandId)).Select(h => h.Text).ToList());
    }

    /// <summary>Le joueur est passé à l'anglais pendant la partie : l'Historique s'écrit dans la langue de Terminer.</summary>
    [Fact]
    public async Task Wizard_Finish_SavesInTheCurrentLanguage_ClosesThenReminds()
    {
        var previousLanguage = AppText.Instance.Language;
        try
        {
            AppText.Instance.Language = "fr";
            var (warband, wizard) = await PlayToRecapAsync(RealServices());
            var opening = await SavedAsync(warband.Id);
            AppText.Instance.Language = "en";

            await wizard.FinishCommand.ExecuteAsync(null);

            var saved = await SavedAsync(warband.Id);
            Assert.Equal((opening.Treasury + 25, false), (saved.Treasury, saved.GameInProgress));
            Assert.StartsWith("Battle: Victory.", saved.History.Except(opening.History).Single());
            Assert.Equal(["Fermeture", "Partie enregistrée"], _wizardDialogs.Screens);
            Assert.Empty(_wizardErrors.Logged);
        }
        finally
        {
            AppText.Instance.Language = previousLanguage;
        }
    }

    /// <summary>L'enregistrement échoue à la réserve, presque à la fin : l'or et les pierres déjà écrits sont annulés, le joueur l'apprend, l'assistant se ferme
    /// sans rappel « Soutenir le projet ».</summary>
    [Fact]
    public Task Wizard_FinishFails_NothingSaved() => InEnglishAsync(async () =>
    {
        var (trading, recorder) = CallRecorder<IPostBattleTradingService>.Create();
        recorder.Throws(nameof(IPostBattleTradingService.ApplyReserveAsync), new InvalidOperationException("disk full"));
        var (warband, wizard) = await PlayToRecapAsync(RealServices() with { Trading = trading });
        var opening = await SavedAsync(warband.Id);

        await wizard.FinishCommand.ExecuteAsync(null);

        var saved = await SavedAsync(warband.Id);
        Assert.Equal((opening.Treasury, opening.Wyrdstone, true), (saved.Treasury, saved.Wyrdstone, saved.GameInProgress));
        Assert.Equal(opening.History, saved.History);
        Assert.Equal(["Message", "Fermeture"], _wizardDialogs.Screens);
        var (title, message) = _wizardDialogs.InfoMessages.Single();
        Assert.Equal("Error", title);
        Assert.StartsWith("The end of game could not be saved.", message);
        Assert.EndsWith("disk full", message);
        Assert.Equal(("EndOfGame.Finish", "disk full"), _wizardErrors.Logged.Single());
    });
}

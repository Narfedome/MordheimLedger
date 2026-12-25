using System.Collections.Specialized;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Une saisie chiffre par chiffre : chaque frappe change le brouillon, sans que l'étape ouverte reconstruise ni réécrive le champ
/// où le joueur est en train de taper.</summary>
public partial class EndOfGameWizardViewModelTests
{
    /// <summary>Karl, hors de combat dans ses Habits de soie, et Otto ont pris une Racine de mandragore ; le joueur est à l'étape des objets
    /// à usage unique.</summary>
    private async Task<EndOfGameWizardViewModel> PlayToSingleUseAsync()
    {
        _uses.Add(new GameItemUse { Id = 1, WarriorId = _karl.Id, EquipmentItemId = Mandrake.Id });
        _uses.Add(new GameItemUse { Id = 2, WarriorId = _otto.Id, EquipmentItemId = Mandrake.Id });
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.SingleUse, LeaderInSilkOutOfAction());
        return wizard;
    }

    [Fact]
    public async Task SingleUseRolls_TypedDigitByDigit_KeepTheirFields()
    {
        var wizard = await PlayToSingleUseAsync();
        var (mandrake, silk) = (wizard.Result.AfterBattleRolls[0], wizard.Result.OutOfActionLosses.Single());
        var changes = new List<NotifyCollectionChangedAction>();
        wizard.Result.AfterBattleRolls.CollectionChanged += (_, e) => changes.Add(e.Action);
        wizard.Result.OutOfActionLosses.CollectionChanged += (_, e) => changes.Add(e.Action);

        mandrake.Roll = "1";
        mandrake.Roll = "11";
        silk.Roll = "2";

        Assert.Same(mandrake, wizard.Result.AfterBattleRolls[0]);
        Assert.Same(silk, wizard.Result.OutOfActionLosses.Single());
        Assert.Equal(("11", "2"), (mandrake.Roll, silk.Roll));
        Assert.Empty(changes);
        var karl = wizard.FinalDraft.Warriors.Single(w => w.WarriorId == _karl.Id);
        Assert.Equal(2, karl.Profile.Toughness);
        Assert.Empty(karl.Equipment);
    }

    /// <summary>Cocher « utilisé » change le brouillon, pas les lignes de jets ni leur saisie.</summary>
    [Fact]
    public async Task SingleUseRolls_AnItemTickedAsUsed_KeepTheirFields()
    {
        _otto.Equipment.Add(new WarriorEquipment { Id = 2, Item = Herbs, Quantity = 1 });
        var wizard = await PlayToSingleUseAsync();
        var otto = wizard.Result.AfterBattleRolls[1];
        otto.Roll = "12";

        wizard.Result.UsedInBattleEntries.Single().IsUsed = true;

        Assert.Same(otto, wizard.Result.AfterBattleRolls[1]);
        Assert.Equal("12", otto.Roll);
        Assert.Empty(wizard.FinalDraft.Warriors.Single(w => w.WarriorId == _otto.Id).Equipment);
    }

    /// <summary>Karl, chef vainqueur : 2 XP proposés, survie comprise.</summary>
    [Fact]
    public async Task ClearedExperience_StaysEmpty_ThenTakesWhatIsTyped()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Experience);
        var karl = RowOf(wizard, _karl);
        Assert.Equal("2", karl.ExperienceGainedText);
        Assert.Equal(22, wizard.FinalDraft.Warriors.Single(w => w.WarriorId == _karl.Id).Experience);

        karl.ExperienceGainedText = "";
        Assert.Equal(("", 0), (karl.ExperienceGainedText, karl.ExperienceGained));
        Assert.Equal(20, wizard.FinalDraft.Warriors.Single(w => w.WarriorId == _karl.Id).Experience);

        karl.ExperienceGainedText = "3";
        Assert.Equal("3", karl.ExperienceGainedText);
    }

    /// <summary>Quitter l'étape avec un champ vide ne donne rien ; y revenir le propose de nouveau, comme à la première arrivée.</summary>
    [Fact]
    public async Task ClearedExperience_ProposedAgainWhenComingBack()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Experience);
        RowOf(wizard, _karl).ExperienceGainedText = "";
        RowOf(wizard, _otto).ExperienceGainedText = "5";

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal("", RowOf(wizard, _karl).ExperienceGainedText);

        await wizard.BackCommand.ExecuteAsync(null);
        Assert.Equal((StepKind.Experience, "2", "5"),
            (wizard.CurrentStepKind, RowOf(wizard, _karl).ExperienceGainedText, RowOf(wizard, _otto).ExperienceGainedText));
    }

    /// <summary>Marc annonce sa victoire pendant l'étape : le bonus de chef vainqueur quitte le champ que le joueur n'a pas touché.</summary>
    [Fact]
    public async Task ResultReceivedDuringExperience_UpdatesAnUntouchedField()
    {
        StartConnectedGame();
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Experience);
        Assert.Equal("2", RowOf(wizard, _karl).ExperienceGainedText);

        _connected.SharedResult = new GameResult("marc", "marc");
        _connected.RaiseChanged();

        Assert.Equal("1", RowOf(wizard, _karl).ExperienceGainedText);
    }

    /// <summary>Le même message n'écrit pas dans un champ que le joueur vient de vider.</summary>
    [Fact]
    public async Task ResultReceivedDuringExperience_LeavesAClearedFieldAlone()
    {
        StartConnectedGame();
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Experience);
        RowOf(wizard, _karl).ExperienceGainedText = "";

        _connected.SharedResult = new GameResult("marc", "marc");
        _connected.RaiseChanged();

        Assert.Equal(("", "1"), (RowOf(wizard, _karl).ExperienceGainedText, RowOf(wizard, _otto).ExperienceGainedText));
    }
}

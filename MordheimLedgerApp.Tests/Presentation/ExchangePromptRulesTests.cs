using MordheimLedgerApp.Presentation.Lobby;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Quand ouvrir et fermer la fenêtre d'échange selon ce que l'écran permet.</summary>
public class ExchangePromptRulesTests
{
    /// <summary>Appli au premier plan, rien par-dessus, rien en cours.</summary>
    private static readonly ExchangePromptScreen Calm = new(IsShown: false, IsCovered: false, IsForeground: true, IsNavigating: false, IsBusy: false);

    private static readonly ExchangePromptScreen Shown = Calm with { IsShown = true };

    [Fact]
    public void ExchangeWaits_CalmScreen_Opens() =>
        Assert.Equal(ExchangePromptAction.Open, ExchangePromptRules.Decide(wanted: true, Calm));

    [Fact]
    public void NothingLeft_WindowOnTop_Closes() =>
        Assert.Equal(ExchangePromptAction.Close, ExchangePromptRules.Decide(wanted: false, Shown));

    /// <summary>L'échange suivant s'affiche dans la fenêtre déjà ouverte.</summary>
    [Fact]
    public void AlreadyAsWanted_Nothing()
    {
        Assert.Equal(ExchangePromptAction.None, ExchangePromptRules.Decide(wanted: true, Shown));
        Assert.Equal(ExchangePromptAction.None, ExchangePromptRules.Decide(wanted: false, Calm));
        // Rien à faire : inutile de réessayer, même écran occupé.
        Assert.Equal(ExchangePromptAction.None, ExchangePromptRules.Decide(wanted: true, Shown with { IsNavigating = true, IsBusy = true }));
    }

    /// <summary>Un autre dialog au-dessus : ni ouverture sous lui, ni fermeture qui l'emporterait.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Covered_WaitsToBeOnTop(bool wanted)
    {
        var screen = Calm with { IsShown = !wanted, IsCovered = true };

        Assert.Equal(ExchangePromptAction.None, ExchangePromptRules.Decide(wanted, screen));
        Assert.Equal(ExchangePromptAction.None, ExchangePromptRules.Decide(wanted, screen with { IsNavigating = true, IsBusy = true }));
    }

    /// <summary>En arrière-plan, ni ouverture ni fermeture : le retour au premier plan relancera la décision.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Background_WaitsForForeground(bool wanted)
    {
        var screen = Calm with { IsShown = !wanted, IsForeground = false };

        Assert.Equal(ExchangePromptAction.None, ExchangePromptRules.Decide(wanted, screen));
        Assert.Equal(ExchangePromptAction.None, ExchangePromptRules.Decide(wanted, screen with { IsNavigating = true, IsBusy = true }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Navigating_TriesAgain(bool wanted) =>
        Assert.Equal(ExchangePromptAction.Retry, ExchangePromptRules.Decide(wanted, Calm with { IsShown = !wanted, IsNavigating = true }));

    /// <summary>Un chargement ou un enregistrement retarde l'ouverture, jamais la fermeture que le joueur a demandée.</summary>
    [Fact]
    public void Busy_DelaysOpeningOnly()
    {
        Assert.Equal(ExchangePromptAction.Retry, ExchangePromptRules.Decide(wanted: true, Calm with { IsBusy = true }));
        Assert.Equal(ExchangePromptAction.Close, ExchangePromptRules.Decide(wanted: false, Shown with { IsBusy = true }));
    }
}

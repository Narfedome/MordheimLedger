using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Retrait d'un joueur : avant le début de la partie, il n'y a pas encore d'échanges dont parler.</summary>
[Collection(AppTextCollection.Name)]
public sealed class LobbyTextsTests : IDisposable
{
    private readonly string _previousLanguage = AppText.Instance.Language;

    public void Dispose() => AppText.Instance.Language = _previousLanguage;

    [Theory]
    [InlineData("fr", false, "L'hôte vous a retiré de la partie.")]
    [InlineData("fr", true, "L'hôte vous a retiré de la partie. Vos échanges se règlent à la table.")]
    [InlineData("en", false, "The host removed you from the game.")]
    [InlineData("en", true, "The host removed you from the game. Settle your exchanges at the table.")]
    public void RemovedPlayer_ExchangesMentionedOnlyOnceStarted(string language, bool gameStarted, string expected)
    {
        AppText.Instance.Language = language;

        Assert.Equal(expected, AppText.Instance[LobbyTexts.CloseReasonKey(LobbyCloseReason.Removed, gameStarted)]);
    }

    [Theory]
    [InlineData(false, "La partie de Marc est terminée.")]
    [InlineData(true, "La partie de Marc est terminée. Vos échanges se règlent à la table.")]
    public void ResumeOfAFinishedGame_ExchangesMentionedOnlyOnceStarted(bool gameStarted, string expected)
    {
        AppText.Instance.Language = "fr";

        Assert.Equal(expected, string.Format(AppText.Instance[LobbyTexts.ResumeEndedKey(gameStarted)], "Marc"));
    }

    [Theory]
    [InlineData("fr", "L'hôte a réinitialisé ou restauré ses données : la partie est fermée.")]
    [InlineData("en", "The host reset or restored their data: the game is closed.")]
    public void HostDataReplaced_SaysWhy(string language, string expected)
    {
        AppText.Instance.Language = language;

        Assert.Equal(expected, AppText.Instance[LobbyTexts.CloseReasonKey(LobbyCloseReason.HostDataReplaced, gameStarted: true)]);
    }

    [Theory]
    [InlineData("fr", false, "Ce joueur ne pourra pas revenir dans cette partie.")]
    [InlineData("fr", true, "Ce joueur ne pourra pas revenir dans cette partie. Ses échanges en cours passeront à la table.")]
    [InlineData("en", false, "They won't be able to come back to this game.")]
    [InlineData("en", true, "They won't be able to come back to this game. Their pending exchanges will be settled at the table.")]
    public void RemoveConfirmation_ExchangesMentionedOnlyOnceStarted(string language, bool gameStarted, string expected)
    {
        AppText.Instance.Language = language;

        Assert.Equal(expected, AppText.Instance[LobbyTexts.RemoveConfirmKey(gameStarted)]);
    }
}

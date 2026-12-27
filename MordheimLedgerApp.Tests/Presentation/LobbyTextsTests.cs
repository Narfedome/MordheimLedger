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
    [InlineData("fr", false, "Il ne pourra pas revenir dans cette partie.")]
    [InlineData("fr", true, "Il ne pourra pas revenir dans cette partie. Ses échanges en cours passeront à la table.")]
    [InlineData("en", false, "They won't be able to come back to this game.")]
    [InlineData("en", true, "They won't be able to come back to this game. Their pending exchanges will be settled at the table.")]
    public void RemoveConfirmation_ExchangesMentionedOnlyOnceStarted(string language, bool gameStarted, string expected)
    {
        AppText.Instance.Language = language;

        Assert.Equal(expected, AppText.Instance[LobbyTexts.RemoveConfirmKey(gameStarted)]);
    }
}

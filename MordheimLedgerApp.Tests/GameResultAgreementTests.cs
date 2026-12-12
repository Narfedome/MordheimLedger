using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests;

/// <summary>Vainqueur de la partie connectée : le résultat choisi par ce joueur comparé aux vainqueurs déclarés par les
/// autres (recette 2.0 : deux joueurs se déclaraient vainqueurs sans avertissement).</summary>
public class GameResultAgreementTests
{
    [Theory]
    [InlineData(GameOutcome.Victory, "marc", true)]   // les deux se déclarent vainqueurs
    [InlineData(GameOutcome.Victory, "cyril", false)]
    [InlineData(GameOutcome.Victory, null, true)]
    [InlineData(GameOutcome.Defeat, "marc", false)]
    [InlineData(GameOutcome.Defeat, "julie", false)]  // un troisième joueur a gagné
    [InlineData(GameOutcome.Defeat, "cyril", true)]
    [InlineData(GameOutcome.Defeat, null, true)]
    [InlineData(GameOutcome.Draw, null, false)]
    [InlineData(GameOutcome.Draw, "marc", true)]
    public void Contradicts_ComparesMyResultWithTheWinnerAnotherPlayerChose(GameOutcome mine, string? theirWinner, bool expected) =>
        Assert.Equal(expected, GameResultAgreement.Contradicts("cyril", mine, theirWinner));

    [Fact]
    public void Contradictions_ListsOnlyOtherPlayersWhoDisagree()
    {
        var choices = new Dictionary<string, string?> { ["cyril"] = "cyril", ["marc"] = "marc", ["julie"] = "cyril" };

        var contradictions = GameResultAgreement.Contradictions("cyril", GameOutcome.Victory, choices);

        Assert.Equal([("marc", (string?)"marc")], contradictions);
    }
}

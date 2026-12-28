using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests.Lobby;

public class GameResultBoardTests
{
    [Fact]
    public void FirstChoiceStays_LastChoiceOfEachPlayerCounts()
    {
        var board = new GameResultBoard();
        board.Declare("marc", "marc");
        board.Declare("me", null);
        board.Declare("marc", "me");

        Assert.Equal(new GameResultBoard.Choice("marc", "marc"), board.First);
        Assert.Equal("me", board.Choices["marc"]);
        Assert.Null(board.Choices["me"]);
    }

    [Fact]
    public void KeptThenReloaded_SameChoices_DrawIncluded()
    {
        var board = new GameResultBoard();
        board.Declare("marc", null);
        board.Declare("me", "marc");

        var reloaded = GameResultBoard.FromJson(board.ToJson("me"), "me");

        Assert.Equal(board.First, reloaded.First);
        Assert.Equal(board.Choices.OrderBy(c => c.Key), reloaded.Choices.OrderBy(c => c.Key));
    }

    [Fact]
    public void KeptForAnotherPlayer_NotReused()
    {
        var board = new GameResultBoard();
        board.Declare("me", "me");

        var reloaded = GameResultBoard.FromJson(board.ToJson("other"), "me");

        Assert.Null(reloaded.First);
        Assert.Empty(reloaded.Choices);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{\"me\":\"me\",\"choices\":[null,{}],\"first\":{}}")]
    public void Unreadable_IsEmpty(string? json)
    {
        var board = GameResultBoard.FromJson(json, "me");

        Assert.Null(board.First);
        Assert.Empty(board.Choices);
    }
}

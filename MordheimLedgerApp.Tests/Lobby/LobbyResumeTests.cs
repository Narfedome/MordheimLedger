using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests.Lobby;

/// <summary>Reprise d'une partie connectée après un relancement de l'appli : quand « Reprendre » est proposé, quel message
/// suit un refus.</summary>
public class LobbyResumeTests
{
    private static readonly LobbyRejoinTicket Ticket = new("192.168.1.20", 47820, "ABC234", "p1", "jeton", "Cyril", WarbandId: 7);

    [Fact]
    public void CanResume_TicketForWarbandInProgress_NoActiveGame()
    {
        Assert.True(LobbyResume.CanResume(Ticket, warbandId: 7, gameInProgress: true, isArchived: false, connectionActive: false));
    }

    [Fact]
    public void CanResume_NoTicket_IsFalse()
    {
        Assert.False(LobbyResume.CanResume(null, warbandId: 7, gameInProgress: true, isArchived: false, connectionActive: false));
    }

    [Fact]
    public void CanResume_TicketForAnotherWarband_IsFalse()
    {
        Assert.False(LobbyResume.CanResume(Ticket, warbandId: 8, gameInProgress: true, isArchived: false, connectionActive: false));
    }

    [Fact]
    public void CanResume_WarbandNotInGame_IsFalse()
    {
        Assert.False(LobbyResume.CanResume(Ticket, warbandId: 7, gameInProgress: false, isArchived: false, connectionActive: false));
    }

    [Fact]
    public void CanResume_ArchivedWarband_IsFalse()
    {
        Assert.False(LobbyResume.CanResume(Ticket, warbandId: 7, gameInProgress: true, isArchived: true, connectionActive: false));
    }

    [Fact]
    public void CanResume_GameAlreadyResumed_IsFalse()
    {
        Assert.False(LobbyResume.CanResume(Ticket, warbandId: 7, gameInProgress: true, isArchived: false, connectionActive: true));
    }

    [Theory]
    [InlineData(LobbyCloseReason.Removed)]
    [InlineData(LobbyCloseReason.Left)]
    public void Refusal_PlaceLost_ShowsCloseReason(LobbyCloseReason reason)
    {
        Assert.Equal(ResumeRefusal.PlaceLost, LobbyResume.Refusal(reason));
    }

    [Theory]
    [InlineData(LobbyCloseReason.ConnectionLost)]
    [InlineData(LobbyCloseReason.HostClosed)]
    [InlineData(LobbyCloseReason.WrongCode)]
    public void Refusal_Otherwise_GameEnded(LobbyCloseReason reason)
    {
        Assert.Equal(ResumeRefusal.GameEnded, LobbyResume.Refusal(reason));
    }
}

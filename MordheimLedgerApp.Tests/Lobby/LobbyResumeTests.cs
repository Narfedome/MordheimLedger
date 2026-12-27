using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Tests.Lobby;

/// <summary>Reprise d'une partie connectée après un relancement de l'appli : quand « Reprendre » est proposé, quel message
/// suit un refus.</summary>
public class LobbyResumeTests
{
    private static readonly LobbyRejoinTicket Ticket = new("192.168.1.20", 47820, "ABC234", "p1", "jeton", "Cyril", WarbandId: 7, GameStarted: true);

    private static Warband InGame(int id) => new() { Id = id, GameInProgress = true };

    [Fact]
    public void CanResume_TicketForWarbandInProgress_NoActiveGame()
    {
        Assert.True(LobbyResume.CanResume(Ticket, InGame(7), connectionActive: false));
    }

    /// <summary>Appli tuée sur « Avant la partie » : l'hôte a commencé, la bande n'est pas encore « en partie ».</summary>
    [Fact]
    public void CanResume_HostStarted_WarbandNotYetInGame()
    {
        Assert.True(LobbyResume.CanResume(Ticket, new Warband { Id = 7 }, connectionActive: false));
    }

    /// <summary>Appli tuée dans la salle d'attente : l'hôte n'y garde pas de place. Une partie seule lancée ensuite avec
    /// cette bande n'y change rien.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CanResume_HostHadNotStarted_IsFalse(bool warbandInGame)
    {
        var waiting = Ticket with { GameStarted = false };

        Assert.False(LobbyResume.CanResume(waiting, new Warband { Id = 7, GameInProgress = warbandInGame }, connectionActive: false));
    }

    [Fact]
    public void CanResume_NoTicket_IsFalse()
    {
        Assert.False(LobbyResume.CanResume(null, InGame(7), connectionActive: false));
    }

    [Fact]
    public void CanResume_TicketForAnotherWarband_IsFalse()
    {
        Assert.False(LobbyResume.CanResume(Ticket, InGame(8), connectionActive: false));
    }

    [Fact]
    public void CanResume_ArchivedWarband_IsFalse()
    {
        Assert.False(LobbyResume.CanResume(Ticket, new Warband { Id = 7, GameInProgress = true, IsArchived = true }, connectionActive: false));
    }

    [Fact]
    public void CanResume_GameAlreadyResumed_IsFalse()
    {
        Assert.False(LobbyResume.CanResume(Ticket, InGame(7), connectionActive: true));
    }

    [Fact]
    public void LostByEntering_AnotherWarband_WhileOtherCanResume()
    {
        Assert.True(LobbyResume.LostByEntering(Ticket, InGame(7), enteringWarbandId: 8));
    }

    [Fact]
    public void LostByEntering_SameWarband_IsFalse()
    {
        Assert.False(LobbyResume.LostByEntering(Ticket, InGame(7), enteringWarbandId: 7));
    }

    [Fact]
    public void LostByEntering_NoTicket_IsFalse()
    {
        Assert.False(LobbyResume.LostByEntering(null, InGame(7), enteringWarbandId: 8));
    }

    [Fact]
    public void LostByEntering_TicketWarbandGone_IsFalse()
    {
        Assert.False(LobbyResume.LostByEntering(Ticket, null, enteringWarbandId: 8));
    }

    [Fact]
    public void LostByEntering_HostStarted_WarbandNotYetInGame()
    {
        Assert.True(LobbyResume.LostByEntering(Ticket, new Warband { Id = 7 }, enteringWarbandId: 8));
    }

    [Fact]
    public void LostByEntering_HostHadNotStarted_IsFalse()
    {
        Assert.False(LobbyResume.LostByEntering(Ticket with { GameStarted = false }, new Warband { Id = 7 }, enteringWarbandId: 8));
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

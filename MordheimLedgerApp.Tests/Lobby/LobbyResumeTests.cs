using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Tests.Lobby;

/// <summary>Reprise d'une partie connectée après un relancement de l'appli : quand « Reprendre » est proposé, quel message
/// suit un refus.</summary>
public class LobbyResumeTests
{
    private static readonly LobbyRejoinTicket Ticket = new("192.168.1.20", 47820, "ABC234", "p1", "jeton", "Cyril", WarbandId: 7);

    private static Warband InGame(int id) => new() { Id = id, GameInProgress = true };

    [Fact]
    public void CanResume_TicketForWarbandInProgress_NoActiveGame()
    {
        Assert.True(LobbyResume.CanResume(Ticket, InGame(7), connectionActive: false));
    }

    /// <summary>Appli tuée dans la salle d'attente ou sur « Avant la partie » : la bande n'est pas encore « en partie »,
    /// l'hôte garde pourtant la place.</summary>
    [Fact]
    public void CanResume_WarbandNotYetInGame()
    {
        Assert.True(LobbyResume.CanResume(Ticket, new Warband { Id = 7 }, connectionActive: false));
    }

    [Theory]
    [InlineData(false, false, ResumePoint.WaitingRoom)]
    [InlineData(true, false, ResumePoint.BeforeGame)]
    [InlineData(true, true, ResumePoint.Playing)]
    public void Point_FollowsHostThenWarband(bool hostStarted, bool warbandInGame, ResumePoint expected)
    {
        Assert.Equal(expected, LobbyResume.Point(hostStarted, new Warband { Id = 7, GameInProgress = warbandInGame }));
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
    public void LostByEntering_WarbandNotYetInGame()
    {
        Assert.True(LobbyResume.LostByEntering(Ticket, new Warband { Id = 7 }, enteringWarbandId: 8));
    }

    [Theory]
    [InlineData(LobbyCloseReason.Removed)]
    [InlineData(LobbyCloseReason.Left)]
    public void Refusal_PlaceLost_ShowsCloseReason(LobbyCloseReason reason)
    {
        Assert.Equal(ResumeRefusal.PlaceLost, LobbyResume.Refusal(reason));
    }

    /// <summary>Wi-Fi pas encore revenu : rien ne dit que la partie est finie, le joueur doit pouvoir réessayer.</summary>
    [Fact]
    public void Refusal_ConnectionLost_HostUnreachable()
    {
        Assert.Equal(ResumeRefusal.HostUnreachable, LobbyResume.Refusal(LobbyCloseReason.ConnectionLost));
    }

    [Theory]
    [InlineData(LobbyCloseReason.HostClosed)]
    [InlineData(LobbyCloseReason.WrongCode)]
    public void Refusal_Otherwise_GameEnded(LobbyCloseReason reason)
    {
        Assert.Equal(ResumeRefusal.GameEnded, LobbyResume.Refusal(reason));
    }
}

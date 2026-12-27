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
    public void CanResume_WarbandNotInGame_IsFalse()
    {
        Assert.False(LobbyResume.CanResume(Ticket, new Warband { Id = 7 }, connectionActive: false));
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
    public void LostByEntering_TicketWarbandNoLongerInGame_IsFalse()
    {
        Assert.False(LobbyResume.LostByEntering(Ticket, new Warband { Id = 7 }, enteringWarbandId: 8));
    }

    /// <summary>Fin de partie enregistrée sans « Reprendre » : plus rien à reprendre.</summary>
    [Fact]
    public void IsOver_WarbandNoLongerInGame_NotConnected()
    {
        Assert.True(LobbyResume.IsOver(Ticket, new Warband { Id = 7 }, connectionActive: false));
    }

    [Fact]
    public void IsOver_WarbandStillInGame_IsFalse()
    {
        Assert.False(LobbyResume.IsOver(Ticket, InGame(7), connectionActive: false));
    }

    /// <summary>Partie rejointe, « Avant la partie » pas encore validé : le ticket est celui de la partie qui tourne.</summary>
    [Fact]
    public void IsOver_ConnectedGameRunning_IsFalse()
    {
        Assert.False(LobbyResume.IsOver(Ticket, new Warband { Id = 7 }, connectionActive: true));
    }

    [Fact]
    public void IsOver_NoTicketOrAnotherWarband_IsFalse()
    {
        Assert.False(LobbyResume.IsOver(null, new Warband { Id = 7 }, connectionActive: false));
        Assert.False(LobbyResume.IsOver(Ticket, new Warband { Id = 8 }, connectionActive: false));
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

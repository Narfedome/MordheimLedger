using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests.Lobby;

/// <summary>Présence des joueurs d'une partie connectée (déconnecté, revenu, parti) et ticket de retour.</summary>
public class LobbyPresenceTests
{
    private static readonly LobbyPlayer Host = new("host", "Cyril", true, null);

    private static LobbyPlayer Guest(string id, string name, bool connected = true) => new(id, name, false, null, connected);

    private static LobbySnapshot State(params LobbyPlayer[] players) => new(players, true, new Dictionary<string, string>());

    [Fact]
    public void Compare_GuestGoesSilent_IsDisconnected()
    {
        var notices = LobbyPresence.Compare(State(Host, Guest("p1", "Marc")), State(Host, Guest("p1", "Marc", connected: false)), "host");

        Assert.Equal([new PresenceNotice("p1", "Marc", PresenceChange.Disconnected)], notices);
    }

    [Fact]
    public void Compare_GuestBack_IsReturned()
    {
        var notices = LobbyPresence.Compare(State(Host, Guest("p1", "Marc", connected: false)), State(Host, Guest("p1", "Marc")), "host");

        Assert.Equal([new PresenceNotice("p1", "Marc", PresenceChange.Returned)], notices);
    }

    [Fact]
    public void Compare_GuestGone_IsLeft()
    {
        var notices = LobbyPresence.Compare(State(Host, Guest("p1", "Marc", connected: false), Guest("p2", "Léa")), State(Host, Guest("p2", "Léa")), "p2");

        Assert.Equal([new PresenceNotice("p1", "Marc", PresenceChange.Left)], notices);
    }

    [Fact]
    public void Compare_NewGuest_NoNotice()
    {
        var notices = LobbyPresence.Compare(State(Host), State(Host, Guest("p1", "Marc")), "host");

        Assert.Empty(notices);
    }

    [Fact]
    public void Compare_Self_NeverNotified()
    {
        var notices = LobbyPresence.Compare(State(Host, Guest("p1", "Marc")), State(Host, Guest("p1", "Marc", connected: false)), "p1");

        Assert.Empty(notices);
    }

    [Fact]
    public void Disconnected_ListsOthersOnly()
    {
        var state = State(Host, Guest("p1", "Marc", connected: false), Guest("p2", "Léa", connected: false), Guest("p3", "Jo"));

        Assert.Equal(["p2"], LobbyPresence.Disconnected(state, "p1").Select(p => p.Id));
    }

    [Fact]
    public void GuestsStillIn_CountsDisconnected()
    {
        var state = State(Host, Guest("p1", "Marc", connected: false), Guest("p2", "Léa"));

        Assert.Equal(2, LobbyPresence.GuestsStillIn(state));
    }

    [Fact]
    public void GuestsLeftBehind_HostWithGuests_NamesEveryGuest()
    {
        var state = State(Host, Guest("p1", "Marc", connected: false), Guest("p2", "Léa"));

        Assert.Equal(["Marc", "Léa"], LobbyPresence.GuestsLeftBehind(isHost: true, state));
    }

    [Fact]
    public void GuestsLeftBehind_Guest_ClosesNothingForOthers()
    {
        var state = State(Host, Guest("p1", "Marc"), Guest("p2", "Léa"));

        Assert.Empty(LobbyPresence.GuestsLeftBehind(isHost: false, state));
    }

    [Fact]
    public void GuestsLeftBehind_HostAlone_ClosesNothingForOthers()
    {
        Assert.Empty(LobbyPresence.GuestsLeftBehind(isHost: true, State(Host)));
    }

    [Fact]
    public void HostClosesByItself_FinishedAndLastGuestGone()
    {
        Assert.True(LobbyPresence.HostClosesByItself(isHost: true, localGameFinished: true, State(Host)));
    }

    [Fact]
    public void HostClosesByItself_NotWhileAGuestIsStillIn()
    {
        var state = State(Host, Guest("p1", "Marc", connected: false));

        Assert.False(LobbyPresence.HostClosesByItself(isHost: true, localGameFinished: true, state));
    }

    [Fact]
    public void HostClosesByItself_NotBeforeHostFinished()
    {
        Assert.False(LobbyPresence.HostClosesByItself(isHost: true, localGameFinished: false, State(Host)));
    }

    [Fact]
    public void HostClosesByItself_NeverForAGuest()
    {
        Assert.False(LobbyPresence.HostClosesByItself(isHost: false, localGameFinished: true, State(Host)));
    }

    /// <summary>Hôte qui a fini : sa bande ne joue plus la partie connectée (une partie lancée ensuite est une partie seule),
    /// mais la tient encore ouverte pour ses invités.</summary>
    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, true)]
    public void EngagedWarband_PlaysUntilItsGameIsFinished_ThenOnlyHoldsTheGameOpen(bool started, bool finished, bool plays, bool holds)
    {
        Assert.Equal(plays, LobbyPresence.IsPlayingWith(7, engagedWarbandId: 7, started, finished));
        Assert.Equal(holds, LobbyPresence.IsHeldBy(7, engagedWarbandId: 7, started));
    }

    /// <summary>✕ sur « Avant la partie » : à rouvrir ; déjà validé, ou bande hors de la partie (hôte qui a fini, autre bande) : non.</summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void AwaitsBeforeGame_OnlyUntilValidated(bool playing, bool localGameStarted, bool expected)
    {
        Assert.Equal(expected, LobbyPresence.AwaitsBeforeGame(playing, localGameStarted));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(null)]
    public void AnotherWarband_OrNoGame_NeitherPlaysNorHolds(int? engagedWarbandId)
    {
        Assert.False(LobbyPresence.IsPlayingWith(7, engagedWarbandId, started: true, localGameFinished: false));
        Assert.False(LobbyPresence.IsHeldBy(7, engagedWarbandId, started: true));
    }

    [Fact]
    public void Ticket_RoundTrip()
    {
        var ticket = new LobbyRejoinTicket("192.168.1.20", 47822, "K7M2QX", "p1", "0123456789ABCDEF0123456789ABCDEF", "Cyril", 12);

        Assert.Equal(ticket, LobbyRejoinTicket.FromJson(ticket.ToJson()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pas du json")]
    [InlineData("[1,2]")]
    [InlineData("{}")]
    public void Ticket_Garbage_IsNull(string? json)
    {
        Assert.Null(LobbyRejoinTicket.FromJson(json));
    }

    [Fact]
    public void Ticket_IsFor_ItsWarbandOnly()
    {
        var ticket = new LobbyRejoinTicket("192.168.1.20", 47822, "K7M2QX", "p1", "jeton", "Cyril", 12);

        Assert.True(ticket.IsFor(12));
        Assert.False(ticket.IsFor(13));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(119, false)]
    [InlineData(120, true)]
    public void HostUnanswered_AfterTwoMinutes(int? secondsCut, bool expected)
    {
        var now = new DateTime(2026, 12, 28, 20, 0, 0, DateTimeKind.Utc);

        Assert.Equal(expected, LobbyPresence.HostUnanswered(secondsCut is { } s ? now.AddSeconds(-s) : null, now));
    }
}

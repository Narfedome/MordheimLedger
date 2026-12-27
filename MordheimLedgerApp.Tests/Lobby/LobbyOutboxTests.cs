using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests.Lobby;

/// <summary>Bornes des messages gardés pour une place (le reste de la file est couvert par LobbyResilienceTests).</summary>
public class LobbyOutboxTests
{
    private static LobbyMessage From(string sender) => new() { Type = "relay", Event = new LobbyEvent(sender, "marc", "test", "x") };

    /// <summary>Un joueur qui repart et revient sous un autre identifiant avant le début n'agrandit pas la file : 1 500 en tout.
    /// Ce que l'invité a reçu refait de la place.</summary>
    [Fact]
    public void RelayedMessages_AreBoundedForThePlace_WhateverTheSenders()
    {
        var outbox = new LobbyOutbox();

        var kept = Enumerable.Range(0, 2_000).Count(i => outbox.TryAddRelayed(From($"joueur {i % 10}")));
        outbox.Add(From("hôte"));

        Assert.Equal(1_500, kept);
        Assert.False(outbox.TryAddRelayed(From("julie")));
        outbox.Acknowledge(1_000);
        Assert.True(outbox.TryAddRelayed(From("julie")));
    }
}

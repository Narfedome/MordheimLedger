using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Guerriers engagés donnés par le test ; morts posés à la main.</summary>
internal sealed class FakeMercenaryRoster(List<Warrior> engaged) : IMercenaryRoster
{
    public HashSet<Warrior> Dead { get; } = new();

    public IReadOnlyList<Warrior> EngagedWarriors => engaged;

    public bool IsDead(Warrior warrior) => Dead.Contains(warrior);

    public bool IsDeadBeforeDuel(Warrior warrior) => Dead.Contains(warrior);
}

internal sealed class FakeConnectedGame : IConnectedGame
{
    public bool IsActive { get; set; }

    public IReadOnlyList<ConnectedOpponent> Opponents { get; set; } = [];

    public event EventHandler? Changed { add { } remove { } }
}

internal sealed class FakeEndOfGameDialogs : IEndOfGameDialogs
{
    public Task ShowInfoAsync(string title, string message) => Task.CompletedTask;

    public Task RunWithLoadingAsync(Func<Task> work) => work();

    public Task CloseAsync() => Task.CompletedTask;
}

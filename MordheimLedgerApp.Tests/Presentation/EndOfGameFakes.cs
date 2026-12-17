using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Guerriers engagés donnés par le test ; morts posés à la main.</summary>
internal sealed class FakeMercenaryRoster(List<Warrior> engaged) : IMercenaryRoster
{
    public HashSet<Warrior> Dead { get; } = new();

    public IReadOnlyList<Warrior> EngagedWarriors => engaged;

    public bool IsDead(Warrior warrior) => Dead.Contains(warrior);

    public bool IsDeadBeforeDuel(Warrior warrior) => Dead.Contains(warrior);
}

/// <summary>Guerriers donnés par le test ; hors de combat et morts posés à la main.</summary>
internal sealed class FakeResultRoster : IResultRoster
{
    public List<Warrior> Warriors { get; } = new();

    public HashSet<Warrior> OutOfAction { get; } = new();

    public HashSet<Warrior> Dead { get; } = new();

    public IReadOnlyList<Warrior> ActiveWarriors => Warriors;

    public bool IsOutOfAction(Warrior warrior) => OutOfAction.Contains(warrior);

    public bool IsDead(Warrior warrior) => Dead.Contains(warrior);
}

/// <summary>Partie connectée simulée : le test pose l'état, puis lève <see cref="Changed"/> comme le lobby.</summary>
internal sealed class FakeConnectedGame : IConnectedGame
{
    public bool IsActive { get; set; }

    public IReadOnlyList<ConnectedOpponent> Opponents { get; set; } = [];

    public string? LocalPlayerId { get; set; }

    public IReadOnlyList<ConnectedPlayer> Players { get; set; } = [];

    public string PlayerNameOf(string playerId) => Players.FirstOrDefault(p => p.Id == playerId)?.Name ?? "?";

    public GameResult? SharedResult { get; set; }

    /// <summary>Vainqueurs proposés (null = match nul).</summary>
    public List<string?> Proposed { get; } = new();

    public Task ProposeResultAsync(string? winnerPlayerId)
    {
        Proposed.Add(winnerPlayerId);
        return Task.CompletedTask;
    }

    public event EventHandler? Changed;

    public int ChangedSubscribers => Changed?.GetInvocationList().Length ?? 0;

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>Sélecteurs simulés : le test pose ce que le joueur choisit.</summary>
internal sealed class FakeEndOfGameDialogs : IEndOfGameDialogs
{
    public Func<IReadOnlyList<EquipmentItem>> PickedEquipment { get; set; } = () => [];

    /// <summary>Choix du dialog des matériaux : par défaut « Tout normal » (null).</summary>
    public Func<IReadOnlyList<MaterialChoice>, IReadOnlyList<MaterialChoice>?> PickedMaterials { get; set; } = _ => null;

    public List<(int WarbandArchetypeId, bool AllowCreate, bool Unrestricted)> EquipmentRequests { get; } = new();

    public int MaterialRequests { get; private set; }

    public Task ShowInfoAsync(string title, string message) => Task.CompletedTask;

    public Task RunWithLoadingAsync(Func<Task> work) => work();

    public Task CloseAsync() => Task.CompletedTask;

    public Task<IReadOnlyList<EquipmentItem>> PickEquipmentAsync(int warbandArchetypeId, bool allowCreate, bool unrestricted)
    {
        EquipmentRequests.Add((warbandArchetypeId, allowCreate, unrestricted));
        return Task.FromResult(PickedEquipment());
    }

    public Task<IReadOnlyList<MaterialChoice>?> PickMaterialsAsync(IReadOnlyList<MaterialChoice> choices)
    {
        MaterialRequests++;
        return Task.FromResult(PickedMaterials(choices));
    }

    public Task ShowEquipmentDetailAsync(EquipmentItem item, SpecialRule? materialRule) => Task.CompletedTask;
}

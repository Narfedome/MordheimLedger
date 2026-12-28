using CommunityToolkit.Mvvm.Messaging;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Services;

/// <summary>Partie connectée vue par la Fin de partie d'une bande, sur <see cref="LobbySession"/>. Écoute le lobby par
/// WeakReferenceMessenger (comme les fiches) : une Fin de partie fermée n'est pas retenue par la session.</summary>
public sealed class LobbyConnectedGame : IConnectedGame, IDisposable
{
    private readonly LobbySession _lobby;
    private readonly int _warbandId;

    /// <summary>Registre des captifs de la partie, gardé ici : à la fin de la partie (fermée par l'hôte, ou retour refusé),
    /// LobbySession l'oublie après avoir passé les échanges en cours à la table, et les lignes doivent encore le refléter
    /// - sinon le capteur restait bloqué sur une rançon sans réponse (recette du 2026-12-11).</summary>
    private CaptureLedger? _captures;

    public LobbyConnectedGame(LobbySession lobby, int warbandId)
    {
        _lobby = lobby;
        _warbandId = warbandId;
        _captures = lobby.Captures;
        WeakReferenceMessenger.Default.Register<LobbyChangedMessage>(this, (r, _) => ((LobbyConnectedGame)r).Changed?.Invoke(r, EventArgs.Empty));
        WeakReferenceMessenger.Default.Register<LobbyEndedMessage>(this, (r, m) => ((LobbyConnectedGame)r).Ended?.Invoke(r, m.Reason));
    }

    /// <summary>Cesse d'écouter le lobby, pour qui la garde plus longtemps que la partie.</summary>
    public void Dispose() => WeakReferenceMessenger.Default.UnregisterAll(this);

    public bool IsActive => _lobby.IsPlayingWith(_warbandId);

    /// <summary>Adversaires ayant engagé une bande, avec les Dramatis Personae lus dans leur paquet (sans l'importer).</summary>
    public IReadOnlyList<ConnectedOpponent> Opponents => _lobby.Opponents
        .Select(p => new ConnectedOpponent(p.Name,
            _lobby.State.Packages.TryGetValue(p.Id, out var json) ? OpponentRosterFacts.DramatisPersonaKeys(json) : new HashSet<string>()))
        .ToList();

    public string? LocalPlayerId => _lobby.Connection?.PlayerId;

    public IReadOnlyList<ConnectedPlayer> Players => _lobby.State.Players
        .Where(p => p.Warband is not null)
        .Select(p => new ConnectedPlayer(p.Id, p.Name, p.Warband!.Name))
        .ToList();

    public string PlayerNameOf(string playerId) => _lobby.PlayerNameOf(playerId);

    public GameResult? SharedResult => _lobby.GameResult is { } result ? new GameResult(result.Winner, result.PlayerId) : null;

    /// <summary>Le lobby envoie le vainqueur au nom de ce joueur.</summary>
    public Task ProposeResultAsync(string? winnerPlayerId) => _lobby.ProposeResultAsync(winnerPlayerId);

    public IReadOnlyDictionary<string, string?> ResultChoices => _lobby.ResultChoices;

    private CaptureLedger? Captures => _captures = _lobby.Captures ?? _captures;

    public bool HasCaptures => Captures is { } captures && captures.Mine.Concat(captures.Held).Any();

    public Capture? FindCapture(int warriorId) => Captures?.FindByWarrior(warriorId);

    public IReadOnlyList<Capture> HeldCaptures => Captures?.Held ?? [];

    public IReadOnlyList<AwaitingExchange> AwaitingMe() => Captures?.AwaitingMe() ?? [];

    public Capture? FindExchange(string captureId) => Captures?.Find(captureId);

    public Task DeclareCaptureAsync(int warriorId, string captorPlayerId, string warriorName, string roleName, string warbandName) =>
        _lobby.DeclareCaptureAsync(warriorId, captorPlayerId, warriorName, roleName, warbandName);

    public Task CancelCaptureAsync(int warriorId) => _lobby.CancelCaptureAsync(warriorId);

    public Task OfferRansomAsync(string captureId, int amount) => _lobby.OfferRansomAsync(captureId, amount);

    public Task AnswerRansomAsync(string captureId, bool accepted) => _lobby.AnswerRansomAsync(captureId, accepted);

    public Task CaptureToTableAsync(string captureId) => _lobby.CaptureToTableAsync(captureId);

    public void GameSaved() => _lobby.ForgetRejoin(_warbandId);

    public void EndAnnounced() => _lobby.TakeCloseNotice(_warbandId);

    public event EventHandler? Changed;

    public event EventHandler<LobbyCloseReason>? Ended;
}

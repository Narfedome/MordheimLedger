namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Changement de présence d'un joueur entre deux états diffusés par l'hôte.</summary>
public enum PresenceChange
{
    Disconnected,
    Returned,
    Left,
}

/// <summary>Annonce à montrer aux autres joueurs : « X est déconnecté », « X est revenu », « X a quitté la partie ».</summary>
public sealed record PresenceNotice(string PlayerId, string Name, PresenceChange Change);

/// <summary>Lecture de la présence des joueurs dans l'état d'une partie connectée.</summary>
public static class LobbyPresence
{
    /// <summary>Annonces entre deux états : déconnecté, revenu, ou parti (présent avant, absent après). Jamais d'annonce
    /// sur soi-même (selfId), ni pour un nouveau venu.</summary>
    public static IReadOnlyList<PresenceNotice> Compare(LobbySnapshot before, LobbySnapshot after, string selfId)
    {
        var afterById = after.Players.ToDictionary(p => p.Id);
        var notices = new List<PresenceNotice>();
        foreach (var previous in before.Players.Where(p => p.Id != selfId))
        {
            if (!afterById.TryGetValue(previous.Id, out var current))
                notices.Add(new PresenceNotice(previous.Id, previous.Name, PresenceChange.Left));
            else if (previous.Connected && !current.Connected)
                notices.Add(new PresenceNotice(current.Id, current.Name, PresenceChange.Disconnected));
            else if (!previous.Connected && current.Connected)
                notices.Add(new PresenceNotice(current.Id, current.Name, PresenceChange.Returned));
        }
        return notices;
    }

    /// <summary>Les autres joueurs actuellement déconnectés (place gardée).</summary>
    public static IReadOnlyList<LobbyPlayer> Disconnected(LobbySnapshot state, string selfId) =>
        [.. state.Players.Where(p => p.Id != selfId && !p.Connected)];

    /// <summary>Coupure au-delà de laquelle un invité se voit proposer de continuer sans la partie connectée : l'hôte est
    /// peut-être éteint, ce que rien ne distingue d'une longue coupure.</summary>
    public static readonly TimeSpan HostUnansweredAfter = TimeSpan.FromMinutes(2);

    /// <summary>Vrai si l'hôte ne répond plus à cet invité depuis HostUnansweredAfter. reconnectingSince : début de la
    /// coupure, null s'il est connecté.</summary>
    public static bool HostUnanswered(DateTime? reconnectingSince, DateTime now) =>
        reconnectingSince is { } since && now - since >= HostUnansweredAfter;

    /// <summary>Invités encore dans la partie, connectés ou non.</summary>
    public static int GuestsStillIn(LobbySnapshot state) => state.Players.Count(p => !p.IsHost);

    /// <summary>Invités pour qui la partie se fermerait si ce joueur la quittait maintenant (l'hôte la ferme pour tous) :
    /// non vide = demander « Fermer la partie pour tous ? » d'abord (décision 7). Toujours vide chez un invité.</summary>
    public static IReadOnlyList<string> GuestsLeftBehind(bool isHost, LobbySnapshot state) =>
        isHost ? [.. state.Players.Where(p => !p.IsHost).Select(p => p.Name)] : [];

    /// <summary>La partie commencée est jouée par cette bande : engagée par ce joueur, dont la Fin de partie n'est pas
    /// encore enregistrée. Une partie que l'hôte lance ensuite, en attendant ses invités, est une partie seule.</summary>
    public static bool IsPlayingWith(int warbandId, int? engagedWarbandId, bool started, bool localGameFinished) =>
        IsHeldBy(warbandId, engagedWarbandId, started) && !localGameFinished;

    /// <summary>La partie commencée est encore ouverte par cette bande, même si l'hôte a fini la sienne et n'attend plus que
    /// ses invités (décision 7).</summary>
    public static bool IsHeldBy(int warbandId, int? engagedWarbandId, bool started) => started && engagedWarbandId == warbandId;

    /// <summary>Partie commencée par l'hôte, « Avant la partie » pas encore validé pour cette bande (fermé par ✕) : « Lancer la
    /// partie » le rouvre, sans proposer une autre partie, qui ferait quitter celle-ci.</summary>
    public static bool AwaitsBeforeGame(bool playing, bool localGameStarted) => playing && !localGameStarted;

    /// <summary>L'hôte a fini sa partie et plus aucun invité n'y est : la partie se ferme seule.</summary>
    public static bool HostClosesByItself(bool isHost, bool localGameFinished, LobbySnapshot state) =>
        isHost && localGameFinished && GuestsStillIn(state) == 0;
}

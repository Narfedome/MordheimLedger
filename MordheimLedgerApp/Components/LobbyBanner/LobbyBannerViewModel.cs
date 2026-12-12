using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Components.LobbyBanner;

/// <summary>Sorte de ligne du bandeau de présence, qui en fixe la couleur et l'icône.</summary>
public enum LobbyBannerKind
{
    /// <summary>Ambre, durable : un joueur déconnecté dont la place est gardée.</summary>
    Disconnected,

    /// <summary>Info avec une roue : cet appareil, coupé, retente de rejoindre l'hôte.</summary>
    Reconnecting,

    /// <summary>Vert, quelques secondes : un joueur revenu, ou ce joueur de retour dans la partie.</summary>
    Returned,

    /// <summary>Quelques secondes : un joueur a quitté la partie ou a été retiré.</summary>
    Left,
}

/// <summary>Une ligne du bandeau de présence.</summary>
public sealed record LobbyBannerItem(string Text, LobbyBannerKind Kind)
{
    public bool IsReconnecting => Kind == LobbyBannerKind.Reconnecting;
}

/// <summary>Bandeau de présence d'une partie connectée, sous l'en-tête de la fiche, de la Fin de partie et de la salle
/// d'attente (maquette « Partie connectée résiliente », variante A). Un seul pour l'appareil, partagé par ces écrans :
/// « X est revenu » reste affiché 3 s même si l'écran change. Invisible hors partie connectée.</summary>
public sealed partial class LobbyBannerViewModel : ObservableObject
{
    private static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(3);

    private readonly LobbySession _session;
    private readonly List<LobbyBannerItem> _notices = [];

    public LobbyBannerViewModel(LobbySession session)
    {
        _session = session;
        WeakReferenceMessenger.Default.Register<LobbyChangedMessage>(this, (r, m) => ((LobbyBannerViewModel)r).Refresh());
        WeakReferenceMessenger.Default.Register<LobbyPresenceMessage>(this, (r, m) => ((LobbyBannerViewModel)r).OnPresence(m.Notices));
        Refresh();
    }

    private static LocalizationService Loc => LocalizationService.Instance;

    public ObservableCollection<LobbyBannerItem> Items { get; } = [];

    [ObservableProperty]
    private bool hasItems;

    private void OnPresence(IReadOnlyList<PresenceNotice> notices)
    {
        var selfId = _session.Connection?.PlayerId;
        foreach (var notice in notices)
        {
            var item = notice.Change switch
            {
                PresenceChange.Returned when notice.PlayerId == selfId => new LobbyBannerItem(Loc["LobbyReconnected"], LobbyBannerKind.Returned),
                PresenceChange.Returned => new LobbyBannerItem(string.Format(Loc["LobbyPlayerReturned"], notice.Name), LobbyBannerKind.Returned),
                PresenceChange.Left => new LobbyBannerItem(string.Format(Loc["LobbyPlayerLeft"], notice.Name), LobbyBannerKind.Left),
                // « Déconnecté » est durable : il vient de l'état (Refresh), pas d'une annonce.
                _ => null,
            };
            if (item is null) continue;
            _notices.Add(item);
            _ = DismissLaterAsync(item);
        }
        Refresh();
    }

    private async Task DismissLaterAsync(LobbyBannerItem item)
    {
        await Task.Delay(NoticeDuration);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            _notices.Remove(item);
            Refresh();
        });
    }

    /// <summary>Chez un invité coupé, la présence des autres n'est plus à jour : seule la reconnexion s'affiche.</summary>
    private void Refresh()
    {
        Items.Clear();
        if (!_session.IsActive)
            _notices.Clear();
        else if (_session.IsReconnecting)
            Items.Add(new LobbyBannerItem(string.Format(Loc["LobbyReconnecting"], _session.HostName), LobbyBannerKind.Reconnecting));
        else
        {
            foreach (var notice in _notices) Items.Add(notice);
            foreach (var player in _session.DisconnectedPlayers)
                Items.Add(new LobbyBannerItem(string.Format(Loc["LobbyPlayerDisconnected"], player.Name), LobbyBannerKind.Disconnected));
        }
        HasItems = Items.Count > 0;
    }
}

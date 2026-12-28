using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Lobby;

/// <summary>Confirmations de la partie connectée, communes à la fiche de bande, à la liste des bandes et à la salle
/// d'attente. L'action est toujours destructive (bouton rouge).</summary>
public static class LobbyConfirmations
{
    private static LocalizationService Loc => LocalizationService.Instance;

    /// <summary>Partie de l'hôte qui se fermerait pour ces invités (LobbySession.GuestsLeftBehind) : « Fermer la partie pour
    /// tous ? » (décision 7), Rester = faux. Vrai sans question s'il n'y a personne à laisser.</summary>
    public static async Task<bool> CloseForAllAsync(IReadOnlyList<string> guestsLeftBehind) =>
        guestsLeftBehind.Count == 0
        || await ConfirmAsync(Loc["LobbyCloseForAllTitle"], LeftBehindText(guestsLeftBehind), Loc["LobbyClose"], Loc["LobbyStay"]);

    /// <summary>Même question depuis la salle d'attente, avant le début : pas encore d'échanges, seulement des invités qui
    /// attendent (« Marc est encore dans la salle d'attente. »).</summary>
    public static async Task<bool> CloseWaitingRoomForAllAsync(IReadOnlyList<string> guestsLeftBehind) =>
        guestsLeftBehind.Count == 0
        || await ConfirmAsync(Loc["LobbyCloseForAllTitle"],
            string.Format(Loc[guestsLeftBehind.Count == 1 ? "LobbyStillWaitingOne" : "LobbyStillWaiting"], string.Join(", ", guestsLeftBehind)),
            Loc["LobbyClose"], Loc["LobbyStay"]);

    /// <summary>« Annuler la partie ? ». Chez l'hôte d'une partie connectée qui a encore des invités, la même question dit
    /// aussi qu'elle se ferme pour eux (une seule confirmation, Rester / Annuler la partie).</summary>
    public static Task<bool> CancelGameAsync(IReadOnlyList<string> guestsLeftBehind) =>
        guestsLeftBehind.Count == 0
            ? ConfirmAsync(Loc["CancelGameTitle"], Loc["CancelGameConfirm"], Loc["CancelGameButton"], Loc["CancelGameKeep"])
            : ConfirmAsync(Loc["CancelGameTitle"],
                $"{Loc["CancelGameConfirm"]}\n\n{Loc["CancelGameAlsoClosesForAll"]} {LeftBehindText(guestsLeftBehind)}",
                Loc["CancelGameButton"], Loc["LobbyStay"]);

    /// <summary>« Abandonner l'autre partie ? » avant d'entrer dans une partie connectée (rejoindre ou héberger) avec cette
    /// bande, quand l'appli garde la reprise d'une autre bande (LobbySession.ResumeLostByEnteringAsync) : son hôte lui garde
    /// sa place (décision 3), qui serait perdue. Garder = faux. Vrai sans question s'il n'y a rien à perdre.</summary>
    public static async Task<bool> GiveUpOtherGameAsync(LobbySession session, int warbandId) =>
        await session.ResumeLostByEnteringAsync(warbandId) is not { } other
        || await ConfirmAsync(Loc["LobbyGiveUpOtherTitle"], string.Format(Loc["LobbyGiveUpOtherConfirm"], other.HostName, other.WarbandName),
            Loc["LobbyGiveUpOther"], Loc["LobbyKeepOther"]);

    /// <summary>« Retirer X ? » (hôte, joueur déconnecté - décisions 16 et 17), depuis la salle d'attente ou pendant la
    /// partie.</summary>
    public static Task<bool> RemovePlayerAsync(string playerName, bool gameStarted) =>
        ConfirmAsync(string.Format(Loc["LobbyRemoveTitle"], playerName), Loc[LobbyTexts.RemoveConfirmKey(gameStarted)],
            Loc["LobbyRemove"], Loc["BtnCancel"]);

    /// <summary>« Continuer sans la partie connectée ? », quand l'hôte ne répond plus depuis longtemps. Attendre = faux.</summary>
    public static Task<bool> ContinueWithoutHostAsync(string hostName) =>
        ConfirmAsync(Loc["LobbyResumeWithout"], string.Format(Loc["LobbyContinueWithoutConfirm"], hostName),
            Loc["LobbyContinueWithout"], Loc["LobbyKeepWaiting"]);

    /// <summary>« Marc n'a pas fini : ses échanges… » ou « Marc, Léa n'ont pas fini : leurs échanges… ».</summary>
    private static string LeftBehindText(IReadOnlyList<string> guests) =>
        string.Format(Loc[guests.Count == 1 ? "LobbyCloseForAllConfirmOne" : "LobbyCloseForAllConfirm"], string.Join(", ", guests));

    private static Task<bool> ConfirmAsync(string title, string message, string confirmLabel, string cancelLabel) =>
        BaseViewModel.ShowConfirmAsync(title, message, confirmLabel, cancelLabel, destructive: true);
}

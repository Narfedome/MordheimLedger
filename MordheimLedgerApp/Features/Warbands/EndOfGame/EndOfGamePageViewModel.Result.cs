using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Résultat (vainqueur, récompenses du scénario, objets à usage unique) : sa logique vit dans
/// <see cref="ResultStepsViewModel"/> (Presentation). La page le construit sur sa session. Les vues d'étape lisent
/// <see cref="Result"/> ; seule la fiche d'un objet du scénario (dialog de l'appli) passe par la page.</summary>
public partial class EndOfGamePageViewModel
{
    private ResultStepsViewModel _result = null!;

    /// <summary>Partie connectée de la session courante (StartSession), gardée pour le message de fin de partie.</summary>
    private LobbyConnectedGame? _connectedGame;

    /// <summary>Partie connectée fermée pendant la Fin de partie : le joueur l'apprend ici (la fiche, dessous, ne le dit
    /// qu'une fois revenue à l'écran), et les échanges de captifs en cours sont déjà passés à la table.</summary>
    private async void OnConnectedGameEnded(LobbyCloseReason reason)
    {
        if (Result?.IsConnectedGame != true) return;
        var message = Loc[Lobby.LobbyTexts.CloseReasonKey(reason)];
        if (_connectedGame?.HasCaptures == true) message += " " + Loc["ConnectedGameEndedCaptives"];
        await ShowInfoAsync(Loc["LobbyTitle"], message);
    }

    /// <summary>Notifiée : réaffectée à chaque nouvelle session (StartSession).</summary>
    public ResultStepsViewModel Result
    {
        get => _result;
        private set => SetProperty(ref _result, value);
    }

    /// <summary>Nouveau groupe Résultat sur la session courante ; les pierres du scénario font relire la vente de
    /// l'Exploration. Le résultat par défaut est posé par son constructeur,
    /// avant la première liaison de la vue Résultat.</summary>
    private ResultStepsViewModel CreateResult(EndOfGameSession session, IConnectedGame connected)
    {
        var result = new ResultStepsViewModel(session, Loc, _dialogs, _warbandService, _services.Sequence, _services.SingleUse, connected);
        result.PropertyChanged += OnResultPropertyChanged;
        return result;
    }

    private void OnResultPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResultStepsViewModel.ScenarioWyrdstoneText)) Exploration.RefreshWyrdstoneSale();
    }

    // --- Fiche détaillée d'un objet du scénario (dialog de l'appli) ----------------------------------------------------

    [RelayCommand]
    private Task ShowScenarioItemDetail(EquipmentPick pick) => _detailDialogs.ShowEquipmentDetailDialogAsync(pick.Item, pick.MaterialRule);
}

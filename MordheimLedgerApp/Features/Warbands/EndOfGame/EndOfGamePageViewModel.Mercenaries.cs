using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Mercenaires (Francs-Tireurs, Dramatis Personae, « Une Poignée d'Or », duel) : sa logique vit dans
/// <see cref="MercenaryStepsViewModel"/> (Presentation). La page le construit sur sa session et relaie ses notifications.
/// Les vues d'étape lisent <see cref="Mercenaries"/> ; seule la carte du chef du duel lit la page (<see cref="DuelLeaderRow"/>).</summary>
public partial class EndOfGamePageViewModel
{
    private MercenaryStepsViewModel _mercenaries = null!;

    /// <summary>Notifiée : réaffectée à chaque nouvelle session (StartSession), et quatre vues d'étape y lient leur
    /// BindingContext.</summary>
    public MercenaryStepsViewModel Mercenaries
    {
        get => _mercenaries;
        private set => SetProperty(ref _mercenaries, value);
    }

    /// <summary>Nouveau groupe Mercenaires sur la session courante ; ses notifications sont relayées telles quelles à la
    /// page, qui écoute WantsDuel/LostAnyDuel pour les morts du duel (SyncPostInjuryDeaths).</summary>
    private MercenaryStepsViewModel CreateMercenaries(EndOfGameSession session, IConnectedGame connected)
    {
        var mercenaries = new MercenaryStepsViewModel(session, Loc, _dialogs, _warbandService, _services.Sequence, connected);
        mercenaries.PropertyChanged += OnMercenariesPropertyChanged;
        return mercenaries;
    }

    private void OnMercenariesPropertyChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(e.PropertyName);

    /// <summary>Ligne du chef qui affronte « Une Poignée d'Or » (la carte du duel lit la ligne complète).</summary>
    public WarriorOutcomeRow? DuelLeaderRow => Mercenaries.DuelLeader is { } leader ? _roster.RowOf(leader) : null;

    // --- Fiches détaillées du duel (dialogs de l'appli) --------------------------------------------------------------

    [RelayCommand]
    private Task ShowDuelEquipmentDetail(EquipmentQuantityChip chip) => _detailDialogs.ShowEquipmentDetailDialogAsync(chip.Item);

    [RelayCommand]
    private Task ShowDuelSkillDetail(Skill skill) => _detailDialogs.ShowSkillDetailDialogAsync(skill);

    [RelayCommand]
    private Task ShowDuelSpecialRuleDetail(SpecialRule rule) => _detailDialogs.ShowSpecialRuleDetailDialogAsync(rule);
}

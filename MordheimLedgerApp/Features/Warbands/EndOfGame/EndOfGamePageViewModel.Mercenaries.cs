using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Mercenaires (Francs-Tireurs, Dramatis Personae, « Une Poignée d'Or », duel) : sa logique vit dans
/// <see cref="MercenaryStepsViewModel"/> (Presentation). La page le construit sur sa session, lui fournit les guerriers
/// (<see cref="IMercenaryRoster"/>, provisoire) et relaie ses notifications. Les vues d'étape lisent
/// <see cref="Mercenaries"/> ; seule la carte du chef du duel lit encore la page (<see cref="DuelLeaderRow"/>).</summary>
public partial class EndOfGamePageViewModel : IMercenaryRoster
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

    // --- IMercenaryRoster (provisoire, jusqu'à l'extraction des Blessures et de l'Exploration) ----------------------

    IReadOnlyList<Warrior> IMercenaryRoster.EngagedWarriors => WarriorRows.Select(r => r.Warrior).ToList();

    bool IMercenaryRoster.IsDead(Warrior warrior) => IsDeadThisBattle(warrior);

    bool IMercenaryRoster.IsDeadBeforeDuel(Warrior warrior) =>
        WarriorRows.FirstOrDefault(r => ReferenceEquals(r.Warrior, warrior))?.IsDeadBeforeDuel == true;

    /// <summary>Ligne du chef qui affronte « Une Poignée d'Or » (la carte du duel lit la ligne complète).</summary>
    public WarriorOutcomeRow? DuelLeaderRow => Mercenaries.DuelLeader is { } leader
        ? WarriorRows.FirstOrDefault(r => ReferenceEquals(r.Warrior, leader))
        : null;

    // --- Fiches détaillées du duel (dialogs de l'appli) --------------------------------------------------------------

    [RelayCommand]
    private Task ShowDuelEquipmentDetail(EquipmentQuantityChip chip) => _detailDialogs.ShowEquipmentDetailDialogAsync(chip.Item);

    [RelayCommand]
    private Task ShowDuelSkillDetail(Skill skill) => _detailDialogs.ShowSkillDetailDialogAsync(skill);

    [RelayCommand]
    private Task ShowDuelSpecialRuleDetail(SpecialRule rule) => _detailDialogs.ShowSpecialRuleDetailDialogAsync(rule);
}

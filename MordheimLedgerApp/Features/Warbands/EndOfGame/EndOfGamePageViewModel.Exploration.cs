using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Exploration (jet, résultat et vente de pierre magique) : sa logique vit dans <see cref="ExplorationStepsViewModel"/>
/// (Presentation). La page le construit sur sa session et réagit à ce qui touche ses propres étapes : l'étape Résultat
/// n'existe qu'avec un doublon, les morts de la Fosse et du Puits. Les fiches détaillées restent dans la page.</summary>
public partial class EndOfGamePageViewModel
{
    private ExplorationStepsViewModel _exploration = null!;

    /// <summary>Notifiée : réaffectée à chaque nouvelle session (StartSession), et les vues d'étape y lient leur
    /// BindingContext.</summary>
    public ExplorationStepsViewModel Exploration
    {
        get => _exploration;
        private set => SetProperty(ref _exploration, value);
    }

    private ExplorationStepsViewModel CreateExploration(EndOfGameSession session)
    {
        var exploration = new ExplorationStepsViewModel(session, Loc, _dialogs, _services.ExplorationRewards, _services.Sequence);
        exploration.PropertyChanged += OnExplorationPropertyChanged;
        return exploration;
    }

    private void OnExplorationPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ExplorationStepsViewModel.TriggeredExplorationResult):
                OnPropertyChanged(nameof(StepLabel));
                OnPropertyChanged(nameof(IsLastStep));
                break;
            // Morts décidées après l'étape Blessure - voir EndOfGamePageViewModel.Roster.cs.
            case nameof(ExplorationStepsViewModel.PitDevouredHero) or nameof(ExplorationStepsViewModel.StatTestSickHero):
                SyncPostInjuryDeaths();
                break;
        }
    }

    // --- Fiches détaillées (dialogs de l'appli) ------------------------------------------------------------------------

    [RelayCommand]
    private Task ShowExplorationItemDetail(WarbandEquipment item) =>
        _detailDialogs.ShowEquipmentDetailDialogAsync(item.Item, item.MaterialRule, item.FoundValueOverride);

    [RelayCommand]
    private Task ShowFreeHenchmanDetail(WarriorArchetype archetype) =>
        _detailDialogs.ShowWarriorArchetypeDetailDialogAsync(archetype, Array.Empty<NamedRef>());

    [RelayCommand]
    private Task ShowBlessedWeaponDetail(WarriorEquipment item) =>
        _detailDialogs.ShowEquipmentDetailDialogAsync(item.Item, item.MaterialRule, blessingRule: item.BlessingRule);

    [RelayCommand]
    private Task ShowFreeHiredSwordDetail(HiredSword hiredSword) => _detailDialogs.ShowHiredSwordDetailDialogAsync(hiredSword);
}

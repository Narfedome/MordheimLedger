using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Exploration (jet et résultat) : sa logique vit dans <see cref="ExplorationStepsViewModel"/>
/// (Presentation). La page le construit sur sa session, lui fournit ce qu'elle tient encore
/// (<see cref="IExplorationRoster"/>, provisoire) et réagit à ce qui touche ses propres étapes : l'étape Résultat
/// n'existe qu'avec un doublon, les morts de la Fosse et du Puits, les pierres trouvées. Les écritures de Terminer
/// (Apply.Exploration) et les fiches détaillées restent dans la page.</summary>
public partial class EndOfGamePageViewModel : IExplorationRoster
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
        var exploration = new ExplorationStepsViewModel(session, Loc, _dialogs);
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
            case nameof(ExplorationStepsViewModel.FoundWyrdstoneShards):
                NotifyWyrdstoneFoundThisGameChanged();
                break;
        }
    }

    // --- IExplorationRoster (provisoire, jusqu'à l'extraction du reste de l'assistant) --------------------------------

    bool IExplorationRoster.IsVictory => WonLastGame;

    int IExplorationRoster.PromotionCount => PromotedHeroCount;

    IEnumerable<WarriorOutcomeRow> IExplorationRoster.PromotedHeroRows => PromotedHeroRows;

    Warrior? IExplorationRoster.SurvivingLeader => SurvivingLeader?.Warrior;

    EffectSubject IExplorationRoster.SubjectFor(WarriorOutcomeRow row) => SubjectFor(row);

    IReadOnlyList<HiredSword> IExplorationRoster.EligibleHiredSwords => Mercenaries.EligibleHiredSwords;

    HiredSword? IExplorationRoster.HiredSwordChosenForHire => Mercenaries.SelectedNewHiredSword;

    void IExplorationRoster.FreeHiredSwordChanged(int? hiredSwordId) => Mercenaries.FreeHiredSwordId = hiredSwordId;

    public bool WonLastGame => Result.IsVictory;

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

using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Résultat (vainqueur, récompenses du scénario, objets à usage unique) : sa logique vit dans
/// <see cref="ResultStepsViewModel"/> (Presentation). La page le construit sur sa session, lui fournit les guerriers
/// (<see cref="IResultRoster"/>, provisoire) et relaie ses notifications.</summary>
public partial class EndOfGamePageViewModel : IResultRoster
{
    private ResultStepsViewModel _result = null!;

    /// <summary>Notifiée : réaffectée à chaque nouvelle session (StartSession).</summary>
    public ResultStepsViewModel Result
    {
        get => _result;
        private set => SetProperty(ref _result, value);
    }

    /// <summary>Nouveau groupe Résultat sur la session courante ; ses notifications sont relayées telles quelles (mêmes
    /// noms que les passe-plats ci-dessous). Le résultat par défaut est posé par son constructeur, avant la première
    /// liaison de la vue Résultat.</summary>
    private ResultStepsViewModel CreateResult(EndOfGameSession session, IConnectedGame connected)
    {
        var result = new ResultStepsViewModel(session, Loc, _dialogs, _warbandService, _services.Sequence, _services.SingleUse, connected);
        result.PropertyChanged += OnResultPropertyChanged;
        return result;
    }

    private void OnResultPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(e.PropertyName);
        if (e.PropertyName == nameof(ResultStepsViewModel.ScenarioWyrdstoneText)) NotifyWyrdstoneFoundThisGameChanged();
    }

    // --- IResultRoster (provisoire, jusqu'à l'extraction des Blessures) ---------------------------------------------

    IReadOnlyList<Warrior> IResultRoster.ActiveWarriors => _allActiveWarriorRows.Select(r => r.Warrior).ToList();

    bool IResultRoster.IsOutOfAction(Warrior warrior) =>
        WarriorRows.FirstOrDefault(r => ReferenceEquals(r.Warrior, warrior))?.IsOutOfAction == true;

    bool IResultRoster.IsDead(Warrior warrior) => IsDeadThisBattle(warrior);

    // --- Fiche détaillée d'un objet du scénario (dialog de l'appli) ----------------------------------------------------

    [RelayCommand]
    private Task ShowScenarioItemDetail(EquipmentPick pick) => _detailDialogs.ShowEquipmentDetailDialogAsync(pick.Item, pick.MaterialRule);

    // --- Passe-plats provisoires des vues d'étape, retirés quand elles liront Result (tâche 8) -------------------------

    public ObservableCollection<string> ResultOptions => Result.ResultOptions;

    public string SelectedResult
    {
        get => Result.SelectedResult;
        set => Result.SelectedResult = value;
    }

    public string ScenarioName
    {
        get => Result.ScenarioName;
        set => Result.ScenarioName = value;
    }

    public ObservableCollection<WinnerOptionRow> WinnerOptions => Result.WinnerOptions;

    public WinnerOptionRow? SelectedWinner
    {
        get => Result.SelectedWinner;
        set => Result.SelectedWinner = value;
    }

    public IRelayCommand<WinnerOptionRow> SelectWinnerCommand => Result.SelectWinnerCommand;

    public string ResultChosenByText => Result.ResultChosenByText;

    public string ScenarioGoldText
    {
        get => Result.ScenarioGoldText;
        set => Result.ScenarioGoldText = value;
    }

    public string ScenarioWyrdstoneText
    {
        get => Result.ScenarioWyrdstoneText;
        set => Result.ScenarioWyrdstoneText = value;
    }

    public ObservableCollection<EquipmentPick> ScenarioRewardItems => Result.ScenarioRewardItems;

    public IAsyncRelayCommand AddScenarioItemCommand => Result.AddScenarioItemCommand;

    public IRelayCommand<EquipmentPick> RemoveScenarioItemCommand => Result.RemoveScenarioItemCommand;

    public bool HasScenarioRewardsRecap => Result.HasScenarioRewardsRecap;

    public IEnumerable<string> ScenarioRewardsRecapLines => Result.ScenarioRewardsRecapLines;

    public List<string> TakenItemLines => Result.TakenItemLines;

    public bool HasTakenItems => Result.HasTakenItems;

    public List<UsedInBattleEntry> UsedInBattleEntries => Result.UsedInBattleEntries;

    public bool HasUsedInBattleEntries => Result.HasUsedInBattleEntries;

    public ObservableCollection<AfterBattleRollEntry> AfterBattleRolls => Result.AfterBattleRolls;

    public bool HasAfterBattleRolls => Result.HasAfterBattleRolls;

    public IRelayCommand<AfterBattleRollEntry> AutoRollAfterBattleCommand => Result.AutoRollAfterBattleCommand;

    public ObservableCollection<OutOfActionLossEntry> OutOfActionLosses => Result.OutOfActionLosses;

    public bool HasOutOfActionLosses => Result.HasOutOfActionLosses;

    public IRelayCommand<OutOfActionLossEntry> AutoRollOutOfActionLossCommand => Result.AutoRollOutOfActionLossCommand;
}

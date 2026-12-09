using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Mercenaires (Francs-Tireurs, Dramatis Personae, « Une Poignée d'Or », duel) : sa logique vit dans
/// <see cref="MercenaryStepsViewModel"/> (Presentation). La page le construit sur sa session, lui fournit les guerriers
/// (<see cref="IMercenaryRoster"/>, provisoire) et relaie ses notifications.</summary>
public partial class EndOfGamePageViewModel : IMercenaryRoster
{
    public MercenaryStepsViewModel Mercenaries { get; private set; } = null!;

    /// <summary>Nouveau groupe Mercenaires sur la session courante ; ses notifications sont relayées telles quelles
    /// (mêmes noms de propriétés que les passe-plats ci-dessous).</summary>
    private MercenaryStepsViewModel CreateMercenaries(EndOfGameSession session, int warbandId)
    {
        var mercenaries = new MercenaryStepsViewModel(session, Loc, _dialogs, _warbandService, _services.Sequence,
            new LobbyConnectedGame(_lobby, warbandId));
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

    // --- Passe-plats provisoires des vues d'étape, retirés quand elles liront Mercenaries (tâche 6) -----------------

    public IEnumerable<HiredSwordUpkeepEntry> LivingHiredSwordUpkeepEntries => Mercenaries.LivingHiredSwordUpkeepEntries;

    public bool HasHiredSwordUpkeep => Mercenaries.HasHiredSwordUpkeep;

    public bool HasHiredSwordsToRecruit => Mercenaries.HasHiredSwordsToRecruit;

    public List<HiredSwordRecruitOption> AvailableHiredSwordRecruitOptions => Mercenaries.AvailableHiredSwordRecruitOptions;

    public HiredSwordRecruitOption? SelectedNewHiredSwordOption
    {
        get => Mercenaries.SelectedNewHiredSwordOption;
        set => Mercenaries.SelectedNewHiredSwordOption = value;
    }

    public HiredSword? SelectedNewHiredSword => Mercenaries.SelectedNewHiredSword;

    public string NewHiredSwordName
    {
        get => Mercenaries.NewHiredSwordName;
        set => Mercenaries.NewHiredSwordName = value;
    }

    public string? NewHiredSwordNameError => Mercenaries.NewHiredSwordNameError;

    public string? NewHiredSwordAffordError => Mercenaries.NewHiredSwordAffordError;

    public IEnumerable<DramatisPersonaUpkeepEntry> LivingDramatisPersonaUpkeepEntries => Mercenaries.LivingDramatisPersonaUpkeepEntries;

    public List<FistfulOfCrownsEntry> FistfulOfCrownsEntries => Mercenaries.FistfulOfCrownsEntries;

    public string DramatisPersonaeBaselineTreasuryDisplay => Mercenaries.DramatisPersonaeBaselineTreasuryDisplay;

    public List<FistfulOfCrownsEntry> DuelEntries => Mercenaries.DuelEntries;

    // --- Fiches détaillées du duel (dialogs de l'appli) --------------------------------------------------------------

    [RelayCommand]
    private Task ShowDuelEquipmentDetail(EquipmentQuantityChip chip) => _detailDialogs.ShowEquipmentDetailDialogAsync(chip.Item);

    [RelayCommand]
    private Task ShowDuelSkillDetail(Skill skill) => _detailDialogs.ShowSkillDetailDialogAsync(skill);

    [RelayCommand]
    private Task ShowDuelSpecialRuleDetail(SpecialRule rule) => _detailDialogs.ShowSpecialRuleDetailDialogAsync(rule);
}

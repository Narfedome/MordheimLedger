using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Blessures (hors de combat, Blessures, combats de gladiateur, bilan, prisonniers ennemis et captifs de
/// la partie connectée) : sa logique vit dans <see cref="InjuryStepsViewModel"/> (Presentation). La page le construit sur
/// sa session, lui fournit les guerriers qu'elle tient encore (<see cref="IInjuryRoster"/>, provisoire) et la partie
/// progression de l'écriture d'un guerrier, celle du groupe Progression (<see cref="Advances"/>). Les vues Hors de combat, Bilan et
/// Prisonniers lisent <see cref="Injuries"/> ; les vues Blessure et combat de gladiateur lisent encore la page (guerrier et
/// combat courants, progression, fiches détaillées) et appellent les commandes du groupe.</summary>
public partial class EndOfGamePageViewModel : IInjuryRoster
{
    private InjuryStepsViewModel _injuries = null!;

    /// <summary>Notifiée : réaffectée à chaque nouvelle session (StartSession).</summary>
    public InjuryStepsViewModel Injuries
    {
        get => _injuries;
        private set => SetProperty(ref _injuries, value);
    }

    private InjuryStepsViewModel CreateInjuries(EndOfGameSession session, IConnectedGame connected) =>
        new(session, Loc, _dialogs, _services.Injuries, _services.Sequence, connected)
        {
            ApplyProgressionAsync = Advances.ApplyProgressionAsync,
        };

    // --- IInjuryRoster (provisoire, jusqu'à l'extraction de l'Exploration et du Recrutement) ----------------------

    Warrior? IInjuryRoster.SurvivingLeader => SurvivingLeader?.Warrior;

    IEnumerable<Warrior> IInjuryRoster.Henchmen => Henchmen.Select(r => r.Warrior);

    /// <summary>Instantané figé à l'ouverture (_allActiveWarriorRows) : son contenu ne change pas en cours d'assistant.</summary>
    IReadOnlyList<Warrior> IInjuryRoster.PreviouslySick =>
        _allActiveWarriorRows.Where(r => r.Warrior.Status == WarriorStatus.Sick).Select(r => r.Warrior).ToList();

    Warrior? IInjuryRoster.WellSickHero => Exploration.StatTestSickHero?.Warrior;

    Warrior? IInjuryRoster.DevouredHero => Exploration.PitDevouredHero?.Warrior;

    // --- Fiches détaillées (dialogs de l'appli) -----------------------------------------------------------------------

    /// <summary>Puce de la portée 6 de Rancune : fiche du type de bande.</summary>
    [RelayCommand]
    private Task ShowHatredArchetypeDetail(WarbandArchetype archetype) => _detailDialogs.ShowWarbandArchetypeDetailDialogAsync(archetype);

    /// <summary>Règle spéciale permanente d'une branche (Folie 24 : Stupidité/Frénésie), comme la fiche guerrier.</summary>
    [RelayCommand]
    private Task ShowInjuryBranchSpecialRuleDetail(SpecialRule rule) => _detailDialogs.ShowSpecialRuleDetailDialogAsync(rule);

    /// <summary>Équipement et compétences du guerrier sur la carte du combat de gladiateur, comme la fiche guerrier.</summary>
    [RelayCommand]
    private Task ShowInjuryEquipmentDetail(WarriorEquipment item) =>
        _detailDialogs.ShowEquipmentDetailDialogAsync(item.Item, item.MaterialRule, item.FoundValueOverride, item.BlessingRule);

    [RelayCommand]
    private Task ShowInjurySkillDetail(WarriorSkill item) => _detailDialogs.ShowSkillDetailDialogAsync(item.Item);

    /// <summary>Équipement de départ du Gladiateur (adversaire de Vendu aux Fosses).</summary>
    [RelayCommand]
    private Task ShowPitFighterEquipmentDetail(EquipmentItem item) => _detailDialogs.ShowEquipmentDetailDialogAsync(item);

    /// <summary>Règles spéciales du guerrier (combat de gladiateur, duel de « Une Poignée d'Or »).</summary>
    [RelayCommand]
    private Task ShowWarriorSpecialRuleDetail(SpecialRuleChip item) => _detailDialogs.ShowSpecialRuleDetailDialogAsync(item.Item);

    /// <summary>Règles spéciales du Gladiateur, côté adversaire de Vendu aux Fosses.</summary>
    [RelayCommand]
    private Task ShowPitFighterSpecialRuleDetail(SpecialRule item) => _detailDialogs.ShowSpecialRuleDetailDialogAsync(item);
}

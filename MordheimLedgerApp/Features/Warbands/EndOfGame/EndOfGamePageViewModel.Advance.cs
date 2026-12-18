using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Progression (Expérience, Progression, promotions) : sa logique vit dans
/// <see cref="AdvanceStepsViewModel"/> (Presentation). La page le construit sur sa session, lui fournit le résultat de la
/// partie (<see cref="IAdvanceRoster"/>, provisoire) et la valeur de la bande avant la partie ; les vues Expérience et
/// Progression appellent ses commandes et lisent encore la page pour le guerrier courant et les fiches détaillées.</summary>
public partial class EndOfGamePageViewModel : IAdvanceRoster
{
    private AdvanceStepsViewModel _advances = null!;

    /// <summary>Notifiée : réaffectée à chaque nouvelle session (StartSession).</summary>
    public AdvanceStepsViewModel Advances
    {
        get => _advances;
        private set => SetProperty(ref _advances, value);
    }

    /// <summary>Nouveau groupe Progression sur la session courante ; la page suit ses Héros promus (recherche d'objet rare,
    /// choix d'Exploration qui les désignent).</summary>
    private AdvanceStepsViewModel CreateAdvances(EndOfGameSession session)
    {
        var advances = new AdvanceStepsViewModel(session, Loc, _dialogs, _services.Advancement, _warbandService);
        advances.PromotedHeroRowAdded += OnPromotedHeroRowAdded;
        advances.PromotedHeroRowRemoved += OnPromotedHeroRowRemoved;
        return advances;
    }

    /// <summary>Valeur de la bande avant la partie (même calcul que la fiche de bande), pour l'outsider.</summary>
    private int RatingBeforeGame() => WarbandRatingRules.Total(_allActiveWarriorRows.Select(r => r.Warrior));

    // --- IAdvanceRoster (provisoire, jusqu'à l'extraction du reste de l'assistant) -------------------------------------

    bool IAdvanceRoster.IsVictory => WonLastGame;

    // --- Fiches détaillées (dialogs de l'appli) -----------------------------------------------------------------------

    [RelayCommand]
    private Task ShowSkillDetail(Skill skill) => _detailDialogs.ShowSkillDetailDialogAsync(skill);

    [RelayCommand]
    private Task ShowSpellDetail(Spell spell) => _detailDialogs.ShowSpellDetailDialogAsync(spell);
}

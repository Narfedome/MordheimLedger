using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Progression (Expérience, Progression, promotions) : sa logique vit dans
/// <see cref="AdvanceStepsViewModel"/> (Presentation). La page le construit sur sa session ; les vues Expérience et
/// Progression appellent ses commandes, et lisent la page pour le guerrier courant et les fiches détaillées.</summary>
public partial class EndOfGamePageViewModel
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

    // --- Fiches détaillées (dialogs de l'appli) -----------------------------------------------------------------------

    [RelayCommand]
    private Task ShowSkillDetail(Skill skill) => _detailDialogs.ShowSkillDetailDialogAsync(skill);

    [RelayCommand]
    private Task ShowSpellDetail(Spell spell) => _detailDialogs.ShowSpellDetailDialogAsync(spell);
}

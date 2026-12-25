using System.ComponentModel;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Recrutement (vétérans disponibles, renvois, nouveau chef, Héros recrutés, renforts et nouveaux groupes d'Hommes de main) : sa
/// logique vit dans <see cref="RecruitmentStepsViewModel"/> (Presentation). La page le construit sur sa session, garde le Héros
/// de l'étape courante et réagit aux recrues, qui font apparaître des étapes et concernent Réallouer.</summary>
public partial class EndOfGamePageViewModel
{
    private RecruitmentStepsViewModel _recruitment = null!;

    /// <summary>Notifiée : réaffectée à chaque nouvelle session (StartSession), et les vues d'étape y lient leur
    /// BindingContext.</summary>
    public RecruitmentStepsViewModel Recruitment
    {
        get => _recruitment;
        private set => SetProperty(ref _recruitment, value);
    }

    private RecruitmentStepsViewModel CreateRecruitment(EndOfGameSession session)
    {
        var recruitment = new RecruitmentStepsViewModel(session, Loc, _dialogs, _services.Roster, _services.LeaderSuccession, _warbandService);
        recruitment.PropertyChanged += OnRecruitmentPropertyChanged;
        return recruitment;
    }

    private void OnRecruitmentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Toujours annoncée juste après RecruitedHeroRows : une seule réaction pour les deux.
        if (e.PropertyName != nameof(RecruitmentStepsViewModel.RecruitedHenchmanRows)) return;

        OnPropertyChanged(nameof(StepLabel));
        OnPropertyChanged(nameof(IsLastStep));
        // Une recrue de plus ou de moins est un porteur de Réallouer.
        Trading.RefreshReallocation();
    }
}

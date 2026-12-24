using System.ComponentModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Recrutement (vétérans disponibles, renvois, nouveau chef, Héros recrutés, renforts et nouveaux groupes d'Hommes de main) : sa
/// logique vit dans <see cref="RecruitmentStepsViewModel"/> (Presentation). La page le construit sur sa session, lui fournit ce
/// qu'elle tient encore (<see cref="IRecruitmentRoster"/>, provisoire), garde le Héros de l'étape courante et réagit aux recrues, qui
/// font apparaître des étapes et concernent Réallouer.</summary>
public partial class EndOfGamePageViewModel : IRecruitmentRoster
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

    // --- IRecruitmentRoster (provisoire, jusqu'à l'extraction du reste de l'assistant) --------------------------------

    IReadOnlyList<Warrior> IRecruitmentRoster.ActiveWarriors => _allActiveWarriorRows.Select(r => r.Warrior).ToList();

    int IRecruitmentRoster.JoinedHeadCount => Exploration.ExplorationJoinedHeadCount;

    int IRecruitmentRoster.JoinedCountFor(int warriorArchetypeId) => Exploration.ExplorationJoinedCountForArchetype(warriorArchetypeId);

    string IRecruitmentRoster.RoleNameOf(Warrior warrior) => _allActiveWarriorRows.First(r => ReferenceEquals(r.Warrior, warrior)).RoleName;

    Warrior? IRecruitmentRoster.SurvivingLeader => SurvivingLeader?.Warrior;

    Warrior? IRecruitmentRoster.LeaderDeadThisGame =>
        _allActiveWarriorRows.Select(r => r.Warrior).FirstOrDefault(w => w.IsLeader && IsDeadThisBattle(w));

    IEnumerable<WarriorOutcomeRow> IRecruitmentRoster.PromotedHeroRows => PromotedHeroRows;

    int IRecruitmentRoster.PromotedDraftIdOf(WarriorOutcomeRow promotedRow) => Advances.PromotedDraftIdOf(promotedRow);
}

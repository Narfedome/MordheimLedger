using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Post-battle sequence step 5 (Check available veterans) - a whole-band, single-card step (like
/// Captives/Experience), never per-warrior. See EndOfGamePageViewModel.Steps for its placement.</summary>
public partial class EndOfGamePageViewModel
{
    // --- Étape : Disponibilité des Vétérans (livre, étape 5) -------------------------------------

    /// <summary>Total du jet de 2D6 ("Roll 2D6 to see how much Experience worth of veterans is available
    /// for hire") - saisie libre comme tout autre jet du wizard (le joueur peut taper directement le
    /// total d'un jet physique), pas deux champs séparés par dé : aucune règle du livre ne distingue les
    /// deux dés individuellement ici (contrairement à un test de caractéristique avec exception sur un
    /// 6), seul le total compte.</summary>
    [ObservableProperty]
    private string? veteranExperienceRoll;

    partial void OnVeteranExperienceRollChanged(string? value)
    {
        VeteranExperienceRollError = null;
        // Le budget vétérans (RemainingVeteranBudget, EndOfGamePageViewModel.Recruitment.cs) en dépend
        // directement - étape RecruitHenchmen, toujours APRÈS celle-ci dans la séquence.
        OnPropertyChanged(nameof(RemainingVeteranBudget));
        OnPropertyChanged(nameof(RecruitHenchmenExistingHintDisplay));
    }

    [ObservableProperty]
    private string? veteranExperienceRollError;

    [RelayCommand]
    private void AutoRollVeteranExperience() => VeteranExperienceRoll = (Random.Shared.Next(1, 7) + Random.Shared.Next(1, 7)).ToString();

    private bool ValidateAvailableVeteransStep() =>
        CheckRoll(!int.TryParse(VeteranExperienceRoll, out _), () => VeteranExperienceRollError = Loc["EndOfGameRollRequired"]);
}

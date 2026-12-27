using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Features.Warbands.EndOfGame;

namespace MordheimLedgerApp.Features.Warbands;

/// <summary>Commande « Fin de partie » : le garde, puis la navigation vers EndOfGamePage. Le chargement (EndOfGameLoader) et
/// l'enregistrement (EndOfGameWizardViewModel.Finish) partent de l'id de la bande seul.</summary>
public partial class WarbandDetailViewModel
{
    [RelayCommand]
    private async Task EndOfGame()
    {
        if (Warband is null) return;

        // Un guerrier Malade (voir WarriorStatus.Sick) manque LA bataille que ce wizard s'apprête à
        // enregistrer - AllActiveWarriorRows (Heroes/Henchmen/HiredSwords/DramatisPersonae déjà chargés
        // par LoadAsync) suffit pour ce garde léger, sans avoir à refaire tout le chargement de
        // catalogues que EndOfGameWizardViewModel.InitializeAsync fera de toute façon une fois la page
        // poussée - pas de travail dupliqué pour le cas le plus fréquent (il y a bien des guerriers
        // actifs).
        var hasActiveWarriors = AllActiveWarriorRows.Any(r => r.Warrior.Status == WarriorStatus.Active);
        if (!hasActiveWarriors)
        {
            await ShowInfoAsync(Loc["EndOfGameTitle"], Loc["EndOfGameNoWarriors"]);
            return;
        }

        await Shell.Current.GoToAsync($"{nameof(EndOfGamePage)}?warbandId={Warband.Id}");
    }
}

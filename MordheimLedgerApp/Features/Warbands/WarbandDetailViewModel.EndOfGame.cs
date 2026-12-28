using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Rules;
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

        // Les lignes déjà chargées de la fiche suffisent à ce garde ; le reste est lu par l'assistant.
        if (!SicknessRules.CanPlayEndOfGame(AllActiveWarriorRows.Select(r => r.Warrior.Status)))
        {
            await ShowInfoAsync(Loc["EndOfGameTitle"], Loc["EndOfGameNoWarriors"]);
            return;
        }

        await Shell.Current.GoToAsync($"{nameof(EndOfGamePage)}?warbandId={Warband.Id}");
    }
}

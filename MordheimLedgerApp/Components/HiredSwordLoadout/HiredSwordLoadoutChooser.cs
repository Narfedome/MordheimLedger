using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Components;

/// <summary>Choix du lot d'équipement d'un Franc-Tireur qu'on engage (assistant de création, Fin de partie, Exploration) :
/// une ligne par lot, rappel de l'équipement fixe en tête, le lot courant (le premier par défaut) en évidence. Null = ✕,
/// le Franc-Tireur n'est pas engagé. Sans lots, rien n'est demandé : l'équipement fixe est renvoyé tel quel. Partagé par
/// BaseViewModel.ChooseHiredSwordLoadoutAsync et MauiEndOfGameDialogs, qui fournissent chacun l'affichage du dialog.</summary>
public static class HiredSwordLoadoutChooser
{
    public static async Task<HiredSwordLoadoutPick?> ChooseAsync(HiredSword hiredSword, IReadOnlyCollection<EquipmentItem> catalogue,
        int? currentChoiceIndex, Func<string, IEnumerable<ActionSheetOption>, Task<int>> showActionSheet)
    {
        var choiceIndex = currentChoiceIndex;
        if (hiredSword.StartingEquipmentChoices.Count > 0)
        {
            var loc = LocalizationService.Instance;
            var highlighted = HiredSwordLoadouts.EffectiveChoiceIndex(hiredSword, currentChoiceIndex);
            var options = new List<ActionSheetOption>();
            if (hiredSword.StartingEquipmentIds.Count > 0)
                options.Add(new ActionSheetOption(-1, string.Format(loc["HiredSwordLoadoutAlways"],
                    HiredSwordLoadoutPick.Label(hiredSword.StartingEquipmentIds, catalogue)), IsHeader: true));
            options.AddRange(hiredSword.StartingEquipmentChoices.Select((choice, index) =>
                new ActionSheetOption(index, HiredSwordLoadoutPick.Label(choice, catalogue), IsSelected: index == highlighted)));

            choiceIndex = await showActionSheet(loc["HiredSwordStartingEquipmentPh"], options);
            if (choiceIndex < 0) return null;
        }
        return HiredSwordLoadoutPick.For(hiredSword, choiceIndex, catalogue);
    }
}

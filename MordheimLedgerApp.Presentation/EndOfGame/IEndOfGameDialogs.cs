using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Ce que la Fin de partie demande à l'interface : messages, indicateur de chargement, sélecteurs, fermeture du
/// wizard. L'appli l'implémente avec ses dialogs et Shell ; les tests, avec un faux.</summary>
public interface IEndOfGameDialogs
{
    Task ShowInfoAsync(string title, string message);

    Task RunWithLoadingAsync(Func<Task> work);

    Task CloseAsync();

    /// <summary>Sélecteur d'équipement ; liste vide si le joueur n'a rien choisi.</summary>
    Task<IReadOnlyList<EquipmentItem>> PickEquipmentAsync(int warbandArchetypeId, bool allowCreate, bool unrestricted);

    /// <summary>Matériau et bénédiction de chaque arme : les choix validés, ou null pour « Tout normal ».</summary>
    Task<IReadOnlyList<MaterialChoice>?> PickMaterialsAsync(IReadOnlyList<MaterialChoice> choices);

    /// <summary>Liste de choix avec Annuler : l'index choisi, ou -1.</summary>
    Task<int> ShowActionSheetAsync(string title, IReadOnlyList<string> options);

    /// <summary>Fiche d'un objet en lecture seule, avec son matériau.</summary>
    Task ShowEquipmentDetailAsync(EquipmentItem item, SpecialRule? materialRule);

    /// <summary>Lot d'équipement d'un Franc-Tireur qu'on engage (Ogre, Tueur de Trolls) : null = ✕. Sans lots, rien n'est
    /// demandé et l'équipement fixe est renvoyé tel quel.</summary>
    Task<HiredSwordLoadoutPick?> ChooseHiredSwordLoadoutAsync(HiredSword hiredSword, IReadOnlyCollection<EquipmentItem> catalogue,
        int? currentChoiceIndex);
}

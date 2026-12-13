using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.CreateEdit;

/// <summary>Un seul écran pour toutes les armes d'un même lot d'achat (plus de
/// pagination, retour utilisateur 2026-09-25 : "plus simple d'accès et de lecture") - par arme : nom +
/// prix + ⓘ, un sélecteur segmenté Normal/Gromril/Ithilmar/Ornée (exclusif) + ⓘ de la règle du matériau,
/// une case Bénie (cumulable) + ⓘ. Aucune description en clair : le détail passe par les ⓘ.
/// Close(true) = Valider, l'appelant lit SelectedMaterial/SelectedBlessing de chaque Choices ; Close(false)
/// = Tout normal / tap à l'extérieur, l'appelant traite tout comme Normal sans bénédiction.</summary>
public partial class MaterialPickerDialogViewModel : DialogViewModel<bool>
{
    private readonly IDetailDialogService _detailDialogs;

    protected override bool CancelResult => false;

    public ObservableCollection<MaterialChoice> Choices { get; }

    public MaterialPickerDialogViewModel(IReadOnlyList<MaterialChoice> choices, IDetailDialogService detailDialogs)
    {
        Choices = new ObservableCollection<MaterialChoice>(choices);
        _detailDialogs = detailDialogs;
    }

    /// <summary>Choix proposés pour items (voir MaterialChoices.Build), avec les règles spéciales dans la langue de
    /// l'appli.</summary>
    public static async Task<List<MaterialChoice>> BuildChoicesAsync(ILibraryReader libraryService, IEnumerable<EquipmentItem> items, bool alreadyHasFreeDagger, bool allowBlessing = true)
    {
        var weapons = items.ToList();
        if (!weapons.Any(IsWeapon)) return [];
        var rules = await libraryService.GetSpecialRulesAsync(LocalizationService.Instance.Language);
        return MaterialChoices.Build(weapons, rules, alreadyHasFreeDagger, allowBlessing, LocalizationService.Instance["WarriorsMaterialNormal"]);
    }

    /// <summary>Matériau/bénédiction retenus pour chaque objet de items (voir MaterialChoices.Resolve) : rien si le
    /// dialog n'a pas été validé (confirmed != true).</summary>
    public static List<(SpecialRule? Material, SpecialRule? Blessing)> ResolveChoices(IEnumerable<EquipmentItem> items, IReadOnlyList<MaterialChoice> choices, bool? confirmed) =>
        MaterialChoices.Resolve(items, confirmed == true ? choices : null);

    /// <summary>Armes concernées par ce dialog : sans arme, pas de lecture des règles spéciales.</summary>
    private static bool IsWeapon(EquipmentItem item) =>
        item.Category is EquipmentCategory.MeleeWeapon or EquipmentCategory.MissileWeapon or EquipmentCategory.BlackPowderWeapon;

    [RelayCommand]
    private void SelectMaterial(MaterialOptionRow row) => row.Owner.Select(row);

    [RelayCommand]
    private Task ShowWeaponDetail(MaterialChoice choice) =>
        _detailDialogs.ShowEquipmentDetailDialogAsync(choice.Item, choice.SelectedMaterial, blessingRule: choice.SelectedBlessing);

    [RelayCommand]
    private Task ShowMaterialDetail(MaterialChoice choice) =>
        choice.SelectedMaterial is { } rule ? _detailDialogs.ShowSpecialRuleDetailDialogAsync(rule) : Task.CompletedTask;

    [RelayCommand]
    private Task ShowBlessingDetail(MaterialChoice choice) =>
        choice.BlessingRule is { } rule ? _detailDialogs.ShowSpecialRuleDetailDialogAsync(rule) : Task.CompletedTask;

    [RelayCommand]
    private void AllNormal() => Close(false);

    [RelayCommand]
    private void Save() => Close(true);
}

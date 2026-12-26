using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components.Dialogs;

namespace MordheimLedgerApp.Features.Library.EquipmentItems.CreateEdit;

/// <summary>Un onglet de la fiche d'un lot : la fiche d'un de ses objets.</summary>
public partial class EquipmentLotTab : ObservableObject
{
    public EquipmentItemDetailDialogViewModel Detail { get; }
    public string Name => Detail.Title;

    [ObservableProperty]
    private bool _isActive;

    public IRelayCommand SelectCommand { get; }

    public EquipmentLotTab(EquipmentItemDetailDialogViewModel detail, Action<EquipmentLotTab> select)
    {
        Detail = detail;
        SelectCommand = new RelayCommand(() => select(this));
    }
}

/// <summary>Fiche d'un lot d'équipement au choix qui mélange plusieurs objets (Épée + Hache d'un Ogre) : un onglet par objet,
/// la fiche de l'objet de l'onglet actif dessous. Choix de l'utilisateur du 2026-12-18, plutôt qu'une liste qui demande
/// d'abord quel objet ouvrir.</summary>
public partial class EquipmentLotDetailDialogViewModel : ReadOnlyDialogViewModel
{
    public List<EquipmentLotTab> Tabs { get; }

    [ObservableProperty]
    private EquipmentItemDetailDialogViewModel _selected;

    public EquipmentLotDetailDialogViewModel(string title, IReadOnlyList<EquipmentItemDetailDialogViewModel> details)
    {
        Title = title;
        Tabs = details.Select(detail => new EquipmentLotTab(detail, Select)).ToList();
        _selected = details[0];
        Tabs[0].IsActive = true;
    }

    private void Select(EquipmentLotTab tab)
    {
        foreach (var other in Tabs) other.IsActive = other == tab;
        Selected = tab.Detail;
    }
}

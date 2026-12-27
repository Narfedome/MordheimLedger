using MordheimLedgerApp.Components.Dialogs;

namespace MordheimLedgerApp.Features.Library.EquipmentItems.CreateEdit;

/// <summary>Pure XAML wrapper bound to EquipmentLotDetailDialogViewModel: all logic lives there, not here.</summary>
public partial class EquipmentLotDetailDialog : DialogContent<bool>
{
    public EquipmentLotDetailDialog(EquipmentLotDetailDialogViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}

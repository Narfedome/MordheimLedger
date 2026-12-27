using MordheimLedgerApp.Components.Dialogs;

namespace MordheimLedgerApp.Features.Lobby;

/// <summary>Vue de la fenêtre d'échange, ouverte et fermée par Services.ExchangePromptHost.</summary>
public partial class ExchangePromptDialog : DialogContent<bool>
{
    public ExchangePromptDialog(ExchangePromptDialogViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}

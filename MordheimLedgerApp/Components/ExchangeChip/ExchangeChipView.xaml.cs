using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Components.ExchangeChip;

public partial class ExchangeChipView : ContentView
{
    public ExchangeChipView()
    {
        InitializeComponent();
        // Localisateur assumé, comme LobbyBannerView : la puce se pose telle quelle dans le XAML, et son contexte est unique
        // pour l'appareil.
        BindingContext = IPlatformApplication.Current?.Services.GetService<ExchangePromptHost>();
    }
}

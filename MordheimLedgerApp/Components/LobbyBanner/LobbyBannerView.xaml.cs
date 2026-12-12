namespace MordheimLedgerApp.Components.LobbyBanner;

public partial class LobbyBannerView : ContentView
{
    public LobbyBannerView()
    {
        InitializeComponent();
        // Localisateur assumé (comme BaseViewModel.Loading) : le bandeau se pose tel quel dans le XAML de trois écrans,
        // et son ViewModel est unique pour l'appareil.
        BindingContext = IPlatformApplication.Current?.Services.GetService<LobbyBannerViewModel>();
    }
}

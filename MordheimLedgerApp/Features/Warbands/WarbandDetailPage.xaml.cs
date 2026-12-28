using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands;

public partial class WarbandDetailPage : ContentPage
{
    private readonly AppTourService _tourService;

    public WarbandDetailPage(WarbandDetailViewModel viewModel, AppTourService tourService)
    {
        InitializeComponent();
        BindingContext = viewModel;
        _tourService = tourService;
        viewModel.GameStarted += async (_, _) => await RunPendingToursAsync();

        // Cf. SettingsPage.xaml.cs / CategoryListPage de DmTools : plafonne/centre sur Desktop
        // uniquement, en code plutôt qu'en XAML (MaximumWidthRequest n'a pas de valeur sentinelle
        // "pas de contrainte" sûre à toucher sur Android/iOS). WidthRequest (pas juste Maximum) sur
        // les deux éléments : avec HorizontalOptions=Center, un élément se centre à sa taille
        // naturelle, pas à sa largeur maximale - Header (juste une flèche + un titre) se réduirait à
        // son texte et se centrerait décalé par rapport à RosterScroll.
        if (DeviceInfo.Current.Idiom == DeviceIdiom.Desktop)
        {
            Header.WidthRequest = 560;
            Header.HorizontalOptions = LayoutOptions.Center;
            RosterScroll.WidthRequest = 560;
            RosterScroll.HorizontalOptions = LayoutOptions.Center;
            PresenceBanner.WidthRequest = 560;
            PresenceBanner.HorizontalOptions = LayoutOptions.Center;
        }
    }

    // Visite de cet écran, la première fois qu'une fiche de bande s'ouvre (cf. AppTourService), une fois
    // le roster chargé par le paramètre de navigation. Remonte d'abord en haut du roster : les étapes sur
    // la carte d'un guerrier visent la première du roster, et le plugin ne fait pas défiler. Visite déjà
    // faite : seules les étapes arrivées après coup sont proposées (photo, puis compteur d'ennemis), dès qu'une carte
    // de héros les affiche.
    protected override async void OnNavigatedTo(NavigatedToEventArgs args)
    {
        base.OnNavigatedTo(args);
        if (BindingContext is WarbandDetailViewModel vm)
            await Services.UiErrors.RunAsync(async () =>
            {
                await vm.InitialLoad;
                await vm.AnnounceClosedGameAsync();
            }, GetType().Name, showMessage: false);
        await RunPendingToursAsync();
    }

    private bool _isRunningTours;

    /// <summary>À l'arrivée sur la fiche et au lancement d'une partie (le compteur d'ennemis vient d'apparaître).</summary>
    private async Task RunPendingToursAsync()
    {
        if (_isRunningTours) return;
        if (!_tourService.IsDetailTourPending && !_tourService.IsDetailPhotoTourPending && !_tourService.IsDetailEnemiesTourPending) return;
        if (BindingContext is not WarbandDetailViewModel vm) return;
        if (Components.Dialogs.DialogStack.Instance.IsClosingReadOnlyDialog) return;

        _isRunningTours = true;
        try
        {
            await vm.InitialLoad;
            if (vm.Warband is null) return;
            var hasHeroes = vm.Heroes.Count > 0;
            bool HasEnemiesCounter() => vm.Heroes.Any(h => h.HasEnemiesCounter);
            if (!_tourService.IsDetailTourPending
                && !(hasHeroes && _tourService.IsDetailPhotoTourPending)
                && !(HasEnemiesCounter() && _tourService.IsDetailEnemiesTourPending)) return;
            // Un formulaire ouvert pendant le chargement (crayon touché tout de suite) : la visite ne démarre pas par-
            // dessus, elle reste en attente et reviendra au retour sur la fiche (OnNavigatedTo).
            if (Shell.Current?.CurrentPage != this) return;
            await RosterScroll.ScrollToAsync(0, 0, false);
            if (_tourService.IsDetailTourPending)
                await _tourService.StartDetailTourAsync(hasHeroes, vm.HasInventory, HasEnemiesCounter(), this);
            else if (hasHeroes && _tourService.IsDetailPhotoTourPending)
                await _tourService.StartDetailPhotoTourAsync(this);
            if (HasEnemiesCounter() && _tourService.IsDetailEnemiesTourPending)
                await _tourService.StartDetailEnemiesTourAsync(this);
        }
        catch (Exception ex)
        {
            // Une visite qui échoue ne doit jamais bloquer l'appli : on la perd, sans plus.
            System.Diagnostics.Debug.WriteLine($"[Tour] {ex}");
        }
        finally
        {
            _isRunningTours = false;
        }
    }

    // Rafraîchit à chaque retour sur cette page (ex. depuis EndOfGamePage, qui persiste puis navigue
    // en arrière) - même pattern que les pages Bibliothèque (ex. RaceListPage.xaml.cs). Nécessaire
    // depuis que Fin de Partie est une page Shell distincte plutôt qu'une dialog : OnWarbandIdChanged
    // (WarbandDetailViewModel) ne se redéclenche pas quand l'id est inchangé après un
    // Shell.GoToAsync(".."), contrairement à l'ancien flux où EndOfGame() rappelait LoadAsync
    // directement dans le même appel de commande. Pas au PREMIER affichage : le paramètre de
    // navigation (warbandId) a déjà déclenché LoadAsync via OnWarbandIdChanged - recharger ici aussi
    // construisait tout le roster deux fois à chaque ouverture (repéré le 2026-09-24).
    private bool _hasAppeared;

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (!_hasAppeared)
        {
            _hasAppeared = true;
            return;
        }

        if (Components.Dialogs.DialogStack.Instance.IsClosingReadOnlyDialog) return;

        // Seulement si quelque chose a été écrit en base depuis le dernier chargement (Fin de partie
        // enregistrée...) : un formulaire annulé, une Fin de partie abandonnée ou une simple consultation ne
        // relisent plus toute la fiche (refonte de novembre 2026).
        if (BindingContext is WarbandDetailViewModel vm && !vm.IsUpToDate)
            await Services.UiErrors.RunAsync(() => vm.LoadAsync(vm.WarbandId), GetType().Name);
    }
}

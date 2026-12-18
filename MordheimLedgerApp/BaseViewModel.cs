using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp;

public abstract partial class BaseViewModel : ObservableObject
{
    public LocalizationService Loc => LocalizationService.Instance;
    public ThemeService Theme => ThemeService.Instance;

    // Cached per ViewModel instance (LoadingService is registered Transient): each page gets its own
    // loading indicator, so a long load on one tab doesn't show a spinner on another tab visited
    // meanwhile. Résolu ici plutôt qu'injecté (exception assumée au plan Clean Code, lot 3) : ~60 ViewModels en
    // héritent, dont tous les dialogs construits avec new.
    private LoadingService? _loading;
    public LoadingService Loading =>
        _loading ??= IPlatformApplication.Current!.Services.GetRequiredService<LoadingService>();

    // Shell.Current d'abord - c'est l'ancre stable que les ~10 XxxPickerService utilisent déjà pour
    // leurs propres Push/PopModalAsync (voir DialogNavigationGate). Windows[0].Page n'est PAS un
    // équivalent fiable une fois le Shell actif : OnboardingViewModel le réassigne lui-même
    // (Application.Current.Windows[0].Page = _shell) au lancement, et rien ne garantit qu'il continue à
    // pointer vers le Shell une fois des pages modales empilées par-dessus - ancrer DialogStack dessus
    // pouvait faire pousser une dialog sur un contexte de navigation différent de celui utilisé par le
    // sélecteur ouvrant, causant exactement le symptôme observé (la dialog imbriquée s'ouvre comme une
    // page Shell à part - flèche retour sur Android - au lieu d'une carte superposée). Repli sur
    // Windows[0].Page uniquement pendant la fenêtre d'onboarding, avant que le Shell ne soit la page
    // active (OnboardingViewModel appelle déjà ShowActionSheetAsync à ce moment-là).
    private static Page CurrentPage => (Page?)Shell.Current ?? Application.Current!.Windows[0].Page!;

    protected Task<bool> ConfirmDeleteAsync(string itemName) =>
        ConfirmAsync(Loc["DialogDelete"], string.Format(Loc["DialogDeleteConfirm"], itemName), Loc["BtnDelete"], Loc["BtnCancel"], destructive: true);

    /// <summary>Confirmation à 2 boutons, action à droite. Libellés d'action (« Supprimer », « Abandonner »...)
    /// de préférence à Oui / Non, qui restent le défaut ; destructive = bouton d'action en rouge.</summary>
    protected async Task<bool> ConfirmAsync(string title, string message, string? confirmLabel = null, string? cancelLabel = null, bool destructive = false)
    {
        var popup = new ConfirmDialog(new ConfirmDialogViewModel(title, message, confirmLabel ?? Loc["DialogYes"], cancelLabel ?? Loc["DialogNo"], destructive));
        return await ShowDialogAsync(popup) is true;
    }

    protected Task ShowErrorAsync(Exception ex)
    {
        var popup = new ConfirmDialog(new ConfirmDialogViewModel(Loc["ErrorTitle"], ex.Message, Loc["DialogOk"], null));
        return ShowDialogAsync(popup);
    }

    protected Task ShowInfoAsync(string title, string message)
    {
        var popup = new ConfirmDialog(new ConfirmDialogViewModel(title, message, Loc["DialogOk"], null));
        return ShowDialogAsync(popup);
    }

    /// <summary>Nouveautés de la version installée (puces du changelog, voir WhatsNewService).</summary>
    protected Task ShowWhatsNewAsync(IReadOnlyList<string> items) =>
        ShowDialogAsync(new WhatsNewDialog(new WhatsNewDialogViewModel(WhatsNewService.CurrentVersion ?? string.Empty, items)));

    protected async Task<string?> ShowPromptAsync(string title, string message, string placeholder = "", string initialValue = "")
    {
        var popup = new PromptDialog(new PromptDialogViewModel(title, message, placeholder, initialValue, Loc["DialogYes"], Loc["DialogNo"]));
        return await ShowDialogAsync(popup);
    }

    /// <summary>Ouvre (ou pousse dans la pile existante, voir DialogStack) le dialog donné - un seul
    /// Popup natif CommunityToolkit.Maui reste jamais ouvert à la fois, quelle que soit la profondeur
    /// d'imbrication (dialog qui en ouvre un autre).</summary>
    protected Task<TResult?> ShowDialogAsync<TResult>(DialogContent<TResult> content) =>
        DialogStack.Instance.PushAsync(content, CurrentPage);

    /// <summary>Partage d'une entrée du Codex (v2, lots 2 et 3), voir ShareAsync. entityType : table du catalogue (ex.
    /// typeof(EquipmentItemEntity)) ; un type de bande emmène ses types de guerrier et ses listes d'équipement
    /// (ExchangeService.ExportCatalogAsync).</summary>
    /// Service résolu ici (exception assumée, comme Loading) : ~15 ViewModels du Codex partagent, souvent créés avec new.
    protected Task ShareCatalogEntryAsync(Type entityType, int id, string name) =>
        ShareAsync(name, isWarband: false, options => IPlatformApplication.Current!.Services
            .GetRequiredService<Core.Exchange.ExchangeService>()
            .ExportCatalogAsync(new[] { new Core.Exchange.CatalogItemRef(entityType, id) }, options));

    /// <summary>Partage d'une bande ou d'une entrée du Codex : le joueur choisit un fichier .mordheim (feuille de partage
    /// du système, lot 2) ou un QR code (lot 3 ; une bande y voyage sans son contenu du Codex, découpée en plusieurs QR si
    /// besoin - ExchangeQrCodes). export reçoit les options d'export adaptées au mode choisi.</summary>
    protected async Task ShareAsync(string name, bool isWarband,
        Func<Core.Exchange.ExchangeExportOptions, Task<Core.Exchange.ExchangePackage>> export)
    {
        var choice = await ShowActionSheetAsync(Loc["ShareTitle"], Loc["ShareAsFile"], Loc["ShareAsQr"]);
        if (choice is null) return;
        try
        {
            if (choice == Loc["ShareAsFile"])
            {
                Core.Exchange.ExchangePackage package = null!;
                await Loading.RunAsync(async () => package = await export(new Core.Exchange.ExchangeExportOptions()));
                await Services.ExchangeFiles.ShareAsync(package, name);
                return;
            }

            IReadOnlyList<string> codes = [];
            await Loading.RunAsync(async () => codes = Core.Exchange.ExchangeQrCodes.Encode(await export(isWarband
                ? Core.Exchange.ExchangeExportOptions.QrWarband
                : Core.Exchange.ExchangeExportOptions.QrCatalog)));
            await ShowDialogAsync(new Features.Exchange.QrCodeDialog(new Features.Exchange.QrCodeDialogViewModel(name, codes, isWarband)));
        }
        catch (Core.Exchange.ExchangeTooLargeForQrException)
        {
            await ShowInfoAsync(Loc["ShareTitle"], Loc["QrTooLarge"]);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync(ex);
        }
    }

    /// <summary>Ouvre un formulaire de création/modification en page plein écran (voir FormNavigator) -
    /// même contrat que ShowDialogAsync.</summary>
    protected Task<TResult?> ShowFormAsync<TResult>(Components.FormPage.FormContent<TResult> content) =>
        Components.FormPage.FormNavigator.PushAsync(content);

    protected async Task<string?> ShowActionSheetAsync(string title, params string[] options)
    {
        var index = await ShowActionSheetIndexAsync(title, options);
        return index >= 0 && index < options.Length ? options[index] : null;
    }

    protected Task<int> ShowActionSheetIndexAsync(string title, params string[] options)
    {
        var popup = new ActionSheetDialog(new ActionSheetDialogViewModel(title, options, Loc["BtnCancel"]));
        return ShowDialogAsync(popup);
    }

    /// <summary>Choix du lot d'équipement d'un Franc-Tireur qu'on engage (assistant de création, Fin de partie, Exploration) :
    /// une ligne par lot, rappel de l'équipement fixe en tête, le lot courant (le premier par défaut) en évidence. Null = ✕,
    /// le Franc-Tireur n'est pas engagé. Sans lots, rien n'est demandé : l'équipement fixe est renvoyé tel quel.</summary>
    protected async Task<Components.HiredSwordLoadoutPick?> ChooseHiredSwordLoadoutAsync(Core.Models.Library.HiredSword hiredSword,
        IReadOnlyCollection<Core.Models.Library.EquipmentItem> catalogue, int? currentChoiceIndex = null)
    {
        var choiceIndex = currentChoiceIndex;
        if (hiredSword.StartingEquipmentChoices.Count > 0)
        {
            var highlighted = Core.Rules.HiredSwordLoadouts.EffectiveChoiceIndex(hiredSword, currentChoiceIndex);
            var options = new List<ActionSheetOption>();
            if (hiredSword.StartingEquipmentIds.Count > 0)
                options.Add(new ActionSheetOption(-1, string.Format(Loc["HiredSwordLoadoutAlways"],
                    Components.HiredSwordLoadoutPick.Label(hiredSword.StartingEquipmentIds, catalogue)), IsHeader: true));
            options.AddRange(hiredSword.StartingEquipmentChoices.Select((choice, index) =>
                new ActionSheetOption(index, Components.HiredSwordLoadoutPick.Label(choice, catalogue), IsSelected: index == highlighted)));

            choiceIndex = await ShowActionSheetIndexAsync(Loc["HiredSwordStartingEquipmentPh"], options);
            if (choiceIndex < 0) return null;
        }
        return Components.HiredSwordLoadoutPick.For(hiredSword, choiceIndex, catalogue);
    }

    /// <summary>Pre-built option list variant - lets a caller mix in non-selectable header rows.</summary>
    protected Task<int> ShowActionSheetIndexAsync(string title, IEnumerable<ActionSheetOption> options)
    {
        var popup = new ActionSheetDialog(new ActionSheetDialogViewModel(title, options, Loc["BtnCancel"]));
        return ShowDialogAsync(popup);
    }
}

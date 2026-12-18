using MordheimLedgerApp.Components;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Features.Warbands.CreateEdit;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Dialogs de la Fin de partie dans l'appli. L'indicateur de chargement est celui de la page (même instance,
/// voir l'enregistrement d'EndOfGamePageViewModel dans MauiProgram) : la page lie son voile dessus.</summary>
public sealed class MauiEndOfGameDialogs(LoadingService loading, IEquipmentPickerService equipmentPicker, IDetailDialogService detailDialogs)
    : IEndOfGameDialogs
{
    public Task ShowInfoAsync(string title, string message)
    {
        var loc = LocalizationService.Instance;
        return DialogStack.Instance.PushAsync(new ConfirmDialog(new ConfirmDialogViewModel(title, message, loc["DialogOk"], null)),
            BaseViewModel.CurrentPage);
    }

    public Task RunWithLoadingAsync(Func<Task> work) => loading.RunAsync(work);

    public Task CloseAsync() => Shell.Current.GoToAsync("..");

    public Task<IReadOnlyList<EquipmentItem>> PickEquipmentAsync(int warbandArchetypeId, bool allowCreate, bool unrestricted) =>
        equipmentPicker.PickEquipmentAsync(warbandArchetypeId, allowCreate: allowCreate, unrestricted: unrestricted);

    public async Task<IReadOnlyList<MaterialChoice>?> PickMaterialsAsync(IReadOnlyList<MaterialChoice> choices)
    {
        var confirmed = await DialogStack.Instance.PushAsync(new MaterialPickerDialog(new MaterialPickerDialogViewModel(choices, detailDialogs)),
            BaseViewModel.CurrentPage);
        return confirmed == true ? choices : null;
    }

    public Task<int> ShowActionSheetAsync(string title, IReadOnlyList<string> options) =>
        DialogStack.Instance.PushAsync(new ActionSheetDialog(new ActionSheetDialogViewModel(title, options.ToArray(),
            LocalizationService.Instance["BtnCancel"])), BaseViewModel.CurrentPage);

    public Task ShowEquipmentDetailAsync(EquipmentItem item, SpecialRule? materialRule) =>
        detailDialogs.ShowEquipmentDetailDialogAsync(item, materialRule);

    public Task<HiredSwordLoadoutPick?> ChooseHiredSwordLoadoutAsync(HiredSword hiredSword, IReadOnlyCollection<EquipmentItem> catalogue,
        int? currentChoiceIndex) =>
        HiredSwordLoadoutChooser.ChooseAsync(hiredSword, catalogue, currentChoiceIndex, (title, options) =>
            DialogStack.Instance.PushAsync(new ActionSheetDialog(new ActionSheetDialogViewModel(title, options,
                LocalizationService.Instance["BtnCancel"])), BaseViewModel.CurrentPage));
}

using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Dialogs de la Fin de partie dans l'appli. L'indicateur de chargement est celui de la page (même instance,
/// voir l'enregistrement d'EndOfGamePageViewModel dans MauiProgram) : la page lie son voile dessus.</summary>
public sealed class MauiEndOfGameDialogs(LoadingService loading) : IEndOfGameDialogs
{
    public Task ShowInfoAsync(string title, string message)
    {
        var loc = LocalizationService.Instance;
        return DialogStack.Instance.PushAsync(new ConfirmDialog(new ConfirmDialogViewModel(title, message, loc["DialogOk"], null)),
            BaseViewModel.CurrentPage);
    }

    public Task RunWithLoadingAsync(Func<Task> work) => loading.RunAsync(work);

    public Task CloseAsync() => Shell.Current.GoToAsync("..");
}

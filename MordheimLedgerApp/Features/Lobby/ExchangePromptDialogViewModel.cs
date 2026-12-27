using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Presentation.Lobby;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Lobby;

/// <summary>Fenêtre d'échange (<see cref="ExchangePromptViewModel"/>) dans un dialog. Elle ne se ferme pas elle-même : une
/// réponse ou « Plus tard » change <see cref="Prompt"/>, et ExchangePromptHost la ferme quand l'écran le permet. En lecture
/// seule pour DialogStack : rien n'est écrit en base, l'écran du dessous n'a pas à se recharger.</summary>
public sealed partial class ExchangePromptDialogViewModel(ExchangePromptViewModel prompt) : ReadOnlyDialogViewModel
{
    public ExchangePromptViewModel Prompt { get; } = prompt;

    /// <summary>Fermée par ExchangePromptHost ; sinon (page dépilée par la plateforme), le résultat est
    /// <see cref="ReadOnlyDialogViewModel.CancelResult"/>.</summary>
    internal void Dismiss() => Close(true);

    /// <summary>Tap sur le voile et retour Android : « Plus tard ».</summary>
    protected override Task<bool> ConfirmCancelAsync()
    {
        Prompt.LaterCommand.Execute(null);
        return Task.FromResult(false);
    }

    [RelayCommand]
    private Task Propose() => UiErrors.RunAsync(() => Prompt.ProposeCommand.ExecuteAsync(null), "ExchangePrompt.Propose");

    [RelayCommand]
    private Task Pay() => UiErrors.RunAsync(() => Prompt.PayCommand.ExecuteAsync(null), "ExchangePrompt.Pay");

    [RelayCommand]
    private Task Refuse() => UiErrors.RunAsync(() => Prompt.RefuseCommand.ExecuteAsync(null), "ExchangePrompt.Refuse");

    [RelayCommand]
    private Task ToTable() => UiErrors.RunAsync(() => Prompt.ToTableCommand.ExecuteAsync(null), "ExchangePrompt.ToTable");
}

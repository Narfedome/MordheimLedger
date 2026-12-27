using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Services;

/// <summary>Échecs de la Fin de partie dans le journal de l'appli, avec le message d'erreur habituel (<see cref="UiErrors"/>).</summary>
public sealed class EndOfGameErrors : IEndOfGameErrors
{
    public Task RunAsync(Func<Task> work, string context) => UiErrors.RunAsync(work, context);

    public void Log(string context, Exception exception) => CrashLogger.LogException(context, exception);
}

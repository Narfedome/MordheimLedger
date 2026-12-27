namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Échecs que la Fin de partie ne peut pas laisser remonter à un appelant : l'appli les écrit dans son journal d'erreurs.</summary>
public interface IEndOfGameErrors
{
    /// <summary>Exécute <paramref name="work"/> ; un échec est noté au journal et signalé au joueur, jamais relancé.</summary>
    Task RunAsync(Func<Task> work, string context);

    /// <summary>Note un échec au journal, sans message.</summary>
    void Log(string context, Exception exception);
}

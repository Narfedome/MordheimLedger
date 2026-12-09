namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Ce que la Fin de partie demande à l'interface : messages, indicateur de chargement, fermeture du wizard.
/// L'appli l'implémente avec ses dialogs et Shell ; les tests, avec un faux.</summary>
public interface IEndOfGameDialogs
{
    Task ShowInfoAsync(string title, string message);

    Task RunWithLoadingAsync(Func<Task> work);

    Task CloseAsync();
}

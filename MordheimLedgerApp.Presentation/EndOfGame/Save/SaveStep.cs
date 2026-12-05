namespace MordheimLedgerApp.Presentation.EndOfGame.Save;

/// <summary>Une écriture de la Fin de partie à Terminer, nommée d'après <see cref="EndOfGameSaveOrder.Names"/>.</summary>
public sealed record SaveStep(string Name, Func<SaveContext, Task> RunAsync);

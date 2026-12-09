namespace MordheimLedgerApp.Presentation.EndOfGame.Save;

/// <summary>Enregistrement de la Fin de partie à Terminer : les étapes, exactement celles de
/// <see cref="EndOfGameSaveOrder.Names"/> et dans cet ordre, exécutées l'une après l'autre. L'appelant fournit la
/// transaction.</summary>
public sealed class EndOfGameSave
{
    private readonly IReadOnlyList<SaveStep> _steps;

    public EndOfGameSave(IReadOnlyList<SaveStep> steps)
    {
        if (!steps.Select(s => s.Name).SequenceEqual(EndOfGameSaveOrder.Names))
            throw new InvalidOperationException(
                $"Étapes d'enregistrement attendues : {string.Join(", ", EndOfGameSaveOrder.Names)} ; reçues : {string.Join(", ", steps.Select(s => s.Name))}.");
        _steps = steps;
    }

    public async Task ApplyAsync(SaveContext context)
    {
        foreach (var step in _steps)
            await step.RunAsync(context);
    }
}

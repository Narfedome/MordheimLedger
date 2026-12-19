namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;

/// <summary>Ce que le groupe Progression lit de la page (provisoire, jusqu'à l'extraction du reste de l'assistant) : le
/// résultat de la partie, pour l'XP du chef vainqueur.</summary>
public interface IAdvanceRoster
{
    /// <summary>La bande a gagné la partie.</summary>
    bool IsVictory { get; }
}

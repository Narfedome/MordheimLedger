namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;

/// <summary>Ce que le groupe Progression lit des autres groupes : le résultat de la partie, pour l'XP du chef vainqueur.</summary>
public interface IAdvanceRoster
{
    /// <summary>La bande a gagné la partie.</summary>
    bool IsVictory { get; }
}

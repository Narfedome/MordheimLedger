using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;

/// <summary>Guerriers vus par le groupe Résultat (objets à usage unique).</summary>
public interface IResultRoster
{
    /// <summary>Guerriers vivants du roster actif à l'ouverture, Malades compris, chef en premier : les instances que le
    /// wizard tient en mémoire jusqu'à Terminer.</summary>
    IReadOnlyList<Warrior> ActiveWarriors { get; }

    /// <summary>Mis hors de combat pendant cette bataille.</summary>
    bool IsOutOfAction(Warrior warrior);

    /// <summary>Mort pendant cette Fin de partie, toutes causes comprises.</summary>
    bool IsDead(Warrior warrior);
}

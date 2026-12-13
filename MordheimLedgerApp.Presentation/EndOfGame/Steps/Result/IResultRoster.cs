using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;

/// <summary>Guerriers vus par le groupe Résultat (objets à usage unique). **Provisoire** : le brouillon ne porte pas encore
/// les guerriers ; la page l'implémente sur ses lignes de guerriers jusqu'à l'extraction des Blessures (tranche 4).</summary>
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

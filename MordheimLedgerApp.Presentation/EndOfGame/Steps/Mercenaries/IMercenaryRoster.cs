using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;

/// <summary>Guerriers vus par les Mercenaires. **Provisoire** : le brouillon ne porte pas encore les guerriers ; la page
/// l'implémente sur ses lignes de guerriers jusqu'à l'extraction des Blessures et de l'Exploration (tranches 4 et 5),
/// qui publieront ces morts dans la session.</summary>
public interface IMercenaryRoster
{
    /// <summary>Guerriers engagés dans cette bataille (Actifs à l'ouverture), chef en premier.</summary>
    IReadOnlyList<Warrior> EngagedWarriors { get; }

    /// <summary>Mort pendant cette Fin de partie, toutes causes comprises (Blessures, Fosse, duel).</summary>
    bool IsDead(Warrior warrior);

    /// <summary>Mort avant le duel d'« Une Poignée d'Or » (Blessures, Fosse).</summary>
    bool IsDeadBeforeDuel(Warrior warrior);
}

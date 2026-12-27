using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Core.Rules;

/// <summary>Compteur « Ennemis hors de combat » d'un Héros pendant la partie (livre, XP de chaque scénario : +1 par ennemi
/// mis hors de combat, Héros seulement).</summary>
public static class EnemiesOutOfActionRules
{
    /// <summary>Ce guerrier a un compteur : partie en cours, Héros présent à la bataille et qui gagne de l'XP (ni groupe
    /// d'Hommes de main, ni Franc-Tireur, ni Dramatis Persona).</summary>
    public static bool HasCounter(bool gameInProgress, Warrior warrior) =>
        gameInProgress && warrior is { IsHero: true, GainsExperience: true, Status: WarriorStatus.Active };

    /// <summary>Ennemis comptés pour l'XP de cette partie. Le nombre gardé d'une partie finie ne compte plus.</summary>
    public static int CountFor(bool gameInProgress, Warrior warrior) =>
        HasCounter(gameInProgress, warrior) ? Math.Max(0, warrior.EnemiesOutOfAction) : 0;
}

using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Core.Rules;

/// <summary>Limite de 6 Héros par bande et promotion d'un Homme de main (HenchmanAdvanceTable.IsPromotion, 10-12). Le maximum vient
/// de la FAQ de Mordheim (Tuomas Pirinen, auteur du jeu, https://mordheimer.net/docs/faqs) : un « Ce gars est doué » en trop se
/// relance. Il bloque une promotion, mais n'empêche pas un recrutement, seulement averti (décision de l'utilisateur).</summary>
public static class PromotionRules
{
    /// <summary>Le même pour toutes les bandes, sans lien avec le MaxCount des types de guerriers.</summary>
    public const int MaxHeroes = 6;

    public static bool CanPromoteToHero(int currentHeroCount) => currentHeroCount < MaxHeroes;

    public static bool ExceedsHeroLimit(int heroCount) => heroCount > MaxHeroes;

    /// <summary>Un Héros de la bande : ni Franc-Tireur (https://mordheimer.net/docs/campaigns/hired-swords), ni Dramatis Persona
    /// (décision de l'utilisateur), ni guerrier passé à l'adversaire.</summary>
    public static bool IsWarbandHero(Warrior warrior) =>
        warrior.IsHero && !warrior.IsHiredSword && !warrior.IsDramatisPersona && !warrior.IsHostileThisBattle;

    /// <summary>Prend-il une des 6 places ? Un Héros Indisponible garde la sienne ; mort ou parti, il la libère.</summary>
    public static bool CountsTowardHeroLimit(bool isWarbandHero, WarriorStatus status) =>
        isWarbandHero && status is not (WarriorStatus.Dead or WarriorStatus.Retired);
}

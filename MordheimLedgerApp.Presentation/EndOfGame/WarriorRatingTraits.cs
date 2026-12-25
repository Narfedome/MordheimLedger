using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Ce que la valeur de bande lit d'un guerrier en plus de son XP et de son effectif (WarbandRatingRules) : fixé à son
/// recrutement, aucune étape ne le change.</summary>
public sealed record WarriorRatingTraits(bool IsLargeCreature, int? HiredSwordBaseRating, int? DramatisPersonaRatingBonus, bool IsHostileThisBattle)
{
    public static WarriorRatingTraits Of(Warrior warrior) =>
        new(warrior.IsLargeCreature, warrior.HiredSwordBaseRating, warrior.DramatisPersonaRatingBonus, warrior.IsHostileThisBattle);
}

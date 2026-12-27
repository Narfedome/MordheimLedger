namespace MordheimLedgerApp.Core.Rules;

/// <summary>Ce qu'une Blessure grave change du profil d'un Héros : une caractéristique (Field, de CharacteristicDelta),
/// l'expérience gagnée, ou la perte de tout l'équipement.</summary>
public sealed record InjuryProfileEffect(CharacteristicField? Field, int CharacteristicDelta, int Experience, bool LosesAllEquipment)
{
    public static readonly InjuryProfileEffect None = new(null, 0, 0, false);
}

/// <summary>
/// Effet d'une Blessure grave sur le profil (SeriousInjuryEffectTable, Palier 1) : -1 à une caractéristique, +1 XP
/// (Survie miraculeuse, 66), tout l'équipement perdu (Dépouillé, 36). Les effets sur le statut (parties manquées,
/// retraite) sont dans InjuryStatusRules. Utilisé par l'écriture (InjuryService) et par le brouillon
/// (InjuryDraftProjection).
/// </summary>
public static class InjuryProfileEffects
{
    public static InjuryProfileEffect Of(SeriousInjuryOutcome outcome) => outcome.Kind switch
    {
        SeriousInjuryEffectKind.CharacteristicPenalty when outcome.Field is { } field => new(field, -1, 0, false),
        SeriousInjuryEffectKind.LoseAllEquipment => new(null, 0, 0, true),
        SeriousInjuryEffectKind.GainExperience => new(null, 0, 1, false),
        _ => InjuryProfileEffect.None,
    };
}

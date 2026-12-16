using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Profil d'un guerrier dans le brouillon : M, CC, CT, F, E, PV, I, A, Cd.</summary>
public sealed record CharacteristicProfile(int Movement, int WeaponSkill, int BallisticSkill, int Strength, int Toughness,
    int Wounds, int Initiative, int Attacks, int Leadership)
{
    public static CharacteristicProfile Of(Warrior warrior) => new(warrior.Movement, warrior.WeaponSkill, warrior.BallisticSkill,
        warrior.Strength, warrior.Toughness, warrior.Wounds, warrior.Initiative, warrior.Attacks, warrior.Leadership);

    /// <summary>Le profil avec une caractéristique changée, comme Core.Rules.CharacteristicModifier.Apply.</summary>
    public CharacteristicProfile With(CharacteristicField field, int delta) => field switch
    {
        CharacteristicField.Movement => this with { Movement = Movement + delta },
        CharacteristicField.WeaponSkill => this with { WeaponSkill = WeaponSkill + delta },
        CharacteristicField.BallisticSkill => this with { BallisticSkill = BallisticSkill + delta },
        CharacteristicField.Strength => this with { Strength = Strength + delta },
        CharacteristicField.Toughness => this with { Toughness = Toughness + delta },
        CharacteristicField.Wounds => this with { Wounds = Wounds + delta },
        CharacteristicField.Initiative => this with { Initiative = Initiative + delta },
        CharacteristicField.Attacks => this with { Attacks = Attacks + delta },
        CharacteristicField.Leadership => this with { Leadership = Leadership + delta },
        _ => this,
    };
}

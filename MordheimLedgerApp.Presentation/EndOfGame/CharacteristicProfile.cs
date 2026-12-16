using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Profil d'un guerrier dans le brouillon : M, CC, CT, F, E, PV, I, A, Cd.</summary>
public sealed record CharacteristicProfile(int Movement, int WeaponSkill, int BallisticSkill, int Strength, int Toughness,
    int Wounds, int Initiative, int Attacks, int Leadership)
{
    public static CharacteristicProfile Of(Warrior warrior) => new(warrior.Movement, warrior.WeaponSkill, warrior.BallisticSkill,
        warrior.Strength, warrior.Toughness, warrior.Wounds, warrior.Initiative, warrior.Attacks, warrior.Leadership);

    /// <summary>Le profil avec une caractéristique changée par la règle Core.Rules.CharacteristicModifier.Apply.</summary>
    public CharacteristicProfile With(CharacteristicField field, int delta)
    {
        var warrior = new Warrior
        {
            Movement = Movement, WeaponSkill = WeaponSkill, BallisticSkill = BallisticSkill, Strength = Strength,
            Toughness = Toughness, Wounds = Wounds, Initiative = Initiative, Attacks = Attacks, Leadership = Leadership,
        };
        CharacteristicModifier.Apply(warrior, field, delta);
        return Of(warrior);
    }
}

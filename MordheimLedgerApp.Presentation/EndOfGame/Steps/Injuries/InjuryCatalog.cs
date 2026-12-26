using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;

/// <summary>Catalogue du groupe Blessures : les blessures (puces du brouillon), le Zombie (captif tué par des Morts-Vivants)
/// et les sorts réservés au type de la bande (Zombie pour les Morts-Vivants, sacrifice pour le Culte des Possédés), lus à
/// l'ouverture ; les types de bande (cible d'une Rancune), relus à chaque choix dans la langue du moment
/// (WarbandArchetypesIn reçoit son code).</summary>
public sealed record InjuryCatalog(IReadOnlyList<Injury> Injuries, Func<string, Task<IReadOnlyList<WarbandArchetype>>> WarbandArchetypesIn,
    WarriorArchetype? ZombieArchetype, bool IsUndeadWarband, bool IsPossessedWarband)
{
    public static readonly InjuryCatalog Empty = new([], _ => Task.FromResult<IReadOnlyList<WarbandArchetype>>([]), null, false, false);
}

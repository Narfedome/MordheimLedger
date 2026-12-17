using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;

/// <summary>Catalogue lu à l'ouverture pour le groupe Blessures : les blessures (puces du brouillon), les types de bande
/// (cible d'une Rancune), le Zombie (captif tué par des Morts-Vivants) et les sorts réservés au type de la bande (Zombie
/// pour les Morts-Vivants, sacrifice pour le Culte des Possédés).</summary>
public sealed record InjuryCatalog(IReadOnlyList<Injury> Injuries, IReadOnlyList<WarbandArchetype> WarbandArchetypes,
    WarriorArchetype? ZombieArchetype, bool IsUndeadWarband, bool IsPossessedWarband)
{
    public static readonly InjuryCatalog Empty = new([], [], null, false, false);
}

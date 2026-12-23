using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;

/// <summary>Catalogue du groupe Exploration, lu à l'ouverture dans la langue courante : la table d'Exploration, les objets,
/// règles spéciales et types de guerriers de la bande que la table désigne par id officiel, le nom de chaque type de bande
/// (message ambre d'une branche réservée), l'id officiel de la bande jouée (vide pour une bande personnalisée) et le
/// catalogue d'équipement (lot d'un Franc-Tireur offert). Un type de guerrier d'une autre bande (Zombie offert à une bande
/// qui n'est pas Morts-Vivants) est cherché à la demande : FindWarriorArchetypeAsync reçoit son id officiel et la langue.</summary>
public sealed record ExplorationCatalog(
    IReadOnlyList<ExplorationResult> Results,
    IReadOnlyDictionary<string, EquipmentItem> EquipmentItemsByOfficialId,
    IReadOnlyDictionary<string, SpecialRule> SpecialRulesByOfficialId,
    IReadOnlyDictionary<string, WarriorArchetype> WarriorArchetypesByOfficialId,
    IReadOnlyDictionary<string, string> WarbandArchetypeNamesByOfficialId,
    string WarbandArchetypeOfficialId,
    IReadOnlyCollection<EquipmentItem> EquipmentCatalogue,
    Func<string, string, Task<WarriorArchetype?>> FindWarriorArchetypeAsync)
{
    public static readonly ExplorationCatalog Empty = new([], new Dictionary<string, EquipmentItem>(), new Dictionary<string, SpecialRule>(),
        new Dictionary<string, WarriorArchetype>(), new Dictionary<string, string>(), string.Empty, [],
        (_, _) => Task.FromResult<WarriorArchetype?>(null));
}

using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Catalogue du groupe Commerce, dans la langue courante : type de la bande jouée, équipement, personnages spéciaux
/// qu'elle ne peut pas rechercher de nouveau cette fois (délai après leur départ). Le reste se lit à la demande : les
/// objets de ses listes d'équipement à chaque ouverture du sélecteur d'objet rare, les sorts et les écoles de magie si un
/// Grimoire est acquis.</summary>
public sealed record TradingCatalog(int WarbandArchetypeId, IReadOnlyList<EquipmentItem> Equipment, IReadOnlyCollection<int> CooldownPersonaIds)
{
    public static readonly TradingCatalog Empty = new(0, [], []);

    public Func<Task<HashSet<int>>> GetEquipmentListItemIdsAsync { get; init; } = () => Task.FromResult(new HashSet<int>());

    public Func<Task<IReadOnlyList<Spell>>> GetSpellsAsync { get; init; } = () => Task.FromResult<IReadOnlyList<Spell>>([]);

    public Func<Task<IReadOnlyList<MagicSchool>>> GetMagicSchoolsAsync { get; init; } = () => Task.FromResult<IReadOnlyList<MagicSchool>>([]);
}

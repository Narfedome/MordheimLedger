using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Qui peut donner et recevoir à Réallouer : la réserve, un Héros ou un groupe d'Hommes de main de la bande
/// (<see cref="Row"/>) ou une recrue (<see cref="Recruit"/>). Reconstruit à chaque lecture : <see cref="IsSameCarrierAs"/> compare le porteur réel.</summary>
public sealed class ReallocationCarrier
{
    public string Name { get; }

    /// <summary>Le nom affiché, suivi de l'effectif d'un groupe : c'est le nombre d'exemplaires qu'il lui faut.</summary>
    public string Label { get; }

    public WarriorOutcomeRow? Row { get; }
    public WarriorNameSlot? Recruit { get; }
    public bool IsReserve => Row is null && Recruit is null;

    /// <summary>Groupe d'Hommes de main : la quantité d'une ligne vaut pour une figurine, chacune porte la même chose.</summary>
    public bool IsGroup => Row is { IsHero: false };

    /// <summary>Figurines à équiper : l'effectif d'un groupe à Terminer, renvois et recrues compris ; 1 pour les autres.</summary>
    public int Models { get; }

    public IReadOnlyList<ReallocatableItem> Items { get; }

    /// <summary>Objets portés hors de la liste d'équipement, objets divers compris pour un groupe : message ambre, jamais bloquant.</summary>
    public string? OutOfListWarning { get; set; }
    public bool HasOutOfListWarning => OutOfListWarning is not null;

    /// <summary>Un Grimoire vient d'arriver chez ce guerrier : il n'a plus d'effet (TomeOfMagicRules), message ambre.</summary>
    public bool HasSpentTomeWarning => !IsReserve && Items.Any(i => i.CarriedLine is not { Id: > 0 } && TomeOfMagicRules.IsSpentTome(i.Item.OfficialId));

    private ReallocationCarrier(string name, WarriorOutcomeRow? row, WarriorNameSlot? recruit, Func<ReallocationCarrier, IEnumerable<ReallocatableItem>> items,
        int models = 1, string? label = null)
    {
        Name = name;
        Label = label ?? name;
        Models = models;
        Row = row;
        Recruit = recruit;
        Items = items(this).ToList();
    }

    public static ReallocationCarrier ForReserve(string name, IEnumerable<ReserveLine> lines) =>
        new(name, null, null, carrier => lines.Select(l => new ReallocatableItem(carrier, l)));

    public static ReallocationCarrier ForHero(WarriorOutcomeRow row, Func<ReallocationCarrier, IEnumerable<ReallocatableItem>> items) =>
        new(row.Name, row, null, items);

    public static ReallocationCarrier ForGroup(WarriorOutcomeRow row, int models, string label, Func<ReallocationCarrier, IEnumerable<ReallocatableItem>> items) =>
        new(row.Name, row, null, items, models, label);

    public static ReallocationCarrier ForRecruit(WarriorNameSlot recruit) =>
        new(string.IsNullOrWhiteSpace(recruit.Name) ? recruit.ArchetypeLabel : recruit.Name, null, recruit,
            carrier => recruit.Equipment.Select(p => new ReallocatableItem(carrier, p)));

    public bool IsSameCarrierAs(ReallocationCarrier other) => ReferenceEquals(Row, other.Row) && ReferenceEquals(Recruit, other.Recruit);
}

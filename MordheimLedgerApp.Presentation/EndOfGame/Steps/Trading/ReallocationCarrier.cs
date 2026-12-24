using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Qui peut donner et recevoir à Réallouer : la réserve, un Héros de la bande (<see cref="Hero"/>) ou une recrue
/// (<see cref="Recruit"/>). Reconstruit à chaque lecture : <see cref="IsSameCarrierAs"/> compare le porteur réel.</summary>
public sealed class ReallocationCarrier
{
    public string Name { get; }
    public WarriorOutcomeRow? Hero { get; }
    public WarriorNameSlot? Recruit { get; }
    public bool IsReserve => Hero is null && Recruit is null;

    public IReadOnlyList<ReallocatableItem> Items { get; }

    /// <summary>Objets portés hors de la liste d'équipement : message ambre, jamais bloquant.</summary>
    public string? OutOfListWarning { get; set; }
    public bool HasOutOfListWarning => OutOfListWarning is not null;

    /// <summary>Un Grimoire vient d'arriver chez ce guerrier : il n'a plus d'effet (TomeOfMagicRules), message ambre.</summary>
    public bool HasSpentTomeWarning => !IsReserve && Items.Any(i => i.HeroLine is not { Id: > 0 } && TomeOfMagicRules.IsSpentTome(i.Item.OfficialId));

    private ReallocationCarrier(string name, WarriorOutcomeRow? hero, WarriorNameSlot? recruit, Func<ReallocationCarrier, IEnumerable<ReallocatableItem>> items)
    {
        Name = name;
        Hero = hero;
        Recruit = recruit;
        Items = items(this).ToList();
    }

    public static ReallocationCarrier ForReserve(string name, IEnumerable<ReserveLine> lines) =>
        new(name, null, null, carrier => lines.Select(l => new ReallocatableItem(carrier, l)));

    public static ReallocationCarrier ForHero(WarriorOutcomeRow row, Func<ReallocationCarrier, IEnumerable<ReallocatableItem>> items) =>
        new(row.Name, row, null, items);

    public static ReallocationCarrier ForRecruit(WarriorNameSlot recruit) =>
        new(string.IsNullOrWhiteSpace(recruit.Name) ? recruit.ArchetypeLabel : recruit.Name, null, recruit,
            carrier => recruit.Equipment.Select(p => new ReallocatableItem(carrier, p)));

    public bool IsSameCarrierAs(ReallocationCarrier other) => ReferenceEquals(Hero, other.Hero) && ReferenceEquals(Recruit, other.Recruit);
}

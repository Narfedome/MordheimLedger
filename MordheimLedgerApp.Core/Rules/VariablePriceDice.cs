namespace MordheimLedgerApp.Core.Rules;

/// <summary>Dés du supplément d'un prix variable, retrouvés depuis son maximum (EquipmentItem.CostRandomMax, seule valeur gardée) :
/// jusqu'à 24, autant de D6 (« 20 + 4D6 ») ; au-delà, un D6 multiplié (« 100 + D6x10 », « 200 + D6x25 »). Un autre maximum, saisi
/// dans le Codex, se tire uniformément de 1 à ce maximum.</summary>
public sealed record VariablePriceDice(int Count, int Sides, int Multiplier)
{
    public static VariablePriceDice Of(int costRandomMax) => costRandomMax switch
    {
        > 0 and <= 24 when costRandomMax % 6 == 0 => new(costRandomMax / 6, 6, 1),
        > 24 when costRandomMax % 6 == 0 => new(1, 6, costRandomMax / 6),
        _ => new(1, Math.Max(1, costRandomMax), 1),
    };

    public int Roll(Random random) => Enumerable.Range(0, Count).Sum(_ => random.Next(1, Sides + 1)) * Multiplier;

    /// <summary>« 4D6 », « 1D6x10 ».</summary>
    public override string ToString() => Multiplier == 1 ? $"{Count}D{Sides}" : $"{Count}D{Sides}x{Multiplier}";
}

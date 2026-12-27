using System.Globalization;
using System.Text.RegularExpressions;

namespace MordheimLedgerApp.Core.Rules;

/// <summary>
/// Rolls the small dice-formula language used throughout the Exploration chart's ExplorationOutcome
/// fields (GoldFormula/ItemQuantityFormula/RecruitQuantityFormula) - "D6", "2D6", "D3", "D6+1",
/// "D6x10", "2D6x5", or a flat integer like "100". Grammar: optional dice count (default 1), "D",
/// side count, optional "x" (multiply the dice sum) or "+" (add a flat bonus) suffix - never both,
/// the rulebook's formulas only ever use one. A flat integer with no "D" is a fixed amount, not a
/// roll (e.g. Fighting Arena's "100 gc"). A formula can come from a file or QR code sent by someone
/// else, so every number is bounded: out of bounds is refused exactly like an unreadable formula.
/// </summary>
public static partial class DiceFormula
{
    /// <summary>Far above anything in the rulebook (5D6x5, D6x15, 100 gc), low enough that the largest
    /// accepted formula rolls instantly and its total fits in an int.</summary>
    internal const int MaxDice = 100;
    internal const int MaxSides = 100;
    internal const int MaxNumber = 10_000;

    /// <summary>DiceCount 0 = flat integer, held by Bonus.</summary>
    private readonly record struct Parsed(int DiceCount, int Sides, int Factor, int Bonus)
    {
        public long Total(long diceSum) => diceSum * Factor + Bonus;
    }

    [GeneratedRegex("^(?:([0-9]*)D([0-9]+)(?:([x+])([0-9]+))?|([0-9]+))$")]
    private static partial Regex Pattern();

    public static int Roll(string formula) => TryRoll(formula) ?? throw Invalid(formula);

    /// <summary>Like Roll, but null for a formula that is unreadable or out of bounds - what the screens
    /// call, so the player just types the result instead of the app crashing.</summary>
    public static int? TryRoll(string? formula)
    {
        if (Parse(formula) is not { } parsed) return null;

        var sum = 0;
        for (var i = 0; i < parsed.DiceCount; i++)
            sum += Random.Shared.Next(1, parsed.Sides + 1);
        return (int)parsed.Total(sum);
    }

    /// <summary>Applies a formula's post-processing (the "x"/"+" suffix) to an ALREADY-KNOWN sum of dice
    /// values instead of rolling fresh ones - e.g. Merchant's House (Maison du Marchand): the player
    /// already typed both dice of "2D6x5" to check for a double (see ExplorationResult.
    /// RequiresDoubleRoll), so asking for a second, redundant roll to also determine the gold amount
    /// would contradict the rulebook - one 2D6 roll serves both purposes. diceValues should match the
    /// formula's own dice count, but nothing here enforces it (the caller already knows how many dice
    /// this formula expects).</summary>
    public static int Apply(string formula, IReadOnlyList<int> diceValues) =>
        TryApply(formula, diceValues) ?? throw Invalid(formula);

    /// <summary>Like Apply, but null for a refused formula (see TryRoll) or typed dice so large that the
    /// total no longer fits in an int.</summary>
    public static int? TryApply(string? formula, IReadOnlyList<int> diceValues)
    {
        if (Parse(formula) is not { } parsed) return null;

        var total = parsed.Total(parsed.DiceCount == 0 ? 0 : diceValues.Sum(v => (long)v));
        return total is >= int.MinValue and <= int.MaxValue ? (int)total : null;
    }

    private static Parsed? Parse(string? formula)
    {
        var match = Pattern().Match(formula?.Trim() ?? string.Empty);
        if (!match.Success) return null;

        if (match.Groups[5].Success)
            return Number(match.Groups[5], 0, MaxNumber) is { } flat ? new Parsed(0, 0, 1, flat) : null;

        var diceCount = match.Groups[1].Length > 0 ? Number(match.Groups[1], 1, MaxDice) : 1;
        var operand = match.Groups[3].Success ? Number(match.Groups[4], 0, MaxNumber) : 0;
        if (diceCount is not { } count || Number(match.Groups[2], 1, MaxSides) is not { } sides || operand is not { } value)
            return null;
        return match.Groups[3].Value == "x" ? new Parsed(count, sides, value, 0) : new Parsed(count, sides, 1, value);
    }

    private static int? Number(Group group, int min, int max) =>
        int.TryParse(group.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max
            ? value
            : null;

    private static FormatException Invalid(string formula) => new($"Invalid dice formula: '{formula}'");
}

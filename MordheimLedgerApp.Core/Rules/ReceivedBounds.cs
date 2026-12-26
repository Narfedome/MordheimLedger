namespace MordheimLedgerApp.Core.Rules;

/// <summary>Bornes des nombres du catalogue (celles de DiceFormula et d'EffectValues), qui peuvent venir d'un fichier ou d'un QR code reçu : très au-delà du livre
/// (2D6, +2), assez basses pour qu'un jet reste instantané et qu'une somme tienne dans un int. Hors bornes, la valeur est
/// ignorée comme une valeur illisible.</summary>
internal static class ReceivedBounds
{
    public static bool IsDiceCount(int count) => count is > 0 and <= DiceFormula.MaxDice;

    public static bool IsDieSides(int sides) => sides is > 0 and <= DiceFormula.MaxSides;

    /// <summary>Le bonus, ou 0 s'il est absent ou aberrant.</summary>
    public static int Amount(int? value) => value is >= -EffectValues.MaxAmount and <= EffectValues.MaxAmount ? value.Value : 0;
}

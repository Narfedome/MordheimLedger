namespace MordheimLedgerApp.Presentation.EndOfGame.Save;

/// <summary>Écarts entre le brouillon final et la bande relue en base après Terminer : le garde-fou qui fait échouer un
/// test dès que la projection et l'écriture divergent. Compare la trésorerie, la pierre magique, et la réserve par objet,
/// matériau et valeur trouvée (l'écriture fusionne les lignes identiques, les identifiants changent).</summary>
public static class WarbandDraftComparison
{
    public static IReadOnlyList<string> Differences(WarbandDraft final, WarbandSnapshot saved)
    {
        var differences = new List<string>();
        if (final.Treasury != saved.Treasury)
            differences.Add($"Trésorerie : {final.Treasury} dans le brouillon, {saved.Treasury} en base.");
        if (final.Wyrdstone != saved.Wyrdstone)
            differences.Add($"Pierre magique : {final.Wyrdstone} dans le brouillon, {saved.Wyrdstone} en base.");

        var expected = Quantities(final.Reserve.Lines);
        var actual = Quantities(saved.Reserve);
        differences.AddRange(expected.Keys.Union(actual.Keys)
            .Select(key => (key, Expected: expected.GetValueOrDefault(key).Quantity, Actual: actual.GetValueOrDefault(key).Quantity,
                Name: expected.GetValueOrDefault(key).Name ?? actual.GetValueOrDefault(key).Name))
            .Where(d => d.Expected != d.Actual)
            .Select(d => $"Réserve, {d.Name} : {d.Expected} dans le brouillon, {d.Actual} en base."));
        return differences;
    }

    private static Dictionary<(int ItemId, int? MaterialRuleId, int? FoundValueOverride), (string Name, int Quantity)> Quantities(
        IEnumerable<ReserveLine> lines) =>
        lines.GroupBy(l => (l.Item.Id, l.MaterialRule?.Id, l.FoundValueOverride))
            .ToDictionary(g => g.Key, g => (NameOf(g.First()), g.Sum(l => l.Quantity)));

    private static string NameOf(ReserveLine line) =>
        line.FoundValueOverride is { } value ? $"{line.NameDisplay}, valeur {value}" : line.NameDisplay;
}

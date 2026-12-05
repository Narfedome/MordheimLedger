namespace MordheimLedgerApp.Presentation.EndOfGame.Save;

/// <summary>Écarts entre le brouillon final et la bande relue en base après Terminer : le garde-fou qui fait échouer un
/// test dès que la projection et l'écriture divergent. Compare la réserve par objet et matériau (l'écriture fusionne
/// les lignes identiques, les identifiants changent).</summary>
public static class WarbandDraftComparison
{
    public static IReadOnlyList<string> Differences(WarbandDraft final, WarbandSnapshot saved)
    {
        var expected = Quantities(final.Reserve.Lines);
        var actual = Quantities(saved.Reserve);
        return expected.Keys.Union(actual.Keys)
            .Select(key => (key, Expected: expected.GetValueOrDefault(key).Quantity, Actual: actual.GetValueOrDefault(key).Quantity,
                Name: expected.GetValueOrDefault(key).Name ?? actual.GetValueOrDefault(key).Name))
            .Where(d => d.Expected != d.Actual)
            .Select(d => $"Réserve, {d.Name} : {d.Expected} dans le brouillon, {d.Actual} en base.")
            .ToList();
    }

    private static Dictionary<(int ItemId, int? MaterialRuleId), (string Name, int Quantity)> Quantities(IEnumerable<ReserveLine> lines) =>
        lines.GroupBy(l => (l.Item.Id, l.MaterialRule?.Id))
            .ToDictionary(g => g.Key, g => (g.First().NameDisplay, g.Sum(l => l.Quantity)));
}

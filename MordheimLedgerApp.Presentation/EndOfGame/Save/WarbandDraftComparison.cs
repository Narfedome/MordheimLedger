namespace MordheimLedgerApp.Presentation.EndOfGame.Save;

/// <summary>Écarts entre le brouillon final et la bande relue en base après Terminer : le garde-fou qui fait échouer un
/// test dès que la projection et l'écriture divergent. Compare la trésorerie, la pierre magique, la réserve par objet,
/// matériau et valeur trouvée (l'écriture fusionne les lignes identiques, les identifiants changent), et chaque guerrier
/// par son id (un guerrier créé pendant la Fin de partie, par son type et son nom) : statut, XP, effectif, chef, valeur, profil, blessures, compétences et sorts (comme
/// ensembles), réduction de difficulté de chaque sort, équipement porté par objet et matériau.</summary>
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

        var savedWarriors = saved.Warriors.ToDictionary(w => w.WarriorId);
        foreach (var warrior in final.Warriors.Where(w => w.WarriorId >= 0))
        {
            if (!savedWarriors.Remove(warrior.WarriorId, out var inBase))
                differences.Add($"Guerrier {warrior.WarriorId} : dans le brouillon, absent en base.");
            else
                differences.AddRange(WarriorDifferences(warrior, inBase).Select(d => $"Guerrier {warrior.WarriorId}, {d}"));
        }

        // Promus, recrues, guerriers gagnés à l'Exploration et captifs devenus Zombies, mercenaires engagés : créés en base à l'enregistrement, ils n'ont
        // dans le brouillon qu'un id provisoire négatif. Appariés aux guerriers que la base a en plus par type et nom
        // (CreationKey), quel que soit l'ordre des promotions ; deux guerriers de même type et même nom, dans l'ordre de création (CreatedWarriorDraftIds).
        var created = savedWarriors.Values.OrderBy(w => w.WarriorId).GroupBy(w => w.CreationKey)
            .ToDictionary(g => g.Key, g => new Queue<WarriorDraft>(g));
        foreach (var promoted in final.Warriors.Where(w => w.WarriorId < 0).OrderByDescending(w => w.WarriorId))
        {
            if (!created.TryGetValue(promoted.CreationKey, out var candidates) || !candidates.TryDequeue(out var inBase))
                differences.Add($"Guerrier {promoted.WarriorId} : dans le brouillon, absent en base.");
            else
                differences.AddRange(WarriorDifferences(promoted, inBase)
                    .Select(d => $"Guerrier {promoted.WarriorId} (créé {inBase.WarriorId}), {d}"));
        }
        differences.AddRange(created.Values.SelectMany(q => q).OrderBy(w => w.WarriorId)
            .Select(w => $"Guerrier {w.WarriorId} : en base, absent du brouillon."));
        return differences;
    }

    private static IEnumerable<string> WarriorDifferences(WarriorDraft draft, WarriorDraft inBase)
    {
        if (draft.Status != inBase.Status) yield return $"statut : {draft.Status} dans le brouillon, {inBase.Status} en base.";
        if (draft.Experience != inBase.Experience) yield return $"XP : {draft.Experience} dans le brouillon, {inBase.Experience} en base.";
        if (draft.HeadCount != inBase.HeadCount) yield return $"effectif : {draft.HeadCount} dans le brouillon, {inBase.HeadCount} en base.";
        if (draft.IsLeader != inBase.IsLeader) yield return $"chef : {YesNo(draft.IsLeader)} dans le brouillon, {YesNo(inBase.IsLeader)} en base.";
        if (draft.RatingTraits != inBase.RatingTraits)
            yield return $"valeur : {draft.RatingTraits} dans le brouillon, {inBase.RatingTraits} en base.";
        if (draft.Profile != inBase.Profile) yield return $"profil : {draft.Profile} dans le brouillon, {inBase.Profile} en base.";
        foreach (var difference in SetDifferences("blessures", draft.InjuryIds, inBase.InjuryIds)) yield return difference;
        foreach (var difference in SetDifferences("compétences", draft.SkillIds, inBase.SkillIds)) yield return difference;
        foreach (var difference in SetDifferences("sorts", draft.SpellIds, inBase.SpellIds)) yield return difference;
        foreach (var spellId in draft.SpellDifficultyReductions.Keys.Union(inBase.SpellDifficultyReductions.Keys)
                     .Where(id => draft.SpellDifficultyReductions.GetValueOrDefault(id) != inBase.SpellDifficultyReductions.GetValueOrDefault(id)))
            yield return $"sort {spellId}, réduction de difficulté : {draft.SpellDifficultyReductions.GetValueOrDefault(spellId)} dans le "
                + $"brouillon, {inBase.SpellDifficultyReductions.GetValueOrDefault(spellId)} en base.";

        var expected = EquipmentQuantities(draft);
        var actual = EquipmentQuantities(inBase);
        foreach (var key in expected.Keys.Union(actual.Keys).Where(k => expected.GetValueOrDefault(k) != actual.GetValueOrDefault(k)))
        {
            var item = key.MaterialId is { } material ? $"{key.ItemId} ({material})" : $"{key.ItemId}";
            yield return $"équipement {item} : {expected.GetValueOrDefault(key)} dans le brouillon, {actual.GetValueOrDefault(key)} en base.";
        }
    }

    private static string YesNo(bool value) => value ? "oui" : "non";

    private static IEnumerable<string> SetDifferences(string label, IEnumerable<int> draft, IEnumerable<int> inBase)
    {
        var extra = draft.Except(inBase).ToList();
        var missing = inBase.Except(draft).ToList();
        if (extra.Count > 0) yield return $"{label} : {string.Join(", ", extra)} en plus dans le brouillon.";
        if (missing.Count > 0) yield return $"{label} : {string.Join(", ", missing)} en plus en base.";
    }

    private static Dictionary<(int ItemId, int? MaterialId), int> EquipmentQuantities(WarriorDraft warrior) =>
        warrior.Equipment.GroupBy(e => (e.ItemId, e.MaterialId)).ToDictionary(g => g.Key, g => g.Sum(e => e.Quantity));

    private static Dictionary<(int ItemId, int? MaterialRuleId, int? FoundValueOverride), (string Name, int Quantity)> Quantities(
        IEnumerable<ReserveLine> lines) =>
        lines.GroupBy(l => (l.Item.Id, l.MaterialRule?.Id, l.FoundValueOverride))
            .ToDictionary(g => g.Key, g => (NameOf(g.First()), g.Sum(l => l.Quantity)));

    private static string NameOf(ReserveLine line) =>
        line.FoundValueOverride is { } value ? $"{line.NameDisplay}, valeur {value}" : line.NameDisplay;
}

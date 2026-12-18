using System.Globalization;

namespace MordheimLedgerApp.Core.Data;

/// <summary>Lignes groupées d'une jointure du catalogue (OwnedJoin.GroupColumn, ex. lots au choix d'un Franc-Tireur) : leur
/// forme écrite « référence@k » (empreinte de la synchro, CatalogEntry.Joins du format d'échange) et leur affichage
/// (« Versions à départager », différences d'import).</summary>
internal static class JoinGroups
{
    /// <summary>« référence@k » pour une ligne du groupe k, la référence seule hors groupe. Une référence (OfficialId, GUID,
    /// « #id ») ne contient jamais « @ ».</summary>
    public static string Value(string reference, int? group) =>
        group is { } g ? $"{reference}@{g.ToString(CultureInfo.InvariantCulture)}" : reference;

    /// <summary>Inverse de Value. Null si ce qui suit le dernier « @ » n'est pas un groupe lisible.</summary>
    public static (string Reference, int? Group)? Parse(string value)
    {
        var at = value.LastIndexOf('@');
        if (at < 0) return (value, null);
        return int.TryParse(value.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var group)
            ? (value[..at], group)
            : null;
    }

    /// <summary>Noms hors groupe, triés, puis chaque groupe entre crochets (noms triés), dans l'ordre des groupes :
    /// « Armure légère, [Gourdin, Gourdin], [Arme à deux mains] ».</summary>
    public static string Display(IEnumerable<(string Name, int? Group)> links)
    {
        var list = links.ToList();
        static string Names(IEnumerable<(string Name, int? Group)> part) =>
            string.Join(", ", part.Select(l => l.Name).Order(StringComparer.CurrentCulture));
        var ungrouped = list.Where(l => l.Group is null).ToList();
        var groups = list.Where(l => l.Group is not null).GroupBy(l => l.Group!.Value).OrderBy(g => g.Key).Select(g => $"[{Names(g)}]");
        return string.Join(", ", (ungrouped.Count > 0 ? [Names(ungrouped)] : Array.Empty<string>()).Concat(groups));
    }
}

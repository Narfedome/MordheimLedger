namespace MordheimLedgerApp.Core.Rules;

/// <summary>Assemblage d'une entrée d'Historique à partir de ses phrases. Certaines phrases se terminent par une
/// valeur insérée (« Hans a progressé : CT +1 ») qui n'a pas de point : jointes telles quelles, elles se
/// collaient à la phrase suivante (recette du 2026-11-11).</summary>
public static class HistoryText
{
    private static readonly char[] SentenceEnds = ['.', '!', '?', '…', '»', ')'];

    /// <summary>Phrases non vides, chacune terminée par une ponctuation (un point ajouté si besoin), séparées
    /// par une espace.</summary>
    public static string Join(IEnumerable<string> sentences) =>
        string.Join(" ", sentences
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .Select(s => SentenceEnds.Contains(s[^1]) ? s : s + "."));

    /// <summary>Titre d'un résultat de table pour une liste (récap de Fin de partie) : la partie avant « : » (« Blessure
    /// à la jambe : Mouvement -1… » → « Blessure à la jambe »), sinon la première phrase sans son point (« Mort. Le guerrier
    /// est perdu… » → « Mort », « Rétablissement complet. » → « Rétablissement complet »).</summary>
    public static string Title(string result)
    {
        var text = result.Trim();
        var colon = text.IndexOf(" :", StringComparison.Ordinal) is var c and >= 0 ? c : text.IndexOf(':');
        if (colon > 0) return text[..colon].Trim();
        var sentenceEnd = text.IndexOf(". ", StringComparison.Ordinal);
        if (sentenceEnd > 0) text = text[..sentenceEnd];
        return text.TrimEnd('.', ' ');
    }
}

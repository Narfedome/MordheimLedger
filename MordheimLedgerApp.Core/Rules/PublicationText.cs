using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Core.Rules;

/// <summary>Ligne « source » des récaps du Codex : publication et grade court, à la façon de mordheimer.net
/// (« Mutiny in Marienburg · 2a »). Les titres restent en anglais, comme le reste de la terminologie officielle.</summary>
public static class PublicationText
{
    /// <summary>Null quand l'entrée n'a pas de publication (entrée personnelle) : la ligne est alors masquée.</summary>
    public static string? Format(string? publication, PublicationGrade? grade)
    {
        if (string.IsNullOrWhiteSpace(publication)) return null;
        return grade is { } value ? $"{publication} · {ShortLabel(value)}" : publication;
    }

    /// <summary>Grade tel que mordheimer.net l'écrit : Core, 1a, 1b, 1c, 2a.</summary>
    public static string ShortLabel(PublicationGrade grade) => grade switch
    {
        PublicationGrade.Core => "Core",
        PublicationGrade.Grade1a => "1a",
        PublicationGrade.Grade1b => "1b",
        PublicationGrade.Grade1c => "1c",
        PublicationGrade.Grade2a => "2a",
        _ => throw new ArgumentOutOfRangeException(nameof(grade), grade, null),
    };
}

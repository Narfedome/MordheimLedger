using System.Globalization;

namespace MordheimLedgerApp.Presentation.Text;

/// <summary>Textes de l'appli dans la langue choisie (pas celle de l'appareil).</summary>
public interface ILocalizer
{
    /// <summary>Texte de la clé, ou la clé elle-même si elle n'existe pas.</summary>
    string this[string key] { get; }

    /// <summary>Culture de la langue choisie, pour formater dates et nombres comme les textes.</summary>
    CultureInfo Culture { get; }

    /// <summary>Code de la langue choisie (« fr », « en »).</summary>
    string Language { get; }
}

namespace MordheimLedgerApp.Core.Models.Library;

/// <summary>Entrée du Codex qui porte sa publication d'origine (ticket Support #4) : bandes, types de guerrier,
/// équipement, mutations, compétences, règles spéciales, écoles et sorts, Francs-Tireurs, Dramatis Personae,
/// blessures. Les races et profils raciaux, notions propres à l'appli, n'en ont pas.</summary>
public interface IPublished
{
    string? Publication { get; set; }
    PublicationGrade? Grade { get; set; }
}

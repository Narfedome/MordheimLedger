using System.Collections.ObjectModel;
using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Un Héros recruté pendant cette Fin de partie : un brouillon, créé en base à Terminer. Il se reconnaît à son
/// instance, la même pendant toute la Fin de partie.
/// Aucun membre ne porte le nom d'une [ObservableProperty] de WarriorNameSlot (Name, ArchetypeLabel) : le générateur XAML
/// lierait le champ de saisie à celui de l'interface, en lecture seule (voir ObservablePropertyNamesTests).</summary>
public interface IRecruitedHero
{
    /// <summary>Nom saisi, vide tant qu'il ne l'est pas.</summary>
    string RecruitName { get; }

    /// <summary>Nom de son type, numéroté si plusieurs recrues le partagent ; affiché tant qu'il n'a pas de nom.</summary>
    string RecruitTypeLabel { get; }

    WarriorArchetype Archetype { get; }

    /// <summary>Un choix par exemplaire.</summary>
    ObservableCollection<EquipmentPick> Equipment { get; }
}

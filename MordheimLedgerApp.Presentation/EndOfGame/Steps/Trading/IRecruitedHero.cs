using System.Collections.ObjectModel;
using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Un Héros recruté pendant cette Fin de partie : un brouillon, créé en base à Terminer. Il se reconnaît à son
/// instance, la même pendant toute la Fin de partie.</summary>
public interface IRecruitedHero
{
    string Name { get; }

    /// <summary>Nom de son type, numéroté si plusieurs recrues le partagent ; affiché tant qu'il n'a pas de nom.</summary>
    string ArchetypeLabel { get; }

    WarriorArchetype Archetype { get; }

    /// <summary>Un choix par exemplaire.</summary>
    ObservableCollection<EquipmentPick> Equipment { get; }
}

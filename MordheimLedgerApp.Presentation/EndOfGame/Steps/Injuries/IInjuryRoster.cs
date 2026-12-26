using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;

/// <summary>Ce que le groupe Blessures lit des guerriers et de l'Exploration : le chef survivant et les groupes d'Hommes de main pour les captifs, les Indisponibles
/// et les Héros du Puits et de la Fosse pour la maladie.</summary>
public interface IInjuryRoster
{
    /// <summary>Le chef de bande s'il a survécu à cette bataille (engagé ou non), null sinon.</summary>
    Warrior? SurvivingLeader { get; }

    /// <summary>Groupes d'Hommes de main de la bande encore en vie : un captif tué rejoint celui des Zombies.</summary>
    IEnumerable<Warrior> Henchmen { get; }

    /// <summary>Guerriers Indisponibles à l'ouverture : ils décomptent une partie.</summary>
    IReadOnlyList<Warrior> PreviouslySick { get; }

    /// <summary>Héros qui a raté le test du Puits (Exploration) : Indisponible pour la partie suivante.</summary>
    Warrior? WellSickHero { get; }

    /// <summary>Héros dévoré dans la Fosse (Exploration).</summary>
    Warrior? DevouredHero { get; }

    /// <summary>Compétences, objets et état du guerrier de cette ligne, dont dépend la relance de son jet.</summary>
    EffectSubject SubjectFor(WarriorOutcomeRow row);
}

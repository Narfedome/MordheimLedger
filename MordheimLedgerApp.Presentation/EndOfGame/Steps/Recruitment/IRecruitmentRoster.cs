using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

/// <summary>Ce que le groupe Recrutement lit des guerriers, de l'Exploration et des promotions.</summary>
public interface IRecruitmentRoster
{
    /// <summary>Tous les guerriers de la bande avant la bataille, malades compris.</summary>
    IReadOnlyList<Warrior> ActiveWarriors { get; }

    /// <summary>Figurines gagnées à l'Exploration et captifs devenus Zombies : elles prennent une place dans la bande.</summary>
    int JoinedHeadCount { get; }

    /// <summary>Celles de ce type de guerrier.</summary>
    int JoinedCountFor(int warriorArchetypeId);

    /// <summary>Nom du type d'un guerrier de <see cref="ActiveWarriors"/>.</summary>
    string RoleNameOf(Warrior warrior);

    /// <summary>Le chef, engagé ou non, s'il a survécu à la partie.</summary>
    Warrior? SurvivingLeader { get; }

    /// <summary>Le chef mort pendant cette partie : blessures, Fosse ou duel.</summary>
    Warrior? LeaderDeadThisGame { get; }

    /// <summary>Une ligne par Homme de main promu Héros pendant cette Fin de partie.</summary>
    IEnumerable<WarriorOutcomeRow> PromotedHeroRows { get; }

    /// <summary>Id provisoire du promu dans le brouillon : deux promus peuvent avoir le même type et le même nom.</summary>
    int PromotedDraftIdOf(WarriorOutcomeRow promotedRow);
}

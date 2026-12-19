using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;

/// <summary>Ce que le groupe Exploration lit de la page (provisoire, jusqu'à l'extraction du reste de l'assistant) : le
/// résultat de la partie, les Héros promus (groupe Progression), le chef, les sujets des effets et les Francs-Tireurs
/// (groupe Mercenaires).</summary>
public interface IExplorationRoster
{
    /// <summary>La bande a gagné la partie : un dé d'Exploration de plus.</summary>
    bool IsVictory { get; }

    /// <summary>Promotions acceptées dans cette Fin de partie : un dé d'Exploration par Héros promu.</summary>
    int PromotionCount { get; }

    /// <summary>Lignes des Héros promus déjà constitués, désignables quand un résultat vise « un de vos Héros ».</summary>
    IEnumerable<WarriorOutcomeRow> PromotedHeroRows { get; }

    /// <summary>Le chef s'il a survécu à la bataille, engagé ou non : il reçoit l'XP du Traînard.</summary>
    Warrior? SurvivingLeader { get; }

    /// <summary>Un guerrier tel que Core le voit pour ses effets (RuleEffectResolver).</summary>
    EffectSubject SubjectFor(WarriorOutcomeRow row);

    /// <summary>Francs-Tireurs que la bande peut engager (Une Faveur Rendue en exige un s'il y en a).</summary>
    IReadOnlyList<HiredSword> EligibleHiredSwords { get; }

    /// <summary>Franc-Tireur choisi, payant, à l'étape Francs-Tireurs : il n'est pas offert une seconde fois.</summary>
    HiredSword? HiredSwordChosenForHire { get; }

    /// <summary>Le Franc-Tireur offert a changé (null = aucun) : les Mercenaires ne le proposent plus à l'engagement.</summary>
    void FreeHiredSwordChanged(int? hiredSwordId);
}

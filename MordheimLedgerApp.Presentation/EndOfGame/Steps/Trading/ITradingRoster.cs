using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Ce que le groupe Commerce lit de la page (provisoire, jusqu'à l'extraction du reste de l'assistant).</summary>
public interface ITradingRoster
{
    /// <summary>Un Héros promu est déjà constitué : il a sa recherche d'objet rare.</summary>
    bool HasPromotedHeroes { get; }

    /// <summary>Guerriers encore vivants, malades compris : ceux qui peuvent lire un Grimoire.</summary>
    IReadOnlyList<TradingWarrior> LivingWarriors { get; }

    /// <summary>Héros recrutés pendant cette Fin de partie, dans l'ordre affiché.</summary>
    IReadOnlyList<WarriorNameSlot> RecruitedHeroes { get; }

    /// <summary>Équipement choisi pour les recrues, Héros puis groupes d'Hommes de main.</summary>
    IEnumerable<EquipmentPick> RecruitPurchases { get; }

    /// <summary>Prix actuel d'un équipement de recrue : 0 s'il est servi par la réserve.</summary>
    int RecruitPurchaseCost(EquipmentPick pick);

    /// <summary>Un guerrier tel que Core le voit pour ses effets (RuleEffectResolver).</summary>
    EffectSubject SubjectFor(WarriorOutcomeRow row);
}

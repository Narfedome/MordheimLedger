using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Ce que le groupe Commerce lit des guerriers et des promotions.</summary>
public interface ITradingRoster
{
    /// <summary>Un Héros promu est déjà constitué, et pas dévoré par la Fosse depuis : il a sa recherche d'objet rare.</summary>
    bool HasPromotedHeroes { get; }

    /// <summary>Guerriers encore vivants, malades compris : ceux qui peuvent lire un Grimoire.</summary>
    IReadOnlyList<TradingWarrior> LivingWarriors { get; }

    /// <summary>Un guerrier tel que Core le voit pour ses effets (RuleEffectResolver).</summary>
    EffectSubject SubjectFor(WarriorOutcomeRow row);
}

using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Ce que le groupe Commerce lit de la page (provisoire, jusqu'à l'extraction du reste de l'assistant).</summary>
public interface ITradingRoster
{
    /// <summary>Un Héros promu est déjà constitué : il a sa recherche d'objet rare.</summary>
    bool HasPromotedHeroes { get; }

    /// <summary>Guerriers encore vivants, malades compris : ceux qui peuvent lire un Grimoire.</summary>
    IReadOnlyList<TradingWarrior> LivingWarriors { get; }

    /// <summary>Un guerrier tel que Core le voit pour ses effets (RuleEffectResolver).</summary>
    EffectSubject SubjectFor(WarriorOutcomeRow row);
}

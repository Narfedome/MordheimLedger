using MordheimLedgerApp.Core.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Services Core qui écrivent la Fin de partie (chacun testé à part dans MordheimLedgerApp.Tests), regroupés en un
/// seul paramètre du ViewModel plutôt que dix. Transient comme le ViewModel : InjuryService garde un cache de blessures
/// le temps d'une Fin de partie.</summary>
public sealed record PostBattleServices(
    IInjuryService Injuries,
    IAdvancementService Advancement,
    IRosterChangeService Roster,
    IPostBattleSequenceService Sequence,
    IPostBattleTradingService Trading,
    IExplorationRewardService ExplorationRewards,
    ILeaderSuccessionService LeaderSuccession,
    ISingleUseService SingleUse,
    ISpellLearningService SpellLearning);

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Recap;

/// <summary>Groupes d'étapes dont le récapitulatif relit les décisions.</summary>
public sealed record RecapGroups(ResultStepsViewModel Result, InjuryStepsViewModel Injuries, AdvanceStepsViewModel Advances,
    ExplorationStepsViewModel Exploration, TradingStepsViewModel Trading, MercenaryStepsViewModel Mercenaries, RecruitmentStepsViewModel Recruitment);

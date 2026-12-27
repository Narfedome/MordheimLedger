using MordheimLedgerApp.Presentation.EndOfGame.Steps;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Groupes d'étapes d'une Fin de partie, tous sur la même session.</summary>
public sealed record EndOfGameGroups(ResultStepsViewModel Result, InjuryStepsViewModel Injuries, AdvanceStepsViewModel Advances,
    ExplorationStepsViewModel Exploration, TradingStepsViewModel Trading, MercenaryStepsViewModel Mercenaries, RecruitmentStepsViewModel Recruitment);

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Étapes de la Fin de partie, dans l'ordre où le wizard peut les proposer. Le convertisseur de vues de l'appli
/// choisit la vue d'une étape d'après cette valeur.</summary>
public enum StepKind { Result, ScenarioRewards, OutOfAction, Injury, PitFight, InjuryRecap, Captives, SingleUse, Experience, Advance, ExplorationRoll, ExplorationResult, WyrdstoneSale, AvailableVeterans, RareItems, RareItemPurchase, TomeOfMagic, HiredSwords, DramatisPersonae, PairEngagement, PairDuel, DismissWarriors, EquipmentTrading, LeaderSuccession, RecruitHeroesCount, RecruitHeroDetail, RecruitVeteranTopUp, RecruitHenchmenCount, RecruitHenchmenEquipment, RecruitHenchmenNames, EquipmentReallocation, Recap }

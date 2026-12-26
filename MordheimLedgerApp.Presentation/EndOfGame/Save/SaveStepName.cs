namespace MordheimLedgerApp.Presentation.EndOfGame.Save;

/// <summary>Nom d'une écriture de la Fin de partie à Terminer. L'ordre de déclaration est l'ordre d'exécution
/// (<see cref="EndOfGameSaveOrder.Names"/>) : déplacer une valeur déplace l'écriture.</summary>
public enum SaveStepName
{
    ScenarioRewards,
    ExplorationOutcome,
    WarriorOutcomes,
    CapturedEnemies,
    WyrdstoneSale,
    AvailableVeterans,
    RareItemSearch,
    TomeOfMagic,
    ClearDramatisPersonaCooldowns,
    WandererDepartures,
    DramatisPersonaUpkeep,
    PairEquipmentSeizure,
    PairDuel,
    HiredSwordUpkeep,
    Dismissals,
    EquipmentTrading,
    LeaderSuccession,
    Recruitment,
    HenchmanRecruitment,
    HaggleSavings,
    SicknessLifecycle,
    EquipmentReallocation,
    Reserve,
    RehiredLeader,
    SingleUse,
    EndGame,
    ArchiveWarband,
    History,
}

namespace MordheimLedgerApp.Presentation.EndOfGame.Save;

/// <summary>Ordre des écritures de la Fin de partie à Terminer. Des contraintes en dépendent : la maladie passe après les
/// issues des guerriers (qui resynchronisent leur statut), les délais des Dramatis Personae sont levés avant les départs
/// (qui en posent de nouveaux), les renvois après les morts de la partie.</summary>
public static class EndOfGameSaveOrder
{
    public static readonly IReadOnlyList<string> Names =
    [
        "ScenarioRewards", "ExplorationOutcome", "WarriorOutcomes", "CapturedEnemies", "WyrdstoneSale", "AvailableVeterans",
        "RareItemSearch", "TomeOfMagic", "ClearDramatisPersonaCooldowns", "WandererDepartures", "DramatisPersonaUpkeep",
        "PairEquipmentSeizure", "PairDuel", "HiredSwordUpkeep", "Dismissals", "EquipmentTrading", "LeaderSuccession",
        "Recruitment", "HenchmanRecruitment", "HaggleSavings", "SicknessLifecycle", "EquipmentReallocation", "Reserve",
        "RehiredLeader", "SingleUse", "EndGame", "ArchiveWarband", "History",
    ];
}

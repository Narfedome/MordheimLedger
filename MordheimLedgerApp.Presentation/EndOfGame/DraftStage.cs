namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Stade de la Fin de partie auquel une étape lit le brouillon (<see cref="EndOfGameSession.Draft"/>), dans
/// l'ordre du livre : un contributeur s'applique à son stade et à tous ceux qui suivent.</summary>
public enum DraftStage { Opening, AfterInjuries, AfterExperience, AfterExploration, BeforeSales, AfterSales, AfterRecruitment, Final }

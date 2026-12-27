namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;

/// <summary>Une ligne de l'étape "Bilan des blessures" - un guerrier mis hors de combat, ce qu'il lui
/// arrive (IsLoss : mort, figurines perdues, équipement perdu - affiché en rouge).</summary>
public sealed record InjuryRecapLine(string Name, string Text, bool IsLoss);

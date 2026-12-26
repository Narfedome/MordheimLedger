namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

/// <summary>Un équipement du groupe pour toutes ses nouvelles recrues : quantité voulue, part servie par la réserve (gratuite)
/// et coût du reste.</summary>
public sealed record HenchmanEquipmentCostLine(string Name, int Quantity, int Cost, int StashUsed);

/// <summary>Coût d'un <see cref="ExistingHenchmanTopUp"/> : recrutement, équipement et surtaxe d'expérience (livre des règles,
/// « 2 gold crowns… for each extra Experience point »).</summary>
public sealed record HenchmanTopUpCostBreakdown(int RecruitmentCost, IReadOnlyList<HenchmanEquipmentCostLine> EquipmentLines, int SurchargeCost, int StashItemsUsed)
{
    public int Total => RecruitmentCost + EquipmentLines.Sum(l => l.Cost) + SurchargeCost;
    public bool HasStashSavings => StashItemsUsed > 0;
}

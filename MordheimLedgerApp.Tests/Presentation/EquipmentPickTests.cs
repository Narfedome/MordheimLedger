using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Tests.Presentation;

public class EquipmentPickTests
{
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée", Cost = 10 };
    private static readonly SpecialRule Gromril = new() { Id = 50, Name = "Gromril", CostMultiplier = 3, Abbreviation = "G" };
    private static readonly SpecialRule Blessed = new() { Id = 60, Name = "Arme bénie", Abbreviation = "B" };

    [Fact]
    public void Name_SuffixesMaterialAndBlessingAbbreviations()
    {
        Assert.Equal("Épée", new EquipmentPick(Sword, null).Name);
        Assert.Equal("Épée (G)", new EquipmentPick(Sword, Gromril).Name);
        Assert.Equal("Épée (G, B)", new EquipmentPick(Sword, Gromril) { BlessingRule = Blessed }.Name);
    }

    [Fact]
    public void Name_IgnoresRulesWithoutAbbreviation()
    {
        var noAbbreviation = new SpecialRule { Id = 70, Name = "Sans abréviation", Abbreviation = "" };

        Assert.Equal("Épée", new EquipmentPick(Sword, noAbbreviation).Name);
    }

    [Fact]
    public void Cost_AppliesMaterialMultiplier()
    {
        Assert.Equal(10, new EquipmentPick(Sword, null).Cost);
        Assert.Equal(30, new EquipmentPick(Sword, Gromril).Cost);
    }

    [Fact]
    public void Cost_IsZeroForEachReasonToBeFree()
    {
        Assert.Equal(0, new EquipmentPick(Sword, Gromril) { IsFree = true }.Cost);
        Assert.Equal(0, new EquipmentPick(Sword, Gromril) { FromReserve = true }.Cost);
        Assert.Equal(0, new EquipmentPick(Sword, Gromril) { IsReallocated = true }.Cost);
    }
}

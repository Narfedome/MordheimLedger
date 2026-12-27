using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Équipement des recrues : pris dans la réserve tant qu'elle le couvre, payé sinon.</summary>
public class RecruitPicksTests
{
    private static readonly EquipmentItem Sword = new() { Id = 2, Name = "Épée", Cost = 10 };
    private static readonly SpecialRule Gromril = new() { Id = 50, Name = "Gromril", CostMultiplier = 4 };

    private static EquipmentPick FromReserve(SpecialRule? material = null) => new(Sword, material) { FromReserve = true };

    private static ReserveCollection Reserve(int swords, int gromrilSwords = 0)
    {
        var reserve = new ReserveCollection();
        reserve.Add(Sword, null, swords, ReserveLineOrigin.PreExisting, sourceId: 1);
        reserve.Add(Sword, Gromril, gromrilSwords, ReserveLineOrigin.PreExisting, sourceId: 2);
        return reserve;
    }

    /// <summary>L'épée de la réserve est vendue après avoir été donnée à la recrue : elle redevient un achat, au prix du matériau.</summary>
    [Fact]
    public void RecruitPickFromReserve_NoLongerCovered_BecomesPaid()
    {
        var plain = FromReserve();
        var gromril = FromReserve(Gromril);

        var covered = RecruitPicks.TakeFromReserve(Reserve(1, 1), [(plain, 1), (gromril, 1)]);
        Assert.Equal((0, 0), (RecruitPicks.Cost(plain, covered), RecruitPicks.Cost(gromril, covered)));

        var uncovered = RecruitPicks.TakeFromReserve(Reserve(0), [(plain, 1), (gromril, 1)]);
        Assert.Equal((10, 40), (RecruitPicks.Cost(plain, uncovered), RecruitPicks.Cost(gromril, uncovered)));
    }

    /// <summary>Un groupe se sert pour chacune de ses figurines ou pas du tout ; ce qu'il laisse reste au suivant.</summary>
    [Fact]
    public void TakeFromReserve_WholeGroupOrNothing()
    {
        var group = FromReserve();
        var hero = FromReserve();
        var last = FromReserve();
        var reserve = Reserve(3);

        var served = RecruitPicks.TakeFromReserve(reserve, [(group, 4), (hero, 3), (last, 1)]);

        Assert.Equal([hero], served);
        Assert.Empty(reserve.Lines);
    }

    /// <summary>Un achat ne touche pas à la réserve ; il garde son prix, nul pour la dague gratuite et l'objet réalloué.</summary>
    [Fact]
    public void Purchase_LeavesTheReserve()
    {
        var bought = new EquipmentPick(Sword, null);
        var reserve = Reserve(1);

        var served = RecruitPicks.TakeFromReserve(reserve, [(bought, 1)]);

        Assert.Empty(served);
        Assert.Equal(1, reserve.TotalQuantity(2, null));
        Assert.Equal(10, RecruitPicks.Cost(bought, served));
        Assert.Equal(0, RecruitPicks.Cost(new EquipmentPick(Sword, null) { IsFree = true }, served));
        Assert.Equal(0, RecruitPicks.Cost(new EquipmentPick(Sword, null) { IsReallocated = true }, served));
    }
}

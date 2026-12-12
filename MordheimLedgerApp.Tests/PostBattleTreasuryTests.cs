using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Tests;

/// <summary>Solde d'or unique de la Fin de partie (Core.Rules.PostBattleTreasury) - sorti du wizard par le plan Clean Code.</summary>
public class PostBattleTreasuryTests
{
    [Fact]
    public void Spending_IsSubtracted_AndIncomeAdded_WhateverTheStep()
    {
        var input = new PostBattleTreasuryInput
        {
            TreasuryWithGains = 300,
            EquippedHenchmenCost = 10,
            RareItemsCost = 20,
            NewHiredSwordHireCost = 30,
            HeroRecruitsCost = 40,
            HeroEquipmentCost = 5,
            HenchmanRecruitmentCost = 15,
            ReservePurchasesCost = 25,
            SalesIncome = 12,
            HaggleSavings = 3,
        };

        Assert.Equal(300 - 10 - 20 - 30 - 40 - 5 - 15 - 25 + 12 + 3, PostBattleTreasury.BeforeFistfulOfCrowns(input));
    }

    [Fact]
    public void Upkeep_CountsOnlyWhatIsPaidInGold()
    {
        var input = new PostBattleTreasuryInput
        {
            TreasuryWithGains = 100,
            HiredSwordUpkeep = [new UpkeepLine(15, WillPay: true), new UpkeepLine(20, WillPay: false)],
            DramatisPersonaUpkeep = [new UpkeepLine(30, WillPay: true), new UpkeepLine(2, WillPay: true, IsWyrdstone: true)],
        };

        Assert.Equal(100 - 15 - 30, PostBattleTreasury.Remaining(input));
    }

    [Fact]
    public void FistfulOfCrowns_ComesOutOfTheRemainingBalanceOnly()
    {
        var input = new PostBattleTreasuryInput { TreasuryWithGains = 50, FistfulOfCrownsPaid = 60 };

        Assert.Equal(50, PostBattleTreasury.BeforeFistfulOfCrowns(input));
        Assert.Equal(-10, PostBattleTreasury.Remaining(input));
        Assert.True(PostBattleTreasury.IsBlocked(input));
        Assert.False(PostBattleTreasury.IsBlocked(input with { FistfulOfCrownsPaid = 50 }));
    }
}

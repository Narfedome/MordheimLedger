using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Lignes affichées par les étapes Renvoyer, Nouveau chef et Recrutement des vétérans.</summary>
[Collection(AppTextCollection.Name)]
public class RecruitmentRowsTests
{
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée" };

    private static LeaderCandidateRow Candidate(bool isPromotedThisGame = false, bool isDesignatedSuccessor = false) =>
        new(new Warrior { Name = "Karl" }, "Champion", isPromotedThisGame, isDesignatedSuccessor, AppText.Instance)
        {
            Leadership = 8,
        };

    private static ExistingHenchmanTopUp TopUp(int? maxCount)
    {
        var loc = AppText.Instance;
        var group = new WarriorOutcomeRow(loc, new Warrior { Name = "Les Lances", HeadCount = 2 }, "Lancier", gainsExperience: true);
        return new ExistingHenchmanTopUp(group, new WarriorRecruitRow(new WarriorArchetype { Name = "Lancier", MaxCount = maxCount }, loc), loc);
    }

    [Fact]
    public void LeaderCandidate_ShowsLeadershipAndExperience()
    {
        var karl = Candidate();
        var log = new PropertyChangedLog(karl);

        karl.Experience = 12;

        Assert.Equal("Cd 8", karl.LeadershipText);
        Assert.Equal("12 XP", karl.ExperienceText);
        Assert.True(log.Raised(nameof(LeaderCandidateRow.ExperienceText)));
    }

    [Theory]
    [InlineData(false, false, false, "Champion")]
    [InlineData(false, false, true, "Champion · proposé")]
    [InlineData(true, false, true, "Champion · promu cette partie · proposé")]
    // Un successeur imposé n'est jamais seulement « proposé ».
    [InlineData(false, true, true, "Champion · successeur imposé")]
    public void LeaderCandidate_SaysWhyItIsProposed(bool isPromotedThisGame, bool isDesignatedSuccessor, bool isProposed, string expected)
    {
        var karl = Candidate(isPromotedThisGame, isDesignatedSuccessor);

        karl.IsProposed = isProposed;

        Assert.Equal(expected, karl.SubtitleText);
    }

    [Theory]
    [InlineData(5, "4/5")]
    [InlineData(null, "4/∞")]
    public void VeteranTopUp_CountsTheWholeTypeAgainstItsMaximum(int? maxCount, string expected)
    {
        var topUp = TopUp(maxCount);

        topUp.ExistingCountForType = 3;
        topUp.AddCount = 1;

        Assert.Equal(expected, topUp.CountDisplay);
        Assert.True(topUp.HasAddCount);
    }

    [Fact]
    public void VeteranTopUp_SaysWhatTheReserveProvides()
    {
        var topUp = TopUp(maxCount: null);
        Assert.Equal("", topUp.StashItemsUsedDisplay);

        topUp.Breakdown = new HenchmanTopUpCostBreakdown(50, [new HenchmanEquipmentCostLine("Épée", 3, 10, 2)], 4, 2);

        Assert.Equal("2 objet(s) pris dans la réserve plutôt qu'acheté(s) à neuf.", topUp.StashItemsUsedDisplay);
        Assert.Equal(64, topUp.Breakdown.Total);
    }

    [Fact]
    public void DismissedEquipment_ShowsMaterialAndQuantity()
    {
        var gromril = new SpecialRule { Id = 50, Name = "Gromril", Abbreviation = "G" };

        Assert.Equal("Épée", new DismissedEquipmentChip(Sword, null, 1).Name);
        Assert.Equal("Épée (G) x3", new DismissedEquipmentChip(Sword, gromril, 3).Name);
    }
}

using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Recrues en brouillon, partagées par l'assistant de création et la Fin de partie.</summary>
[Collection(AppTextCollection.Name)]
public class WarriorRecruitRowTests
{
    private const int Equipment = 0, Skills = 1, Spells = 2, Mutations = 4;

    private static WarriorRecruitRow Row(WarriorArchetype archetype, bool isEditingWarband = false) =>
        new(archetype, AppText.Instance, isEditingWarband);

    private static WarriorArchetype Champion => new() { Id = 42, Name = "Champion", IsHero = true, Cost = 35, MaxCount = 2 };

    [Fact]
    public void HeroName_TypedByThePlayer_IsReadBack()
    {
        var hero = new WarriorNameSlot(Row(Champion), isExistingWarband: false);
        Assert.Equal("", hero.Name);

        hero.Name = "Gunther";

        Assert.Equal("Gunther", hero.Name);
        Assert.Equal("Champion", hero.ArchetypeLabel);
    }

    [Fact]
    public void HeroLabel_IsTheTypeOfARecruit_ThenTheNameOfAWarriorAlreadyInTheWarband()
    {
        var recruit = new WarriorNameSlot(Row(Champion), isExistingWarband: false) { Name = "Gunther", ArchetypeLabel = "Champion 2" };
        var existing = new WarriorNameSlot(Row(Champion), isExistingWarband: false, new Warrior { Id = 7, Name = "Karl" });

        Assert.Equal("Champion 2", recruit.DisplayLabel);
        Assert.Equal("Karl", existing.DisplayLabel);
    }

    [Fact]
    public void Count_IncludesWarriorsAlreadyInTheWarband_AndShowsTheMaximum()
    {
        var champions = Row(Champion);
        var spearmen = Row(new WarriorArchetype { Id = 43, Name = "Lancier" });
        Assert.Equal("0/2", champions.CountDisplay);
        Assert.False(champions.CanDecrement);

        champions.ExternalHeadCount = 1;
        champions.Count = 1;
        spearmen.Count = 3;

        Assert.Equal("2/2", champions.CountDisplay);
        Assert.True(champions.CanDecrement);
        Assert.Equal("3/∞", spearmen.CountDisplay);
    }

    [Fact]
    public void Cost_IsShownInGoldCrowns() => Assert.Equal("35 CO", Row(Champion).CostDisplay);

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void HenchmanGroup_CanSplit_FromTwoModels(int count, bool canSplit) =>
        Assert.Equal(canSplit, new HenchmanGroupDraft(Row(new WarriorArchetype { Name = "Goule" }), "Goules", count, isExistingWarband: false).CanSplit);

    [Theory]
    // Sorcier équipé, lanceur sans équipement, Possédé, Zombie.
    [InlineData(true, true, false, false, false, Equipment)]
    [InlineData(false, true, false, false, false, Spells)]
    [InlineData(false, false, true, false, false, Mutations)]
    [InlineData(false, false, false, false, false, Equipment)]
    // Bande existante, puis bande rouverte pour édition : l'onglet Compétences passe avant Sorts et Mutations.
    [InlineData(false, true, true, true, false, Skills)]
    [InlineData(false, true, true, false, true, Skills)]
    public void FirstTab_IsTheFirstVisibleOne(bool canUseEquipment, bool isSpellcaster, bool canBuyMutations, bool isExistingWarband, bool isEditingWarband, int expected)
    {
        var archetype = new WarriorArchetype { IsHero = true, CanUseEquipment = canUseEquipment, IsSpellcaster = isSpellcaster, CanBuyMutations = canBuyMutations };

        var recruit = new WarriorNameSlot(Row(archetype, isEditingWarband), isExistingWarband);

        Assert.Equal(expected, recruit.DefaultSection);
        Assert.Equal(expected, recruit.SelectedSection);
    }

    [Fact]
    public void Profile_NonNumericMovement_IsKeptAsText()
    {
        var profile = new RecruitProfile("5", 3, 0, 4, 3, 1, 3, 1, 5) { MovementInput = " 2D6 ", Strength = 5 };
        var squig = new Warrior { Movement = 5 };

        profile.ApplyTo(squig);

        Assert.True(profile.IsModified);
        Assert.Equal("2D6", squig.MovementOverride);
        Assert.Equal(5, squig.Movement);
        Assert.Equal((3, 0, 5, 3), (squig.WeaponSkill, squig.BallisticSkill, squig.Strength, squig.Toughness));
        Assert.Equal((1, 3, 1, 5), (squig.Wounds, squig.Initiative, squig.Attacks, squig.Leadership));
    }

    [Fact]
    public void Profile_NumericMovement_ReplacesTheText()
    {
        var profile = new RecruitProfile("2D6", 3, 0, 4, 3, 1, 3, 1, 5) { MovementInput = "4" };
        var squig = new Warrior { Movement = 5, MovementOverride = "2D6" };

        profile.ApplyTo(squig);

        Assert.Equal(4, squig.Movement);
        Assert.Null(squig.MovementOverride);
    }
}

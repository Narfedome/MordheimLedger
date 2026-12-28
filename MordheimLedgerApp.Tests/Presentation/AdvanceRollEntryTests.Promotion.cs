using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>« Ce gars est doué » (10 à 12 pour un Homme de main) : le nom et les deux listes du promu, puis son jet et celui du reste du
/// groupe.</summary>
public partial class AdvanceRollEntryTests
{
    private static AdvanceRollEntry PromotionRolled(int headCount = 3, int heroCount = 1)
    {
        var entry = Entry(isHero: false, headCount, heroCount);
        entry.ManualRoll = "10";
        return entry;
    }

    /// <summary>Promu constitué : Otto, Combat et Force.</summary>
    private static AdvanceRollEntry Promoted(int headCount = 3)
    {
        var entry = PromotionRolled(headCount);
        entry.PromotedWarriorName = "Otto";
        entry.SelectedPromotionCategoryLabel1 = "Combat";
        entry.SelectedPromotionCategoryLabel2 = "Force";
        return entry;
    }

    [Fact]
    public void IsConstitutedPromotion_OnceBothSkillListsAreChosen()
    {
        var entry = Entry(isHero: false);
        entry.ManualRoll = "10";
        entry.SelectedPromotionCategoryLabel1 = entry.SkillCategoryOptions[0];
        Assert.True(entry.IsPromotionResult);
        Assert.False(entry.IsConstitutedPromotion);

        entry.SelectedPromotionCategoryLabel2 = entry.SkillCategoryOptions[1];

        Assert.True(entry.IsConstitutedPromotion);
    }

    [Fact]
    public void Promotion_OffersTheListsOfTheHeroesOfTheWarband() =>
        Assert.Equal(["Combat", "Force", "Vitesse"], PromotionRolled().SkillCategoryOptions);

    /// <summary>La carte réclame une chose à la fois, dans l'ordre où le joueur la remplit.</summary>
    [Fact]
    public void Promotion_SaysWhatIsMissing_StepByStep()
    {
        var entry = PromotionRolled();
        Assert.Equal("Le nom du nouveau Héros est requis", entry.MissingRequirementMessage);

        entry.PromotedWarriorName = "Otto";
        Assert.Equal("Choisissez les 2 listes de compétences", entry.MissingRequirementMessage);

        entry.SelectedPromotionCategoryLabel1 = "Combat";
        entry.SelectedPromotionCategoryLabel2 = "Force";
        Assert.Equal("Nouveau Héros : Jet requis avant de continuer.", entry.MissingRequirementMessage);

        entry.NestedHeroRoll!.ManualRoll = "6";
        entry.NestedHeroRoll.ManualSubRoll = "1";
        Assert.Equal("Reste du groupe : Jet requis avant de continuer.", entry.MissingRequirementMessage);

        entry.NestedHenchmanRoll!.ManualRoll = "5";
        Assert.Equal((null, true), (entry.MissingRequirementMessage, entry.IsFullyResolved));
    }

    /// <summary>Un message rouge disparaît dès que ce qu'il réclamait est fait, jets du promu et du reste du groupe compris.</summary>
    [Fact]
    public void RollError_GoneOnceThePromotionAsksForSomethingElse()
    {
        var entry = PromotionRolled();
        entry.RollError = entry.MissingRequirementMessage;
        entry.PromotedWarriorName = "Otto";
        Assert.Null(entry.RollError);

        entry.SelectedPromotionCategoryLabel1 = "Combat";
        entry.SelectedPromotionCategoryLabel2 = "Force";
        entry.RollError = entry.MissingRequirementMessage;
        entry.NestedHeroRoll!.ManualRoll = "7";
        entry.NestedHeroRoll.SelectedChoiceLabel = entry.NestedHeroRoll.ChoiceOptions[0];
        Assert.Null(entry.RollError);

        entry.RollError = entry.MissingRequirementMessage;
        entry.NestedHenchmanRoll!.ManualRoll = "5";
        Assert.Null(entry.RollError);
    }

    /// <summary>Le jet du promu et celui du reste du groupe apparaissent sur la carte ouverte.</summary>
    [Fact]
    public void Promotion_ShowsTheNextRolls_OnceBothListsAreChosen()
    {
        var entry = PromotionRolled();
        entry.PromotedWarriorName = "Otto";
        var hero = new Displayed<string?>(entry, nameof(entry.PromotedWarriorPreview), () => entry.PromotedWarriorPreview?.Name);
        var heroRoll = new Displayed<bool>(entry, nameof(entry.NestedHeroRoll), () => entry.NestedHeroRoll is not null);
        var groupRoll = new Displayed<bool>(entry, nameof(entry.NestedHenchmanRoll), () => entry.NestedHenchmanRoll is not null);

        entry.SelectedPromotionCategoryLabel1 = "Combat";
        Assert.Equal((null, false, false), (hero.Value, heroRoll.Value, groupRoll.Value));
        entry.SelectedPromotionCategoryLabel2 = "Force";

        Assert.Equal(("Otto", true, true), (hero.Value, heroRoll.Value, groupRoll.Value));
        Assert.Equal([SkillCategory.Combat, SkillCategory.Strength], entry.PromotedWarriorPreview!.AllowedSkillCategories);
    }

    [Theory]
    [InlineData("Combat", "")]
    [InlineData("Force", "")]
    [InlineData("", "Force")]
    [InlineData("Force", "Force")]
    [InlineData(null, "Force")]
    [InlineData("Force", null)]
    public void Promotion_NeedsTwoDifferentLists(string? first, string? second)
    {
        var entry = PromotionRolled();

        entry.SelectedPromotionCategoryLabel1 = first!;
        entry.SelectedPromotionCategoryLabel2 = second!;

        Assert.Equal((null, null, false), (entry.PromotedWarriorPreview, entry.NestedHeroRoll, entry.IsConstitutedPromotion));
    }

    /// <summary>Les listes changées après coup ne font pas perdre le jet déjà fait du promu.</summary>
    [Fact]
    public void Promotion_ListsChangedAfterwards_KeepsTheRollOfTheNewHero()
    {
        var entry = Promoted();
        entry.NestedHeroRoll!.ManualRoll = "7";

        entry.SelectedPromotionCategoryLabel2 = "Vitesse";

        Assert.Equal("7", entry.NestedHeroRoll.ManualRoll);
    }

    /// <summary>Le promu lance sur la table des Héros, sans magie.</summary>
    [Fact]
    public void Promoted_RollsAsAHeroWithoutMagic()
    {
        var roll = Promoted().NestedHeroRoll!;

        roll.ManualRoll = "4";

        Assert.Equal((true, false), (roll.IsSkillResult, roll.ShowSpellOption));
    }

    /// <summary>Une seule promotion par palier : le reste du groupe qui refait 10 doit relancer, sur la table des Hommes de main.</summary>
    [Fact]
    public void RemainingGroup_CannotPromoteAgain()
    {
        var roll = Promoted().NestedHenchmanRoll!;

        roll.ManualRoll = "10";
        Assert.Equal((false, false, "Jet requis avant de continuer."), (roll.IsResolved, roll.IsPromotionResult, roll.MissingRequirementMessage));

        roll.ManualRoll = "5";
        Assert.Equal("F +1", roll.ShortSummary);
    }

    [Fact]
    public void Promotion_LastFigureOfTheGroup_NoRemainingGroup()
    {
        var entry = Promoted(headCount: 1);

        Assert.NotNull(entry.NestedHeroRoll);
        Assert.Null(entry.NestedHenchmanRoll);
    }

    [Fact]
    public void RollChanged_ForgetsTheWholePromotion()
    {
        var entry = Promoted();

        entry.ManualRoll = "11";

        Assert.Equal(("", "", ""), (entry.PromotedWarriorName, entry.SelectedPromotionCategoryLabel1, entry.SelectedPromotionCategoryLabel2));
        Assert.Equal((null, null, null), (entry.PromotedWarriorPreview, entry.NestedHeroRoll, entry.NestedHenchmanRoll));
        Assert.Equal((true, false), (entry.IsPromotionResult, entry.IsConstitutedPromotion));
    }

    /// <summary>Déjà 6 Héros : la promotion est refusée, quoi qu'on choisisse ensuite.</summary>
    [Fact]
    public void Promotion_SixHeroesAlready_NeverMakesAHero()
    {
        var entry = PromotionRolled(heroCount: 6);

        entry.SelectedPromotionCategoryLabel1 = "Combat";
        entry.SelectedPromotionCategoryLabel2 = "Force";

        Assert.Equal((false, false, "6 Héros déjà atteints - changez ce jet"), (entry.CanPromote, entry.IsConstitutedPromotion, entry.MissingRequirementMessage));
    }
}

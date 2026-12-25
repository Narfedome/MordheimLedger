using System.Collections.ObjectModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Résultats « caractéristique +1 » : fixe, au sous-jet, ou au choix du joueur.</summary>
public partial class AdvanceRollEntryTests
{
    /// <summary>Plusieurs jets du même guerrier, CC 3 et CT 3, dans l'ordre des paliers.</summary>
    private static ObservableCollection<AdvanceRollEntry> Rolls(bool isHero, int count, int? maxWeaponSkill = 6, int? maxBallisticSkill = 6)
    {
        var warrior = new Warrior
        {
            Id = 25,
            Name = "Hans",
            IsHero = isHero,
            HeadCount = isHero ? 1 : 3,
            WeaponSkill = 3,
            MaxWeaponSkill = maxWeaponSkill,
            BallisticSkill = 3,
            MaxBallisticSkill = maxBallisticSkill,
        };
        var rolls = new ObservableCollection<AdvanceRollEntry>();
        for (var i = 1; i <= count; i++) rolls.Add(new AdvanceRollEntry(Loc, i, isHero, warrior, rolls));
        return rolls;
    }

    /// <summary>Table des Hommes de main : la caractéristique est donnée d'office.</summary>
    [Theory]
    [InlineData("2", "I +1")]
    [InlineData("5", "F +1")]
    [InlineData("8", "A +1")]
    [InlineData("9", "Cd +1")]
    public void FixedResult_ShownAtOnce(string roll, string summary)
    {
        var entry = Entry(isHero: false);
        var field = new Displayed<CharacteristicField?>(entry, nameof(entry.ResolvedField), () => entry.ResolvedField);
        var label = new Displayed<string>(entry, nameof(entry.ResolvedFieldLabel), () => entry.ResolvedFieldLabel);
        Assert.Equal("", label.Value);

        entry.ManualRoll = roll;

        Assert.NotNull(field.Value);
        Assert.Equal((summary, summary), ($"{label.Value} +1", entry.ShortSummary));
        Assert.Equal((false, false, true), (entry.NeedsSubRoll, entry.NeedsChoice, entry.IsFullyResolved));
    }

    [Theory]
    [InlineData("6", "1", "F +1")]
    [InlineData("6", "3", "F +1")]
    [InlineData("6", "4", "A +1")]
    [InlineData("8", "3", "I +1")]
    [InlineData("8", "6", "Cd +1")]
    [InlineData("9", "2", "PV +1")]
    [InlineData("9", "5", "E +1")]
    public void SubRoll_GivesTheCharacteristic(string roll, string subRoll, string summary)
    {
        var entry = Entry(isHero: true);
        var asksSubRoll = new Displayed<bool>(entry, nameof(entry.NeedsSubRoll), () => entry.NeedsSubRoll);

        entry.ManualRoll = roll;
        Assert.Equal((true, "Le sous-jet 1D6 est requis"), (asksSubRoll.Value, entry.MissingRequirementMessage));
        entry.ManualSubRoll = subRoll;

        Assert.Equal((summary, true, true), (entry.ShortSummary, asksSubRoll.Value, entry.IsFullyResolved));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("7")]
    [InlineData("x")]
    public void SubRoll_NotAD6_StillRequired(string subRoll)
    {
        var entry = Entry(isHero: true);
        entry.ManualRoll = "6";

        entry.ManualSubRoll = subRoll;

        Assert.Equal((null, "Le sous-jet 1D6 est requis"), (entry.ResolvedField, entry.MissingRequirementMessage));
    }

    [Fact]
    public void RollChanged_ForgetsTheSubRoll()
    {
        var entry = Entry(isHero: true);
        entry.ManualRoll = "6";
        entry.ManualSubRoll = "2";

        entry.ManualRoll = "8";

        Assert.Equal(("", null), (entry.ManualSubRoll, entry.ResolvedField));
    }

    [Fact]
    public void Choice_AskedThenMade_CanChange()
    {
        var entry = Rolls(isHero: true, count: 1).Single();
        var asksChoice = new Displayed<bool>(entry, nameof(entry.NeedsChoice), () => entry.NeedsChoice);
        var label = new Displayed<string>(entry, nameof(entry.ResolvedFieldLabel), () => entry.ResolvedFieldLabel);
        var field = new Displayed<CharacteristicField?>(entry, nameof(entry.ResolvedField), () => entry.ResolvedField);
        Assert.False(asksChoice.Value);

        entry.ManualRoll = "7";
        Assert.True(asksChoice.Value);
        Assert.Equal(["CC", "CT"], entry.ChoiceOptions);
        Assert.Equal((false, "Choisissez une caractéristique"), (entry.NeedsSubRoll, entry.MissingRequirementMessage));

        entry.SelectedChoiceLabel = "CC";
        Assert.Equal(("CC", (CharacteristicField?)CharacteristicField.WeaponSkill), (label.Value, field.Value));
        entry.SelectedChoiceLabel = "CT";

        Assert.Equal(("CT", (CharacteristicField?)CharacteristicField.BallisticSkill), (label.Value, field.Value));
        Assert.Equal(("CT +1", true), (entry.ShortSummary, entry.IsFullyResolved));
    }

    /// <summary>La liste déroulante repasse parfois à « rien » toute seule quand sa vue se réaffiche : le choix fait reste.</summary>
    [Fact]
    public void Choice_KeptWhenThePickerClearsItself()
    {
        var entry = Rolls(isHero: true, count: 1).Single();
        entry.ManualRoll = "7";
        entry.SelectedChoiceLabel = "CC";

        entry.SelectedChoiceLabel = null;

        Assert.Equal(CharacteristicField.WeaponSkill, entry.ResolvedField);
    }

    /// <summary>6 et 7 donnent le même choix aux Hommes de main : corriger l'un en l'autre garde ce qui était choisi.</summary>
    [Fact]
    public void Choice_KeptWhenTheRollGivesTheSameResult()
    {
        var entry = Rolls(isHero: false, count: 1).Single();
        entry.ManualRoll = "6";
        entry.SelectedChoiceLabel = "CT";

        entry.ManualRoll = "7";

        Assert.Equal(("CT", "CT +1"), (entry.SelectedChoiceLabel, entry.ShortSummary));
    }

    [Fact]
    public void Choice_ForgottenWithItsRoll_AskedAgainFromScratch()
    {
        var entry = Rolls(isHero: true, count: 1).Single();
        entry.ManualRoll = "7";
        entry.SelectedChoiceLabel = "CC";
        var asksChoice = new Displayed<bool>(entry, nameof(entry.NeedsChoice), () => entry.NeedsChoice);

        entry.ManualRoll = "4";
        Assert.Equal((false, "", null), (asksChoice.Value, entry.SelectedChoiceLabel, entry.ResolvedField));

        entry.ManualRoll = "7";
        Assert.Equal(["CC", "CT"], entry.ChoiceOptions);
        Assert.False(entry.IsFullyResolved);
    }

    /// <summary>CC et CT au maximum : toute autre caractéristique est au choix.</summary>
    [Fact]
    public void BothAtTheMaximum_AnyOtherCharacteristic()
    {
        var entry = Rolls(isHero: true, count: 1, maxWeaponSkill: 3, maxBallisticSkill: 3).Single();

        entry.ManualRoll = "7";

        Assert.Equal(["M", "F", "E", "PV", "I", "A", "Cd"], entry.ChoiceOptions);
        entry.SelectedChoiceLabel = "E";
        Assert.Equal("E +1", entry.ShortSummary);
    }

    /// <summary>La CC portée à son maximum par le premier palier : le second va d'office à la CT.</summary>
    [Fact]
    public void SecondMilestone_CountsWhatTheFirstOneRaised()
    {
        var rolls = Rolls(isHero: true, count: 2, maxWeaponSkill: 4);
        rolls[0].ManualRoll = "7";
        rolls[0].SelectedChoiceLabel = "CC";

        rolls[1].ManualRoll = "7";

        Assert.Equal((false, "CT +1"), (rolls[1].NeedsChoice, rolls[1].ShortSummary));
    }

    /// <summary>Les paliers se jouent dans l'ordre : le premier ignore ce que le second a donné.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FirstMilestone_IgnoresTheSecondOne(bool isHero)
    {
        var rolls = Rolls(isHero, count: 2, maxWeaponSkill: 4);
        rolls[1].ManualRoll = "7";
        rolls[1].SelectedChoiceLabel = "CC";

        rolls[0].ManualRoll = "7";

        Assert.Equal(["CC", "CT"], rolls[0].ChoiceOptions);
    }

    /// <summary>Un groupe d'Hommes de main n'augmente jamais deux fois la même caractéristique ; un Héros le peut.</summary>
    [Fact]
    public void SameCharacteristicTwice_HeroesOnly()
    {
        var hero = Rolls(isHero: true, count: 2);
        var henchmen = Rolls(isHero: false, count: 2);
        foreach (var rolls in new[] { hero, henchmen })
        {
            rolls[0].ManualRoll = "7";
            rolls[0].SelectedChoiceLabel = "CC";
            rolls[1].ManualRoll = "7";
        }

        Assert.Equal(["CC", "CT"], hero[1].ChoiceOptions);
        Assert.Equal("CT +1", henchmen[1].ShortSummary);
    }
}

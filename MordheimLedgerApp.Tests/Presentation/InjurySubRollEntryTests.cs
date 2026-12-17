using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Un sous-jet de Blessure : « Blessures multiples » d'un Héros, figurine d'un groupe, relance d'un combat de
/// gladiateur perdu. Chaque jet se résout seul, ses sous-saisies suivent le résultat.</summary>
[Collection(AppTextCollection.Name)]
public class InjurySubRollEntryTests
{
    private static readonly SpecialRule Stupidity = new() { Id = 7, Name = "Stupidité" };
    private static readonly SpecialRule Frenzy = new() { Id = 8, Name = "Frénésie" };
    private static readonly Injury Madness = new()
    {
        Id = 1,
        Name = "Folie (Stupidité)",
        Category = InjuryCategory.Hero,
        RollRange = "24",
        BranchRange = "1-3",
        SpecialRules = [Stupidity],
    };
    private static readonly Injury HenchmanMadness = new()
    {
        Id = 2,
        Name = "Folie d'homme de main",
        Category = InjuryCategory.Henchman,
        RollRange = "24",
        BranchRange = "1-3",
        SpecialRules = [Frenzy],
    };
    private static readonly Injury LegWound = new() { Id = 3, Name = "Blessure à la jambe", Category = InjuryCategory.Hero, RollRange = "22" };
    private static readonly Injury HenchmanRecovered = new() { Id = 4, Name = "Rétabli", Category = InjuryCategory.Henchman, RollRange = "3-6" };
    private static readonly Injury[] Catalog = [Madness, HenchmanMadness, LegWound, HenchmanRecovered];

    private static ILocalizer Loc => AppText.Instance;

    private static InjurySubRollEntry Sub(bool isHero = true, int index = 1, int total = 2, string labelKey = "EndOfGameMultipleInjuryLabel") =>
        new(Loc, index, total, isHero, labelKey, Catalog);

    private static InjurySubRollEntry Rolled(string roll, bool isHero = true)
    {
        var entry = Sub(isHero);
        entry.ManualRoll = roll;
        return entry;
    }

    private static InjurySubRollEntry LostPitFight()
    {
        var entry = Rolled("65");
        return entry;
    }

    // --- Libellé et état de départ -----------------------------------------------------------------------------------

    [Fact]
    public void Label_ShowsIndexAndTotal_FollowsTheTotal()
    {
        var entry = Sub(isHero: false, index: 2, total: 3, labelKey: "EndOfGameFigureLabel");
        var log = new PropertyChangedLog(entry);

        var before = entry.Label;
        entry.UpdateTotal(3);
        var unchanged = log.Raised(nameof(InjurySubRollEntry.Label));
        entry.UpdateTotal(4);

        Assert.Equal(string.Format(Loc["EndOfGameFigureLabel"], 2, 3), before);
        Assert.False(unchanged);
        Assert.True(log.Raised(nameof(InjurySubRollEntry.Label)));
        Assert.Equal(string.Format(Loc["EndOfGameFigureLabel"], 2, 4), entry.Label);
        Assert.Equal(4, entry.Total);
        Assert.Equal(2, entry.Index);
        Assert.False(entry.IsHero);
    }

    [Fact]
    public void StartsEmpty()
    {
        var entry = Sub();

        Assert.Equal(
            (string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty),
            (entry.ManualRoll, entry.InjuryResultText, entry.DeepWoundSubRoll, entry.RansomAmount, entry.HatredSubRoll,
                entry.HatredTargetFreeTextInput, entry.HatredTargetDisplayName, entry.InjuryBranchSubRoll));
        Assert.False(entry.IsDeath);
        Assert.False(entry.EndsInDeath);
        Assert.False(entry.LosesAllEquipment);
        Assert.False(entry.HasSoldToPitsRerollRoll);
        Assert.False(entry.HasHatredTarget);
        Assert.Equal(0, entry.TreasuryDelta);
    }

    // --- Résolution du jet --------------------------------------------------------------------------------------------

    [Fact]
    public void HeroRoll_ResolvesOnTheHeroTable_ClearsTheError()
    {
        var entry = Sub();
        entry.RollError = "x";

        entry.ManualRoll = "22";

        Assert.Equal(Loc["InjurySerious22"], entry.InjuryResultText);
        Assert.Equal(entry.InjuryResultText, entry.ResolvedInjuryText);
        Assert.Null(entry.RollError);
        Assert.False(entry.IsDeath);
    }

    [Fact]
    public void RollOffTheTable_NoText_KeepsTheError()
    {
        var entry = Rolled("22");
        entry.RollError = "x";

        entry.ManualRoll = "17";

        Assert.Equal(string.Empty, entry.InjuryResultText);
        Assert.Equal("x", entry.RollError);
    }

    [Theory]
    [InlineData("1", "HenchmanInjuryDead", true)]
    [InlineData("2", "HenchmanInjuryDead", true)]
    [InlineData("3", "HenchmanInjuryRecovered", false)]
    public void HenchmanRoll_ResolvesOnTheD6Table(string roll, string key, bool dead)
    {
        var entry = Rolled(roll, isHero: false);

        Assert.Equal(Loc[key], entry.InjuryResultText);
        Assert.Equal(dead, entry.IsDeath);
        Assert.Equal(dead, entry.EndsInDeath);
    }

    [Theory]
    [InlineData("11", true)]
    [InlineData("15", true)]
    [InlineData("16", false)]
    public void HeroDeath_FromTheD66Table(string roll, bool dead) => Assert.Equal(dead, Rolled(roll).IsDeath);

    [Theory]
    [InlineData("35")]
    [InlineData("61")]
    [InlineData("56")]
    [InlineData("23")]
    [InlineData("65")]
    public void HenchmanRoll_NeverOpensAHeroSection(string roll)
    {
        var entry = Rolled(roll, isHero: false);

        Assert.False(entry.ShowDeepWoundSubRoll || entry.ShowCapturedChoice || entry.ShowHatredSection || entry.ShowInjuryBranchSubRoll
            || entry.ShowSoldToThePits);
        Assert.False(entry.HasSoldToPitsRerollRoll);
    }

    [Fact]
    public void HeroSections_FollowTheRoll()
    {
        Assert.True(Rolled("35").ShowDeepWoundSubRoll);
        Assert.True(Rolled("61").ShowCapturedChoice);
        Assert.True(Rolled("56").ShowHatredSection);
        Assert.True(Rolled("23").ShowInjuryBranchSubRoll);
        Assert.True(Rolled("24").ShowInjuryBranchSubRoll);
        Assert.True(Rolled("25").ShowInjuryBranchSubRoll);
        Assert.True(Rolled("65").ShowSoldToThePits);
        var other = Rolled("22");
        Assert.False(other.ShowDeepWoundSubRoll || other.ShowCapturedChoice || other.ShowHatredSection || other.ShowInjuryBranchSubRoll
            || other.ShowSoldToThePits);
    }

    // --- Sous-saisies effacées quand le jet change ----------------------------------------------------------------------

    [Fact]
    public void RollCleared_ClearsEverySubEntry()
    {
        var deepWound = Rolled("35");
        deepWound.DeepWoundSubRoll = "2";
        var hatred = Rolled("56");
        hatred.HatredSubRoll = "5";
        var branch = Rolled("23");
        branch.InjuryBranchSubRoll = "1";
        var won = Rolled("65");
        won.WonPitFight = true;
        var lost = LostPitFight();
        var log = new PropertyChangedLog(lost);

        foreach (var entry in new[] { deepWound, hatred, branch, won, lost }) entry.ManualRoll = string.Empty;

        Assert.Equal(string.Empty, deepWound.DeepWoundSubRoll);
        Assert.Equal(string.Empty, hatred.HatredSubRoll);
        Assert.Equal(string.Empty, branch.InjuryBranchSubRoll);
        Assert.False(won.WonPitFight);
        Assert.Empty(lost.SoldToPitsRerollRoll);
        Assert.True(log.Raised(nameof(InjurySubRollEntry.HasSoldToPitsRerollRoll)));
        Assert.Equal(string.Empty, lost.InjuryResultText);
    }

    [Fact]
    public void RollChanged_ClearsWhatTheNewResultNoLongerAsks()
    {
        var deepWound = Rolled("35");
        deepWound.DeepWoundSubRoll = "2";
        var captured = Rolled("61");
        captured.IsRansomed = true;
        var hatred = Rolled("56");
        hatred.HatredSubRoll = "5";
        var branch = Rolled("23");
        branch.InjuryBranchSubRoll = "1";
        var won = Rolled("65");
        won.WonPitFight = true;
        var lost = LostPitFight();
        var log = new PropertyChangedLog(lost);

        foreach (var entry in new[] { deepWound, captured, hatred, branch, won, lost }) entry.ManualRoll = "22";

        Assert.Equal(string.Empty, deepWound.DeepWoundSubRoll);
        Assert.False(captured.IsRansomed);
        Assert.Equal(string.Empty, hatred.HatredSubRoll);
        Assert.Equal(string.Empty, branch.InjuryBranchSubRoll);
        Assert.False(won.WonPitFight);
        Assert.Empty(lost.SoldToPitsRerollRoll);
        Assert.True(log.Raised(nameof(InjurySubRollEntry.HasSoldToPitsRerollRoll)));
    }

    [Fact]
    public void RollRetypedToTheSameResult_KeepsTheSubEntries()
    {
        var deepWound = Rolled("35");
        deepWound.DeepWoundSubRoll = "2";
        var captured = Rolled("61");
        captured.IsRansomed = true;
        var hatred = Rolled("56");
        hatred.HatredSubRoll = "5";
        var branch = Rolled("23");
        branch.InjuryBranchSubRoll = "1";
        var won = Rolled("65");
        won.WonPitFight = true;
        var lost = LostPitFight();
        var reroll = lost.SoldToPitsRerollRoll.Single();

        deepWound.ManualRoll = " 35";
        captured.ManualRoll = " 61";
        hatred.ManualRoll = " 56";
        branch.ManualRoll = "25";
        won.ManualRoll = " 65";
        lost.ManualRoll = " 65";

        Assert.Equal("2", deepWound.DeepWoundSubRoll);
        Assert.True(captured.IsRansomed);
        Assert.Equal("5", hatred.HatredSubRoll);
        Assert.Equal("1", branch.InjuryBranchSubRoll);
        Assert.True(won.WonPitFight);
        Assert.Empty(won.SoldToPitsRerollRoll);
        Assert.Same(reroll, lost.SoldToPitsRerollRoll.Single());
    }

    // --- Blessure profonde (35) ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("1", true)]
    [InlineData("3", true)]
    [InlineData("0", false)]
    [InlineData("4", false)]
    [InlineData("x", false)]
    public void DeepWound_D3Only(string roll, bool valid)
    {
        var entry = Rolled("35");
        entry.DeepWoundRollError = "x";

        entry.DeepWoundSubRoll = roll;

        Assert.Equal(valid, entry.HasValidDeepWoundSubRoll);
        Assert.Equal(valid ? null : "x", entry.DeepWoundRollError);
        Assert.Equal(valid ? string.Format(Loc["EndOfGameDeepWoundResultFormat"], int.Parse(roll)) : string.Empty, entry.DeepWoundConfirmationText);
    }

    [Fact]
    public void DeepWound_ConfirmationAnnounced()
    {
        var entry = Rolled("35");
        var log = new PropertyChangedLog(entry);

        entry.DeepWoundSubRoll = "2";

        Assert.True(log.Raised(nameof(InjurySubRollEntry.DeepWoundConfirmationText)));
    }

    // --- Capturé (61) ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("0", true)]
    [InlineData("30", true)]
    [InlineData("-1", false)]
    [InlineData("abc", false)]
    public void Ransom_AmountMustBeAPositiveNumber(string amount, bool valid)
    {
        var entry = Rolled("61");
        entry.IsRansomed = true;
        entry.CapturedChoiceError = "x";

        entry.RansomAmount = amount;

        Assert.Equal(valid, entry.HasValidRansomAmount);
        Assert.Equal(valid ? null : "x", entry.CapturedChoiceError);
    }

    [Fact]
    public void Captured_NotRansomed_IsLost_RansomedComesBackForItsPrice()
    {
        var entry = Rolled("61");
        var lost = entry.EndsInDeath;
        var log = new PropertyChangedLog(entry);
        entry.IsRansomed = true;
        var ransomedWithoutAmount = entry.EndsInDeath;
        entry.RansomAmount = "30";

        Assert.True(lost);
        Assert.True(ransomedWithoutAmount);
        Assert.False(entry.EndsInDeath);
        Assert.True(log.Raised(nameof(InjurySubRollEntry.EndsInDeath)));
        Assert.Equal(-30, entry.RansomTreasuryDelta);
        Assert.Equal(-30, entry.TreasuryDelta);
        Assert.False(entry.LosesAllEquipment);
    }

    [Fact]
    public void Ransom_Unticked_ClearsTheAmount()
    {
        var entry = Rolled("61");
        entry.IsRansomed = true;
        entry.RansomAmount = "30";

        entry.IsRansomed = false;

        Assert.Equal(string.Empty, entry.RansomAmount);
        Assert.Equal(0, entry.RansomTreasuryDelta);
        Assert.Equal(0, entry.TreasuryDelta);
    }

    [Fact]
    public void Ransom_CountsOnlyForACapture()
    {
        var entry = Rolled("22");

        entry.IsRansomed = true;
        entry.RansomAmount = "10";

        Assert.Equal(0, entry.RansomTreasuryDelta);
        Assert.Equal(0, entry.TreasuryDelta);
    }

    // --- Rancune (56) ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("1", HatredTargetKind.SpecificWarrior)]
    [InlineData("4", HatredTargetKind.SpecificWarrior)]
    [InlineData("5", HatredTargetKind.SpecificWarband)]
    [InlineData("6", HatredTargetKind.WarbandArchetype)]
    [InlineData("7", null)]
    public void Hatred_ScopeFromTheD6(string roll, HatredTargetKind? scope)
    {
        var entry = Rolled("56");

        entry.HatredSubRoll = roll;

        Assert.Equal(scope, entry.HatredScope);
        Assert.Equal(scope is HatredTargetKind.SpecificWarrior or HatredTargetKind.SpecificWarband, entry.ShowHatredFreeTextEntry);
        Assert.Equal(scope is HatredTargetKind.WarbandArchetype, entry.ShowHatredArchetypePicker);
        Assert.Equal(Loc[scope is HatredTargetKind.SpecificWarband ? "EndOfGameHatredBandNamePh" : "EndOfGameHatredIndividualNamePh"],
            entry.HatredFreeTextPlaceholder);
    }

    [Fact]
    public void Hatred_FreeText_IsTheTarget()
    {
        var entry = Rolled("56");
        entry.HatredSubRoll = "5";
        entry.HatredRollError = "x";

        entry.HatredTargetFreeTextInput = "  ";
        var blank = (entry.HatredTargetFreeText, entry.HatredRollError);
        entry.HatredTargetFreeTextInput = "Les Rats";

        Assert.Equal(((string?)null, (string?)"x"), blank);
        Assert.Equal("Les Rats", entry.HatredTargetFreeText);
        Assert.Equal("Les Rats", entry.HatredTargetDisplayName);
        Assert.True(entry.HasHatredTarget);
        Assert.Null(entry.HatredRollError);
    }

    [Fact]
    public void Hatred_Archetype_ChosenThenRemoved()
    {
        var rats = new WarbandArchetype { Id = 9, Name = "Skavens" };
        var entry = Rolled("56");
        entry.HatredSubRoll = "6";
        entry.HatredTargetFreeTextInput = "ancien";
        entry.HatredRollError = "x";

        entry.SetHatredTarget(rats);
        var chosen = (entry.HatredTargetWarbandArchetype, entry.HatredTargetWarbandArchetypeId, entry.HatredTargetFreeText,
            entry.HatredTargetDisplayName, entry.HatredRollError);
        entry.ClearHatredTargetWarbandArchetype();

        Assert.Equal((rats, (int?)9, (string?)null, "Skavens", (string?)null), chosen);
        Assert.Null(entry.HatredTargetWarbandArchetype);
        Assert.Null(entry.HatredTargetWarbandArchetypeId);
        Assert.Equal(string.Empty, entry.HatredTargetDisplayName);
        Assert.False(entry.HasHatredTarget);
        Assert.Equal("6", entry.HatredSubRoll);
    }

    [Fact]
    public void Hatred_NewScopeRoll_ForgetsTheTarget()
    {
        var entry = Rolled("56");
        entry.HatredSubRoll = "6";
        entry.SetHatredTarget(new WarbandArchetype { Id = 9, Name = "Skavens" });
        entry.HatredTargetFreeTextInput = "Bob";
        entry.HatredRollError = "x";

        entry.HatredSubRoll = "4";

        Assert.Equal(
            ((WarbandArchetype?)null, (int?)null, (string?)null, string.Empty, string.Empty, (string?)null),
            (entry.HatredTargetWarbandArchetype, entry.HatredTargetWarbandArchetypeId, entry.HatredTargetFreeText,
                entry.HatredTargetFreeTextInput, entry.HatredTargetDisplayName, entry.HatredRollError));
    }

    // --- Branche (23/24/25) ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("23", "1", "InjurySerious23Severe")]
    [InlineData("23", "2", "InjurySerious23Light")]
    [InlineData("24", "3", "InjurySerious24Stupidity")]
    public void Branch_ResolvedTextReplacesTheGeneralOne(string roll, string branch, string key)
    {
        var entry = Rolled(roll);
        var general = entry.ResolvedInjuryText;
        var log = new PropertyChangedLog(entry);

        entry.InjuryBranchSubRoll = branch;

        Assert.Equal(entry.InjuryResultText, general);
        Assert.Equal(Loc[key], entry.InjuryBranchResultText);
        Assert.Equal(Loc[key], entry.ResolvedInjuryText);
        Assert.True(log.Raised(nameof(InjurySubRollEntry.ResolvedInjuryText)));
    }

    [Fact]
    public void Branch_WithoutASubRoll_NoBranchText()
    {
        var entry = Rolled("23");

        entry.InjuryBranchSubRoll = "x";

        Assert.Equal(string.Empty, entry.InjuryBranchResultText);
        Assert.Null(entry.InjuryBranchOutcome);
        Assert.Empty(entry.InjuryBranchSpecialRules);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("6", true)]
    [InlineData("0", false)]
    [InlineData("7", false)]
    public void Branch_D6Only(string roll, bool valid)
    {
        var entry = Rolled("23");
        entry.InjuryBranchRollError = "x";

        entry.InjuryBranchSubRoll = roll;

        Assert.Equal(valid, entry.HasValidInjuryBranchSubRoll);
        Assert.Equal(valid ? null : "x", entry.InjuryBranchRollError);
    }

    [Fact]
    public void Branch_LightArmWound_MissesTheNextGame_SevereHasNoMechanicalEffect()
    {
        var entry = Rolled("23");

        entry.InjuryBranchSubRoll = "2";
        var light = entry.InjuryBranchOutcome;
        entry.InjuryBranchSubRoll = "1";

        Assert.Equal(SeriousInjuryEffectKind.MissNextGame, light!.Kind);
        Assert.Null(entry.InjuryBranchOutcome);
    }

    [Fact]
    public void Branch_Madness_GrantsTheRulesOfTheHeroCatalogEntry()
    {
        var hero = Rolled("24");
        var log = new PropertyChangedLog(hero);
        hero.InjuryBranchSubRoll = "2";

        Assert.Equal([Stupidity], hero.InjuryBranchSpecialRules);
        Assert.True(hero.HasInjuryBranchSpecialRules);
        Assert.True(log.Raised(nameof(InjurySubRollEntry.InjuryBranchSpecialRules)));
        Assert.True(log.Raised(nameof(InjurySubRollEntry.HasInjuryBranchSpecialRules)));
        Assert.Equal(Madness.Name, hero.InjuryShortName);
    }

    [Fact]
    public void Branch_ResolvedInTheHenchmanCatalog_ForAHenchman()
    {
        var henchman = Sub(isHero: false);
        henchman.ManualRoll = "24";
        henchman.InjuryBranchSubRoll = "2";

        Assert.Equal([Frenzy], henchman.InjuryBranchSpecialRules);
    }

    [Fact]
    public void Branch_OutsideTheCatalog_NoRule()
    {
        var entry = Rolled("24");

        entry.InjuryBranchSubRoll = "5";

        Assert.Empty(entry.InjuryBranchSpecialRules);
        Assert.False(entry.HasInjuryBranchSpecialRules);
    }

    [Fact]
    public void ShortName_FromTheCatalog_ElseTheResultText()
    {
        var leg = Rolled("22");
        var notInCatalog = Rolled("26");
        var henchman = Rolled("4", isHero: false);
        var empty = Sub();

        Assert.Equal(LegWound.Name, leg.InjuryShortName);
        Assert.Equal(notInCatalog.ResolvedInjuryText, notInCatalog.InjuryShortName);
        Assert.Equal(HenchmanRecovered.Name, henchman.InjuryShortName);
        Assert.Equal(string.Empty, empty.InjuryShortName);
    }

    // --- Vendu aux Fosses (65) ------------------------------------------------------------------------------------------

    [Fact]
    public void PitFight_LostByDefault_OneReroll()
    {
        var entry = Sub();
        var log = new PropertyChangedLog(entry);

        entry.ManualRoll = "65";

        var reroll = entry.SoldToPitsRerollRoll.Single();
        Assert.True(entry.HasSoldToPitsRerollRoll);
        Assert.True(log.Raised(nameof(InjurySubRollEntry.HasSoldToPitsRerollRoll)));
        Assert.True(reroll.IsPitFightReroll);
        Assert.True(reroll.IsHero);
        Assert.Equal(string.Format(Loc[InjurySubRollEntry.PitFightRerollLabelKey], 1, 1), reroll.Label);
        Assert.False(entry.IsPitFightReroll);
    }

    [Fact]
    public void PitFight_Won_DropsTheReroll_LostAgain_BringsItBack()
    {
        var entry = LostPitFight();
        var log = new PropertyChangedLog(entry);

        entry.WonPitFight = true;
        var won = (entry.HasSoldToPitsRerollRoll, log.Raised(nameof(InjurySubRollEntry.HasSoldToPitsRerollRoll)));
        log.Clear();
        entry.WonPitFight = false;

        Assert.Equal((false, true), won);
        Assert.Single(entry.SoldToPitsRerollRoll);
        Assert.True(log.Raised(nameof(InjurySubRollEntry.HasSoldToPitsRerollRoll)));
    }

    [Fact]
    public void PitFight_NotSoldToThePits_NoReroll()
    {
        var entry = Rolled("22");

        entry.WonPitFight = true;
        entry.WonPitFight = false;

        Assert.Empty(entry.SoldToPitsRerollRoll);
    }

    [Fact]
    public void PitFight_Won_FiftyCrowns_KeepsTheEquipment()
    {
        var entry = LostPitFight();

        entry.WonPitFight = true;

        Assert.Equal(InjurySubRollEntry.PitFightWinGold, entry.TreasuryDelta);
        Assert.Equal(50, InjurySubRollEntry.PitFightWinGold);
        Assert.False(entry.LosesAllEquipment);
        Assert.False(entry.EndsInDeath);
    }

    [Fact]
    public void PitFight_Lost_RerollDecidesDeathEquipmentAndGold()
    {
        var entry = LostPitFight();
        var log = new PropertyChangedLog(entry);
        var reroll = entry.SoldToPitsRerollRoll.Single();
        var pending = (entry.LosesAllEquipment, entry.EndsInDeath, entry.TreasuryDelta);

        reroll.ManualRoll = "11";
        var death = entry.EndsInDeath;
        reroll.ManualRoll = "61";
        reroll.IsRansomed = true;
        reroll.RansomAmount = "20";

        Assert.Equal((false, false, 0), pending);
        Assert.True(death);
        Assert.True(log.Raised(nameof(InjurySubRollEntry.EndsInDeath)));
        Assert.False(entry.EndsInDeath);
        Assert.True(entry.LosesAllEquipment);
        Assert.Equal(-20, entry.TreasuryDelta);
    }

    [Fact]
    public void PitFight_Lost_RerollSurvived_NoGold()
    {
        var entry = LostPitFight();

        entry.SoldToPitsRerollRoll.Single().ManualRoll = "41";

        Assert.Equal(0, entry.TreasuryDelta);
        Assert.False(entry.EndsInDeath);
    }

    [Theory]
    [InlineData("11", false)]
    [InlineData("35", false)]
    [InlineData("6", true)]
    [InlineData("36", true)]
    [InlineData("x", false)]
    public void PitFightReroll_WarnsOutsideElevenToThirtyFive(string roll, bool outside)
    {
        var reroll = LostPitFight().SoldToPitsRerollRoll.Single();
        var subRoll = Sub();

        reroll.ManualRoll = roll;
        subRoll.ManualRoll = roll;

        Assert.Equal(outside, reroll.IsOutsidePitRerollRange);
        Assert.False(subRoll.IsOutsidePitRerollRange);
    }

    // --- Équipement et or -----------------------------------------------------------------------------------------------

    [Fact]
    public void Robbed_LosesAllEquipment_HeroOnly()
    {
        Assert.True(Rolled("36").LosesAllEquipment);
        Assert.False(Rolled("22").LosesAllEquipment);
    }

    [Theory]
    [InlineData("")]
    [InlineData("22")]
    [InlineData("11")]
    public void NoGold_OutsideCaptureAndPitFight(string roll) => Assert.Equal(0, Rolled(roll).TreasuryDelta);

    [Fact]
    public void EndsInDeath_AnnouncedForEveryInputThatDecidesIt()
    {
        var entry = Rolled("61");
        var log = new PropertyChangedLog(entry);

        foreach (var input in new Action[] { () => entry.IsRansomed = true, () => entry.RansomAmount = "5", () => entry.ManualRoll = "65",
                     () => entry.WonPitFight = true })
        {
            log.Clear();
            input();
            Assert.True(log.Raised(nameof(InjurySubRollEntry.EndsInDeath)));
        }
    }
}

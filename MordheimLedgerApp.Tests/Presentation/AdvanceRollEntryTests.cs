using System.Collections.ObjectModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Un jet de Progression : ce que la carte montre de son résultat, ce qu'elle demande encore, et quand il compte pour le
/// brouillon et l'écriture. Caractéristiques et promotion sont dans les fichiers du même nom.</summary>
[Collection(AppTextCollection.Name)]
public partial class AdvanceRollEntryTests : IDisposable
{
    private static readonly Skill Dodge = new() { Id = 50, Name = "Esquive", Category = SkillCategory.Speed };
    private static readonly Spell Fireball = new() { Id = 70, Name = "Boule de feu" };
    private static readonly Spell Shield = new() { Id = 71, Name = "Bouclier" };

    private readonly string _previousLanguage = AppText.Instance.Language;

    public AdvanceRollEntryTests() => AppText.Instance.Language = "fr";

    public void Dispose() => AppText.Instance.Language = _previousLanguage;

    private static ILocalizer Loc => AppText.Instance;

    private static AdvanceRollEntry Entry(bool isHero, int headCount = 3, int heroCount = 1) =>
        new(Loc, 1, isHero, new Warrior { Id = 22, Name = "Gardes", IsHero = isHero, HeadCount = isHero ? 1 : headCount },
            new ObservableCollection<AdvanceRollEntry>(),
            promotion: new PromotionContext(() => heroCount, [SkillCategory.Combat, SkillCategory.Strength, SkillCategory.Speed]));

    /// <summary>Jet d'un Héros sorcier, avec les sorts qu'il connaît déjà.</summary>
    private static AdvanceRollEntry WizardEntry(params Spell[] known) =>
        new(Loc, 1, isHero: true,
            new Warrior { Id = 23, Name = "Magnus", IsHero = true, Spells = known.Select(s => new WarriorSpell { Item = s }).ToList() },
            new ObservableCollection<AdvanceRollEntry>(), isSpellcaster: true);

    [Fact]
    public void NewRoll_NothingEnteredYet()
    {
        var entry = Entry(isHero: false);

        Assert.Equal("Palier 1", entry.Label);
        Assert.Equal(("", "", "", ""), (entry.ManualRoll, entry.ManualSubRoll, entry.SelectedChoiceLabel, entry.ShortSummary));
        Assert.Equal(("", "", ""), (entry.PromotedWarriorName, entry.SelectedPromotionCategoryLabel1, entry.SelectedPromotionCategoryLabel2));
        Assert.Equal((false, "Jet requis avant de continuer."), (entry.IsFullyResolved, entry.MissingRequirementMessage));
    }

    [Fact]
    public void IsResolved_OnceTheRollGivesAResult()
    {
        var entry = Entry(isHero: true);
        Assert.False(entry.IsResolved);

        entry.ManualRoll = "4";

        Assert.True(entry.IsResolved);
    }

    /// <summary>« Choisissez une compétence » s'efface une fois la compétence ou le sort choisi ; il reste tant que rien ne l'est.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RollError_GoneOnceTheSkillOrSpellIsChosen(bool skill)
    {
        var entry = WizardEntry();
        entry.ManualRoll = "4";
        entry.RollError = entry.MissingRequirementMessage;
        entry.IsSuccessorSpellChoice = false;
        entry.RefreshPromotion();
        Assert.Equal(Loc["EndOfGameAdvanceSkillRequired"], entry.RollError);

        if (skill) entry.SelectedSkills.Add(Dodge);
        else entry.SelectedSpell = Fireball;

        Assert.Null(entry.RollError);
    }

    /// <summary>Même chose pour le sous-jet 1D6 d'un 6 ; un jet hors table garde le message.</summary>
    [Fact]
    public void RollError_GoneOnceTheSubRollIsMade()
    {
        var entry = Entry(isHero: true);
        entry.RollError = entry.MissingRequirementMessage;
        entry.ManualRoll = "1";
        Assert.Equal("Jet requis avant de continuer.", entry.RollError);

        entry.ManualRoll = "6";
        entry.RollError = entry.MissingRequirementMessage;
        Assert.NotNull(entry.RollError);
        entry.ManualSubRoll = "1";

        Assert.Null(entry.RollError);
    }

    /// <summary>Le même 5 : une compétence pour un Héros, Force +1 pour des Hommes de main.</summary>
    [Fact]
    public void Roll_ReadOnTheTableOfTheWarrior()
    {
        var hero = Entry(isHero: true);
        var henchmen = Entry(isHero: false);

        hero.ManualRoll = "5";
        henchmen.ManualRoll = "5";

        Assert.StartsWith("Compétence", hero.ResultText);
        Assert.Equal("Force +1 pour tout le groupe.", henchmen.ResultText);
    }

    [Fact]
    public void Roll_OutsideTheTable_ForgetsTheResult()
    {
        var entry = Entry(isHero: true);
        entry.ManualRoll = "4";

        entry.ManualRoll = "13";

        Assert.Equal(("", false, false), (entry.ResultText, entry.IsResolved, entry.IsFullyResolved));
    }

    /// <summary>Une seule partie de la carte s'ouvre par résultat ; le tirage d'un sort n'est offert qu'au sorcier, sur « Compétence ».</summary>
    [Theory]
    [InlineData("4", true, false, true)]
    [InlineData("7", false, true, false)]
    [InlineData("", false, false, false)]
    public void Result_OpensItsOwnPart(string roll, bool skill, bool characteristic, bool spellOption)
    {
        var wizard = WizardEntry();
        var fighter = Entry(isHero: true);

        wizard.ManualRoll = roll;
        fighter.ManualRoll = roll;

        Assert.Equal((skill, characteristic, spellOption), (wizard.IsSkillResult, wizard.IsCharacteristicResult, wizard.ShowSpellOption));
        Assert.False(fighter.ShowSpellOption);
    }

    // --- Compétence ou sort -----------------------------------------------------------------------------------------

    [Fact]
    public void Skill_AskedUntilChosen_ThenShownInsteadOfTheButtons()
    {
        var entry = WizardEntry();
        entry.ManualRoll = "4";
        var buttons = new Displayed<bool>(entry, nameof(entry.ShowSkillOrSpellButtons), () => entry.ShowSkillOrSpellButtons);
        var chosen = new Displayed<bool>(entry, nameof(entry.HasSkillSelected), () => entry.HasSkillSelected);
        var names = new Displayed<string>(entry, nameof(entry.SelectedSkillsText), () => entry.SelectedSkillsText);
        Assert.Equal((true, false, false), (buttons.Value, chosen.Value, entry.IsFullyResolved));
        Assert.Equal("Choisissez une compétence ou un sort", entry.MissingRequirementMessage);

        entry.SelectedSkills.Add(Dodge);

        Assert.Equal((false, true, "Esquive"), (buttons.Value, chosen.Value, names.Value));
        Assert.Equal(("Esquive", true), (entry.ShortSummary, entry.IsFullyResolved));
    }

    [Fact]
    public void Spell_ShownInsteadOfTheButtons()
    {
        var entry = WizardEntry();
        entry.ManualRoll = "4";
        var buttons = new Displayed<bool>(entry, nameof(entry.ShowSkillOrSpellButtons), () => entry.ShowSkillOrSpellButtons);

        entry.SelectedSpell = Fireball;

        Assert.Equal((false, true), (buttons.Value, entry.HasSpellSelected));
        Assert.Equal(("Boule de feu", true), (entry.ShortSummary, entry.IsFullyResolved));
    }

    /// <summary>« (−1) » : seulement pour le sort que le sorcier connaissait déjà.</summary>
    [Fact]
    public void Spell_MarkedOnlyWhenAlreadyKnown()
    {
        var entry = WizardEntry(Fireball, Shield);
        entry.ManualRoll = "4";

        entry.SelectedSpell = Fireball;
        Assert.Equal("Boule de feu (−1)", entry.ShortSummary);

        entry.SelectedSpell = new Spell { Id = 72, Name = "Éclair" };
        Assert.Equal("Éclair", entry.ShortSummary);
    }

    [Fact]
    public void RollChanged_ForgetsTheSkillAndTheSpell()
    {
        var withSkill = WizardEntry();
        withSkill.ManualRoll = "4";
        withSkill.SelectedSkills.Add(Dodge);
        var withSpell = WizardEntry();
        withSpell.ManualRoll = "4";
        withSpell.SelectedSpell = Fireball;

        withSkill.ManualRoll = "5";
        withSpell.ManualRoll = "5";

        Assert.Empty(withSkill.SelectedSkills);
        Assert.Null(withSpell.SelectedSpell);
        Assert.False(withSkill.IsFullyResolved || withSpell.IsFullyResolved);
    }

    // --- Sort du nouveau chef ---------------------------------------------------------------------------------------

    private static AdvanceRollEntry SuccessorEntry() =>
        new(Loc, 1, isHero: true, new Warrior { Id = 24, Name = "Otto", IsHero = true }, new ObservableCollection<AdvanceRollEntry>())
        {
            OffersSuccessorSpell = true,
        };

    [Fact]
    public void SuccessorSpell_ReplacesTheRoll_UntilUndone()
    {
        var entry = SuccessorEntry();
        var button = new Displayed<bool>(entry, nameof(entry.ShowSuccessorSpellButton), () => entry.ShowSuccessorSpellButton);
        Assert.True(button.Value);

        entry.ChooseSuccessorSpell(Fireball);

        Assert.Equal((false, true, true), (button.Value, entry.IsSuccessorSpellChoice, entry.IsFullyResolved));
        Assert.Equal(("Sort au choix (nouveau chef)", "Boule de feu"), (entry.ResultText, entry.ShortSummary));

        entry.ClearSuccessorSpell();

        Assert.Equal((true, false, false), (button.Value, entry.IsSuccessorSpellChoice, entry.IsFullyResolved));
        Assert.Equal(("", "", (Spell?)null), (entry.ResultText, entry.ShortSummary, entry.SelectedSpell));
    }

    [Fact]
    public void SuccessorSpell_NoLongerOfferedOnceTheDiceAreRolled()
    {
        var entry = SuccessorEntry();
        var button = new Displayed<bool>(entry, nameof(entry.ShowSuccessorSpellButton), () => entry.ShowSuccessorSpellButton);

        entry.ManualRoll = "7";
        Assert.False(button.Value);

        entry.ManualRoll = "";
        Assert.True(button.Value);
    }

    [Fact]
    public void SuccessorSpell_NotOfferedToTheOthers() => Assert.False(Entry(isHero: true).ShowSuccessorSpellButton);

    [Fact]
    public void RollEnteredAfterTheSuccessorSpell_ReplacesIt()
    {
        var entry = SuccessorEntry();
        entry.ChooseSuccessorSpell(Fireball);

        entry.ManualRoll = "4";

        Assert.Equal((false, (Spell?)null, true), (entry.IsSuccessorSpellChoice, entry.SelectedSpell, entry.IsSkillResult));
    }
}

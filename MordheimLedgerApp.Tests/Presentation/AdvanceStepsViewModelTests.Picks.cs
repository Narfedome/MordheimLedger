using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Compétences et sorts choisis sur une carte Progression : ce que les sélecteurs proposent, ce qu'une annulation garde, ce que
/// les croix retirent.</summary>
public partial class AdvanceStepsViewModelTests
{
    private static readonly Spell Shield = new() { Id = 71, Name = "Bouclier", MagicSchoolId = 9 };

    /// <summary>Sorcier au premier palier franchi, « Compétence » tirée.</summary>
    private (AdvanceStepsViewModel Vm, AdvanceRollEntry Entry) OpenOnASkillResult(params Spell[] known)
    {
        var hero = Hero(experience: 5);
        hero.Spells.AddRange(known.Select(s => new WarriorSpell { Item = s }));
        var row = Row(hero, [Lore]);
        var vm = Open([row]);
        row.ExperienceGainedText = "1";
        var entry = row.AdvanceRolls.Single();
        entry.ManualRoll = "4";
        return (vm, entry);
    }

    [Fact]
    public async Task PickSkill_OneAtATime_WithTheSkillsAnItemOpens()
    {
        var hero = Hero(experience: 5);
        hero.Equipment.Add(new WarriorEquipment { Id = 1, Item = new EquipmentItem { Id = 5, Name = "Symbole", GrantsSpecificSkillOfficialId = "skill.haggle" } });
        hero.Equipment.Add(new WarriorEquipment { Id = 2, Item = new EquipmentItem { Id = 6, Name = "Relique", GrantsSpecificSkillOfficialId = "skill.unknown" } });
        var row = Row(hero, [Lore]);
        var vm = Open([row], skillIds: new Dictionary<string, int> { ["skill.haggle"] = 55 });
        row.ExperienceGainedText = "1";
        row.AdvanceRolls.Single().ManualRoll = "4";

        await vm.PickAdvanceSkillCommand.ExecuteAsync(row.AdvanceRolls.Single());

        var request = _dialogs.SkillRequests.Single();
        Assert.Equal([55], request.ExtraSkillIds);
        Assert.Equal((hero, true, true), (request.Warrior, request.SingleSelect, request.IsSpellcaster));
    }

    /// <summary>Deux Héros peuvent apprendre la même compétence dans la même Fin de partie.</summary>
    [Fact]
    public async Task PickSkill_ChosenForAnotherHero_StillOffered()
    {
        var rows = new[] { Row(Hero(id: 21)), Row(Hero(id: 23, name: "Otto")) };
        var vm = Open(rows);
        foreach (var row in rows)
        {
            row.ExperienceGainedText = "1";
            row.AdvanceRolls.Single().ManualRoll = "4";
        }
        _dialogs.PickedSkills = () => [Dodge];

        foreach (var row in rows) await vm.PickAdvanceSkillCommand.ExecuteAsync(row.AdvanceRolls.Single());

        Assert.All(_dialogs.ExcludedSkillRequests, excluded => Assert.Empty(excluded!));
        Assert.All(rows, row => Assert.Equal([Dodge], row.AdvanceRolls.Single().SelectedSkills));
    }

    /// <summary>Le promu choisit pour lui : ses listes, pas la magie du groupe.</summary>
    [Fact]
    public async Task PickSkill_ForThePromotedHero()
    {
        var row = Row(Henchmen(), [Lore]);
        var vm = Open([row]);
        var entry = RollPromotion(row);
        Promote(entry, "Otto");
        entry.NestedHeroRoll!.ManualRoll = "4";

        await vm.PickAdvanceSkillCommand.ExecuteAsync(entry.NestedHeroRoll);

        var request = _dialogs.SkillRequests.Single();
        Assert.Equal(("Otto", false), (request.Warrior!.Name, request.IsSpellcaster));
        Assert.Equal([SkillCategory.Combat, SkillCategory.Strength], request.Categories);
    }

    [Fact]
    public async Task PickSkill_ReplacesTheSpell_CancelKeepsIt()
    {
        var (vm, entry) = OpenOnASkillResult();
        _dialogs.RolledSpell = Fireball;
        await vm.PickAdvanceSpellCommand.ExecuteAsync(entry);

        await vm.PickAdvanceSkillCommand.ExecuteAsync(entry);
        Assert.Equal(Fireball, entry.SelectedSpell);

        _dialogs.PickedSkills = () => [Dodge];
        await vm.PickAdvanceSkillCommand.ExecuteAsync(entry);
        Assert.Null(entry.SelectedSpell);
        Assert.Equal([Dodge], entry.SelectedSkills);
    }

    [Fact]
    public async Task RollSpell_ReplacesTheSkill_CancelKeepsIt()
    {
        var (vm, entry) = OpenOnASkillResult();
        _dialogs.PickedSkills = () => [Dodge];
        await vm.PickAdvanceSkillCommand.ExecuteAsync(entry);

        await vm.PickAdvanceSpellCommand.ExecuteAsync(entry);
        Assert.Equal([Dodge], entry.SelectedSkills);

        _dialogs.RolledSpell = Fireball;
        await vm.PickAdvanceSpellCommand.ExecuteAsync(entry);
        Assert.Empty(entry.SelectedSkills);
        Assert.Equal(Fireball, entry.SelectedSpell);
    }

    /// <summary>La croix retire la compétence ou le sort de son jet seulement, qui le redemande.</summary>
    [Fact]
    public async Task RemoveSkillOrSpell_OnlyFromItsOwnRoll()
    {
        var rows = new[] { Row(Hero(id: 21), [Lore]), Row(Hero(id: 23, name: "Otto"), [Lore]) };
        var vm = Open(rows);
        foreach (var row in rows)
        {
            row.ExperienceGainedText = "4";
            foreach (var advance in row.AdvanceRolls) advance.ManualRoll = "4";
        }
        var (hans, otto) = (rows[0].AdvanceRolls, rows[1].AdvanceRolls);
        _dialogs.PickedSkills = () => [Dodge];
        await vm.PickAdvanceSkillCommand.ExecuteAsync(hans[0]);
        _dialogs.PickedSkills = () => [Leap];
        await vm.PickAdvanceSkillCommand.ExecuteAsync(otto[0]);
        _dialogs.RolledSpell = Fireball;
        await vm.PickAdvanceSpellCommand.ExecuteAsync(hans[1]);
        _dialogs.RolledSpell = Shield;
        await vm.PickAdvanceSpellCommand.ExecuteAsync(otto[1]);

        vm.RemoveAdvanceSkillCommand.Execute(Dodge);
        vm.RemoveAdvanceSpellCommand.Execute(Fireball);

        Assert.Empty(hans[0].SelectedSkills);
        Assert.Null(hans[1].SelectedSpell);
        Assert.False(vm.CanGoNextOnAdvance(hans));
        Assert.Equal([Leap], otto[0].SelectedSkills);
        Assert.Equal(Shield, otto[1].SelectedSpell);
        Assert.True(vm.CanGoNextOnAdvance(otto));
    }

    [Fact]
    public async Task SuccessorSpell_PickedInsteadOfTheRoll_CancelLeavesTheRoll()
    {
        var hero = Hero(experience: 5);
        hero.HasPendingSuccessorSpell = true;
        var row = Row(hero, [Lore]);
        var vm = Open([row]);
        row.ExperienceGainedText = "1";
        var entry = row.AdvanceRolls.Single();

        await vm.PickSuccessorSpellCommand.ExecuteAsync(entry);
        Assert.Equal((false, false), (entry.IsSuccessorSpellChoice, vm.CanGoNextOnAdvance(row.AdvanceRolls)));

        _dialogs.PickedSpells = () => [Fireball];
        await vm.PickSuccessorSpellCommand.ExecuteAsync(entry);
        Assert.True(vm.CanGoNextOnAdvance(row.AdvanceRolls));
        Assert.Equal([Fireball.Id], _session.Draft(DraftStage.AfterExperience).Warriors.Single().SpellIds);

        vm.ClearSuccessorSpellCommand.Execute(entry);
        Assert.Empty(_session.Draft(DraftStage.AfterExperience).Warriors.Single().SpellIds);
    }

    /// <summary>Un nouveau sort s'ajoute après ceux que le Héros connaît ; aucun ne devient plus facile.</summary>
    [Fact]
    public async Task NewSpell_AddedAfterTheKnownOnes()
    {
        var (vm, entry) = OpenOnASkillResult(Shield);
        _dialogs.RolledSpell = Fireball;

        await vm.PickAdvanceSpellCommand.ExecuteAsync(entry);

        var draft = _session.Draft(DraftStage.AfterExperience).Warriors.Single();
        Assert.Equal([Shield.Id, Fireball.Id], draft.SpellIds);
        Assert.Empty(draft.SpellDifficultyReductions);
    }

    /// <summary>Une fiche qui porte deux fois le même sort : ses réductions s'additionnent.</summary>
    [Fact]
    public void SpellCarriedTwice_ReductionsAddedUp()
    {
        var hero = Hero();
        hero.Spells.Add(new WarriorSpell { Item = Fireball, DifficultyReduction = 1 });
        hero.Spells.Add(new WarriorSpell { Item = Fireball, DifficultyReduction = 2 });
        Open([Row(hero)]);

        Assert.Equal(new Dictionary<int, int> { [Fireball.Id] = 3 },
            _session.Draft(DraftStage.AfterExperience).Warriors.Single().SpellDifficultyReductions);
    }

    // --- Lignes des Héros promus ------------------------------------------------------------------------------------

    /// <summary>La ligne du promu suit sa promotion : créée une fois, refaite avec elle, retirée avec elle. L'assistant ne relit les autres
    /// étapes que si elle a changé.</summary>
    [Fact]
    public void PromotedRow_FollowsItsPromotion()
    {
        var row = Row(Henchmen());
        var vm = Open([row]);
        Assert.False(vm.SyncPromotedHeroRows());

        var entry = RollPromotion(row);
        Promote(entry, "Otto");
        Assert.True(vm.SyncPromotedHeroRows());
        Assert.False(vm.SyncPromotedHeroRows());
        var otto = vm.PromotedHeroRows.Single();
        Assert.Equal(("Otto", 1, true), (otto.Name, otto.ExperienceGained, otto.IsPromotedHero));

        entry.ManualRoll = "11";
        Promote(entry, "Ulf");
        Assert.True(vm.SyncPromotedHeroRows());
        Assert.Equal(["Ulf"], vm.PromotedHeroRows.Select(r => r.Name));

        entry.ManualRoll = "5";
        Assert.True(vm.SyncPromotedHeroRows());
        Assert.Empty(vm.PromotedHeroRows);
    }

    /// <summary>Le promu quitte son groupe dès que ses listes sont choisies : l'étape Renvoyer ne compte plus que les deux autres.</summary>
    [Fact]
    public void Promotion_DismissStepCountsTheRemainingFigures()
    {
        var row = Row(Henchmen(headCount: 3));
        Open([row]);
        var figures = new Displayed<int>(row, nameof(row.DismissibleHeadCount), () => row.DismissibleHeadCount);
        var label = new Displayed<string>(row, nameof(row.DismissLabel), () => row.DismissLabel);
        var entry = RollPromotion(row);

        Promote(entry, "Otto");
        Assert.Equal((2, "2/2"), (figures.Value, label.Value));

        entry.ManualRoll = "5";
        Assert.Equal((3, "3/3"), (figures.Value, label.Value));
    }
}

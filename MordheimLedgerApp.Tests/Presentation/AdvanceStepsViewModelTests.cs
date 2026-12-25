using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Groupe Progression : XP pré-remplie de l'étape Expérience, jets de Progression (compétence, sort,
/// promotion) et ce qu'ils publient dans le brouillon.</summary>
[Collection(AppTextCollection.Name)]
public partial class AdvanceStepsViewModelTests
{
    private readonly Warband _warband = new() { Id = 7, Name = "Les Loups", WarbandArchetypeId = 3, Treasury = 100 };
    private readonly FakeEndOfGameDialogs _dialogs = new();
    private readonly FakeAdvanceRoster _roster = new();
    private readonly IAdvancementService _advancement;
    private readonly IWarbandService _warbands;
    private PromotionContext _promotion = new(() => 1, [SkillCategory.Combat, SkillCategory.Strength, SkillCategory.Speed]);
    private EndOfGameSession _session = null!;

    public AdvanceStepsViewModelTests()
    {
        (_advancement, _) = CallRecorder<IAdvancementService>.Create();
        (_warbands, _) = CallRecorder<IWarbandService>.Create();
    }

    private static ILocalizer Loc => AppText.Instance;

    private static Warrior Hero(int id = 21, string name = "Hans", int experience = 5, bool isLeader = false) => new()
    {
        Id = id,
        Name = name,
        IsHero = true,
        IsLeader = isLeader,
        Experience = experience,
        WeaponSkill = 4,
        MaxWeaponSkill = 6,
    };

    private static Warrior Henchmen(int id = 22, int headCount = 3, int experience = 1) => new()
    {
        Id = id,
        Name = "Gardes",
        HeadCount = headCount,
        Experience = experience,
        WeaponSkill = 3,
        MaxWeaponSkill = 6,
        Strength = 3,
        MaxStrength = 4,
    };

    private WarriorOutcomeRow Row(Warrior warrior, IEnumerable<MagicSchool>? schools = null) =>
        new(Loc, warrior, warrior.IsHero ? "Capitaine" : "Gardes", gainsExperience: true, schools, _promotion);

    private AdvanceStepsViewModel Open(IReadOnlyList<WarriorOutcomeRow> rows, int ratingBeforeGame = 0,
        IReadOnlyDictionary<string, int>? skillIds = null)
    {
        _session = new EndOfGameSession(new WarbandSnapshot(_warband.Id, _warband.Treasury, 0, new List<ReserveLine>())
        {
            Warriors = rows.Select(r => WarriorDraft.From(r.Warrior)).ToList(),
        });
        foreach (var contributor in rows.SelectMany(r => r.Contributors)) _session.Register(contributor);
        var vm = new AdvanceStepsViewModel(_session, Loc, _dialogs, _advancement, _warbands);
        vm.Load(_warband, rows, new AdvanceCatalog(_promotion, skillIds ?? new Dictionary<string, int>(), ratingBeforeGame), _roster);
        foreach (var contributor in vm.Contributors) _session.Register(contributor);
        return vm;
    }

    // --- Expérience -------------------------------------------------------------------------------------------------

    [Fact]
    public void ExperiencePrefill_SurvivalAndWinningLeader()
    {
        var text = AppText.Instance;
        var previous = text.Language;
        try
        {
            text.Language = "en";
            var leader = Row(Hero(isLeader: true));
            var henchmen = Row(Henchmen());
            var vm = Open([leader, henchmen]);
            _roster.IsVictory = true;

            vm.ApplyExperiencePrefill();

            Assert.Equal("2", leader.ExperienceGainedText);
            Assert.Equal("1", henchmen.ExperienceGainedText);
            Assert.Equal("Pre-filled: survival 1, winning leader 1.", leader.ExperiencePrefillTip);
            Assert.Equal("Pre-filled: survival 1.", henchmen.ExperiencePrefillTip);
        }
        finally
        {
            text.Language = previous;
        }
    }

    // --- Progression ------------------------------------------------------------------------------------------------

    private static readonly Skill Dodge = new() { Id = 50, Name = "Esquive", Category = SkillCategory.Speed };
    private static readonly Skill Leap = new() { Id = 51, Name = "Bond", Category = SkillCategory.Speed };

    [Fact]
    public async Task Advance_SkillAlreadyKnown_Excluded()
    {
        var hero = Hero(experience: 5);
        hero.Skills.Add(new WarriorSkill { Item = Dodge });
        var row = Row(hero);
        var vm = Open([row]);
        row.ExperienceGainedText = "4";
        Assert.Equal(2, row.AdvanceRolls.Count);
        row.AdvanceRolls[0].ManualRoll = "4";
        row.AdvanceRolls[1].ManualRoll = "4";
        _dialogs.PickedSkills = () => [Leap];

        await vm.PickAdvanceSkillCommand.ExecuteAsync(row.AdvanceRolls[0]);
        await vm.PickAdvanceSkillCommand.ExecuteAsync(row.AdvanceRolls[1]);

        Assert.Equal([Dodge.Id], _dialogs.ExcludedSkillRequests[0]!.Order());
        Assert.Equal([Dodge.Id, Leap.Id], _dialogs.ExcludedSkillRequests[1]!.Order());
        Assert.Equal([Leap], row.AdvanceRolls[0].SelectedSkills);
    }

    /// <summary>Un Héros franchit un palier à la bataille, puis un autre grâce à l'XP d'Exploration : chaque progression
    /// est appliquée une seule fois, celle de l'Exploration seulement au stade AfterExploration.</summary>
    [Fact]
    public async Task ExplorationAdvance_InDraftAfterExplorationOnce()
    {
        var row = Row(Hero(experience: 5));
        var vm = Open([row]);
        row.ExperienceGainedText = "1";
        var battleAdvance = row.AdvanceRolls.Single();
        battleAdvance.ManualRoll = "4";
        _dialogs.PickedSkills = () => [Dodge];
        await vm.PickAdvanceSkillCommand.ExecuteAsync(battleAdvance);
        row.DistributedExplorationExperience = 2;
        var explorationAdvance = row.ExplorationAdvanceRolls.Single();
        explorationAdvance.ManualRoll = "4";
        _dialogs.PickedSkills = () => [Leap];
        await vm.PickAdvanceSkillCommand.ExecuteAsync(explorationAdvance);

        Assert.Equal([Dodge.Id], _session.Draft(DraftStage.AfterExperience).Warriors.Single().SkillIds);
        Assert.Equal([Dodge.Id, Leap.Id], _session.Draft(DraftStage.AfterExploration).Warriors.Single().SkillIds);
    }

    // --- Promotion --------------------------------------------------------------------------------------------------

    /// <summary>Groupe qui franchit un palier et tire « Ce gars est doué » (10).</summary>
    private static AdvanceRollEntry RollPromotion(WarriorOutcomeRow row)
    {
        row.ExperienceGainedText = "1";
        var entry = row.AdvanceRolls.Single();
        entry.ManualRoll = "10";
        return entry;
    }

    [Fact]
    public void Promotion_HeroCapCountsPromotionsThisGame()
    {
        _promotion = new PromotionContext(() => 5, [SkillCategory.Combat, SkillCategory.Strength]);
        var first = Row(Henchmen(id: 22));
        var second = Row(Henchmen(id: 23));
        var vm = Open([first, second]);

        var accepted = RollPromotion(first);
        var refused = RollPromotion(second);

        Assert.True(accepted.CanPromote);
        Assert.False(refused.CanPromote);
        Assert.False(vm.CanGoNextOnAdvance(second.AdvanceRolls));
        Assert.Equal(Loc["EndOfGamePromotionBlockedRequired"], refused.RollError);
    }

    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée" };

    /// <summary>Nom et deux listes du promu : son jet de Héros et celui du reste du groupe apparaissent.</summary>
    private static void Promote(AdvanceRollEntry entry, string name)
    {
        entry.PromotedWarriorName = name;
        entry.SelectedPromotionCategoryLabel1 = entry.SkillCategoryOptions[0];
        entry.SelectedPromotionCategoryLabel2 = entry.SkillCategoryOptions[1];
    }

    [Fact]
    public async Task Promoted_InDraftOnce()
    {
        var group = Henchmen(headCount: 3, experience: 1);
        group.Equipment.Add(new WarriorEquipment { Id = 601, Item = Sword, Quantity = 1 });
        var row = Row(group);
        var vm = Open([row]);
        _dialogs.PickedSkills = () => [Leap];
        var entry = RollPromotion(row);
        Promote(entry, "Otto");
        entry.NestedHeroRoll!.ManualRoll = "4";
        await vm.PickAdvanceSkillCommand.ExecuteAsync(entry.NestedHeroRoll);
        entry.NestedHenchmanRoll!.ManualRoll = "5";

        // Promotion annulée puis refaite : toujours un seul promu, une seule figure de moins.
        entry.ManualRoll = "2";
        var withoutPromotion = _session.Draft(DraftStage.AfterExperience);
        entry.ManualRoll = "10";
        Promote(entry, "Otto");
        entry.NestedHeroRoll!.ManualRoll = "4";
        await vm.PickAdvanceSkillCommand.ExecuteAsync(entry.NestedHeroRoll);
        entry.NestedHenchmanRoll!.ManualRoll = "5";
        vm.SyncPromotedHeroRows();
        vm.SyncPromotedHeroRows();
        var draft = _session.Draft(DraftStage.AfterExperience);

        Assert.Equal(3, withoutPromotion.Warriors.Single().HeadCount);
        Assert.Equal(2, draft.Warriors.Count);
        var remainder = draft.Warriors.Single(w => w.WarriorId == group.Id);
        Assert.Equal(2, remainder.HeadCount);
        Assert.Equal(4, remainder.Profile.Strength);
        var promoted = draft.Warriors.Single(w => w.WarriorId != group.Id);
        Assert.Equal(1, promoted.HeadCount);
        Assert.Equal(2, promoted.Experience);
        Assert.Equal([Leap.Id], promoted.SkillIds);
        Assert.Equal((true, false), (promoted.CountsTowardHeroLimit, remainder.CountsTowardHeroLimit));
        Assert.Equal([(Sword.Id, (int?)null, 1)], promoted.Equipment);
        Assert.Equal(["Gardes", "Otto"], vm.AllOutcomeRows.Select(r => r.Name));
    }

    /// <summary>Deux groupes du même type donnent chacun un promu du même nom : la ligne de chacun mène à son guerrier du
    /// brouillon.</summary>
    [Fact]
    public void PromotedNamesakes_EachRowFindsItsDraft()
    {
        var rows = new[] { Row(Henchmen(id: 22, experience: 1)), Row(Henchmen(id: 23, experience: 4)) };
        var vm = Open(rows);
        foreach (var row in rows)
        {
            var entry = RollPromotion(row);
            Promote(entry, "Otto");
            entry.NestedHeroRoll!.ManualRoll = "5";
            entry.NestedHenchmanRoll!.ManualRoll = "5";
        }
        vm.SyncPromotedHeroRows();

        var draft = _session.Draft(DraftStage.AfterExperience);

        Assert.Equal([2, 5], vm.PromotedHeroRows.Select(r => draft.Warriors.Single(w => w.WarriorId == vm.PromotedDraftIdOf(r)).Experience));
    }

    // --- Sorts ------------------------------------------------------------------------------------------------------

    private static readonly MagicSchool Lore = new() { Id = 9, Name = "Magie Mineure" };
    private static readonly Spell Fireball = new() { Id = 70, Name = "Boule de feu", MagicSchoolId = 9 };

    [Fact]
    public async Task DuplicateSpell_DifficultyMinusOne()
    {
        var hero = Hero(experience: 5);
        hero.Spells.Add(new WarriorSpell { Item = Fireball });
        var row = Row(hero, [Lore]);
        var vm = Open([row]);
        row.ExperienceGainedText = "1";
        var entry = row.AdvanceRolls.Single();
        entry.ManualRoll = "4";
        _dialogs.RolledSpell = Fireball;

        await vm.PickAdvanceSpellCommand.ExecuteAsync(entry);

        Assert.Equal([true], _dialogs.SpellRollAllowDuplicate);
        Assert.Equal("Boule de feu (−1)", entry.ShortSummary);
        var draft = _session.Draft(DraftStage.AfterExperience).Warriors.Single();
        Assert.Equal([Fireball.Id], draft.SpellIds);
        Assert.Equal(new Dictionary<int, int> { [Fireball.Id] = 1 }, draft.SpellDifficultyReductions);
    }

    /// <summary>Un sort dont la difficulté a déjà baissé, tiré encore une fois : la réduction se cumule.</summary>
    [Fact]
    public async Task DuplicateSpell_ReductionAccumulates()
    {
        var hero = Hero(experience: 5);
        hero.Spells.Add(new WarriorSpell { Item = Fireball, DifficultyReduction = 1 });
        var row = Row(hero, [Lore]);
        var vm = Open([row]);
        row.ExperienceGainedText = "1";
        var entry = row.AdvanceRolls.Single();
        entry.ManualRoll = "4";
        _dialogs.RolledSpell = Fireball;

        await vm.PickAdvanceSpellCommand.ExecuteAsync(entry);

        Assert.Equal(new Dictionary<int, int> { [Fireball.Id] = 2 },
            _session.Draft(DraftStage.AfterExperience).Warriors.Single().SpellDifficultyReductions);
    }

    [Fact]
    public async Task Promoted_ExplorationExperienceAndAdvance_InDraftAfterExploration()
    {
        var group = Henchmen(headCount: 3, experience: 1);
        var row = Row(group);
        var vm = Open([row]);
        _dialogs.PickedSkills = () => [Leap];
        var entry = RollPromotion(row);
        Promote(entry, "Otto");
        entry.NestedHeroRoll!.ManualRoll = "5";
        entry.NestedHenchmanRoll!.ManualRoll = "5";
        vm.SyncPromotedHeroRows();
        var promotedRow = vm.PromotedHeroRows.Single();

        // XP répartie par l'Exploration : le promu franchit un palier de Héros et y prend une compétence.
        promotedRow.DistributedExplorationExperience = 3;
        Assert.True(promotedRow.HasExplorationMilestone);
        var explorationAdvance = promotedRow.ExplorationAdvanceRolls.First();
        explorationAdvance.ManualRoll = "4";
        await vm.PickAdvanceSkillCommand.ExecuteAsync(explorationAdvance);

        var afterExperience = _session.Draft(DraftStage.AfterExperience).Warriors.Single(w => w.WarriorId != group.Id);
        var afterExploration = _session.Draft(DraftStage.AfterExploration).Warriors.Single(w => w.WarriorId != group.Id);
        Assert.Equal(2, afterExperience.Experience);
        Assert.Empty(afterExperience.SkillIds);
        Assert.Equal(5, afterExploration.Experience);
        Assert.Equal([Leap.Id], afterExploration.SkillIds);
    }
}

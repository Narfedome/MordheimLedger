using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Guerriers du brouillon une fois le recrutement passé.</summary>
public partial class RecruitmentStepsViewModelTests
{
    private static readonly WarriorArchetype Captain = new() { Id = 12, Name = "Capitaine", IsHero = true, IsLeader = true, StartingExperience = 20 };

    private WarriorDraft Projected(int id, DraftStage stage = DraftStage.AfterRecruitment) =>
        _session.Draft(stage).Warriors.Single(w => w.WarriorId == id);

    private IEnumerable<WarriorDraft> CreatedWarriors => _session.Draft(DraftStage.AfterRecruitment).Warriors.Where(w => w.WarriorId < 0);

    private string[] LeaderNames => _session.Draft(DraftStage.Final).Warriors.Where(w => w.IsLeader).Select(w => w.CreationKey.Name).ToArray();

    /// <summary>Un groupe renvoyé en partie garde son équipement, qui vaut pour une figurine ; renvoyé en entier, il le rend. La Vente et
    /// la liste des chefs possibles, avant le recrutement, déduisent elles-mêmes les renvois.</summary>
    [Fact]
    public void Dismissals_Projected()
    {
        var vm = Open();
        for (var i = 0; i < 2; i++) vm.IncrementDismissCommand.Execute(_spearmen);

        Assert.Equal((WarriorStatus.Active, 1, 2), (Projected(2).Status, Projected(2).HeadCount, Projected(2).Equipment.Count));
        Assert.Equal(3, Projected(2, DraftStage.AfterSales).HeadCount);

        vm.IncrementDismissCommand.Execute(_spearmen);

        Assert.Equal((WarriorStatus.Retired, 3), (Projected(2).Status, Projected(2).HeadCount));
        Assert.Empty(Projected(2).Equipment);
        Assert.Equal(WarriorStatus.Active, Projected(1).Status);
    }

    /// <summary>Trois Lanciers à renvoyer, mais une promotion en a déjà retiré un ou les trois : Terminer s'en tient à l'effectif réel.</summary>
    [Theory]
    [InlineData(1, WarriorStatus.Retired, 2)]
    [InlineData(3, WarriorStatus.Active, 0)]
    public void Dismissals_BoundedByTheHeadCount(int gone, WarriorStatus status, int headCount)
    {
        var vm = Open();
        _session.Register(new DelegateDraftContributor(DraftStage.AfterExperience,
            draft => draft.UpdateWarrior(2, w => w with { HeadCount = w.HeadCount - gone })));
        for (var i = 0; i < 3; i++) vm.IncrementDismissCommand.Execute(_spearmen);

        Assert.Equal((status, headCount), (Projected(2).Status, Projected(2).HeadCount));
    }

    /// <summary>Un renfort, un Héros et un nouveau groupe : les recrues ont des ids provisoires dans l'ordre de leur création, du plus
    /// grand au plus petit, et partent de l'expérience de leur type.</summary>
    [Fact]
    public void Recruits_Projected()
    {
        var veteran = new WarriorArchetype { Id = 13, Name = "Vétéran", IsHero = true, StartingExperience = 8, Leadership = 7 };
        _otherTypes.Add(veteran);
        var vm = Open();
        vm.VeteranExperienceRoll = "12";
        vm.IncrementHenchmanTopUpCommand.Execute(vm.ExistingHenchmanTopUps.Single());
        var group = RecruitSpearmen(vm, 2);
        Buy(vm, group, Axe);
        var hero = RecruitHero(vm, veteran);
        hero.Name = " Gorak ";
        Buy(vm, hero, Sword);

        Assert.Equal(4, Projected(2).HeadCount);
        var created = CreatedWarriors.OrderByDescending(w => w.WarriorId).ToList();
        Assert.Equal([(13, "Gorak"), (20, "Lancier")], created.Select(w => (w.CreationKey.WarriorArchetypeId ?? 0, w.CreationKey.Name)));
        Assert.Equal([(8, 1, 7), (0, 2, 0)], created.Select(w => (w.Experience, w.HeadCount, w.Profile.Leadership)));
        Assert.Equal([(Sword.Id, (int?)null, 1)], created[0].Equipment);
        Assert.Equal([(Axe.Id, (int?)null, 1)], created[1].Equipment);
    }

    /// <summary>Un id provisoire par guerrier créé, dans l'ordre des écritures : Exploration, captifs, personnages spéciaux, Franc-Tireur, recrues. Deux
    /// guerriers de même type et de même nom sont appariés à la base dans cet ordre.</summary>
    [Fact]
    public void CreatedWarriorIds_DistinctInTheOrderOfTheWrites()
    {
        int[] ids =
        [
            CreatedWarriorDraftIds.FreeHiredSword, CreatedWarriorDraftIds.FreeHenchmen, CreatedWarriorDraftIds.CaptiveZombies,
            CreatedWarriorDraftIds.DramatisPersona(0), CreatedWarriorDraftIds.DramatisPersona(20), CreatedWarriorDraftIds.HiredSword,
            CreatedWarriorDraftIds.Recruit(0), CreatedWarriorDraftIds.Recruit(1),
        ];

        Assert.All(ids.Zip(ids.Skip(1)), pair => Assert.True(pair.First > pair.Second, $"{pair.First} puis {pair.Second}"));
        Assert.All(ids, id => Assert.True(id < -1000, $"{id} : place des promus"));
    }

    /// <summary>Réallouer change l'équipement d'une recrue après son recrutement : c'est celui-là que Terminer écrit, au prix du
    /// premier.</summary>
    [Fact]
    public void Recruits_ProjectedWithTheirFinalEquipment()
    {
        var vm = Open();
        var hero = RecruitHero(vm, Champion);
        var bought = Buy(vm, hero, Sword);
        _recruitedWith = _ => [bought];

        hero.Equipment.Clear();

        Assert.Empty(CreatedWarriors.Single().Equipment);
        Assert.Equal(155, FinalTreasury);
    }

    /// <summary>Deux groupes de même type et de même nom : l'ordre des ids provisoires les distingue.</summary>
    [Fact]
    public void Recruits_TwoGroups_InCreationOrder()
    {
        var vm = Open();
        var group = RecruitSpearmen(vm, 3);
        _dialogs.PromptAnswer = "1";
        vm.SplitHenchmanGroupDraftCommand.Execute(group);

        var created = CreatedWarriors.ToList();
        Assert.Equal([2, 1], created.Select(w => w.HeadCount));
        Assert.True(created[0].WarriorId > created[1].WarriorId, $"{created[0].WarriorId} puis {created[1].WarriorId}");
    }

    /// <summary>Un chef racheté reprend la tête au Héros qui menait la bande ; la mort d'un autre guerrier n'y change rien.</summary>
    [Fact]
    public void RehiredLeader_TakesOver()
    {
        _karl.Warrior.IsLeader = true;
        _otherTypes.Add(Captain);
        var vm = Open();

        RecruitHero(vm, Champion);
        Assert.Equal(["Karl"], LeaderNames);

        RecruitHero(vm, Captain);
        KillSpearmen(3);
        Assert.Equal(["Capitaine"], LeaderNames);
    }

    /// <summary>Le chef dévoré dans la Fosse ne perd pas la règle Chef : il n'y a plus qu'un chef vivant, la recrue. De même s'il a été
    /// renvoyé.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RehiredLeader_NobodyToReplace(bool isDismissed)
    {
        _karl.Warrior.IsLeader = true;
        _otherTypes.Add(Captain);
        var vm = Open();
        RecruitHero(vm, Captain);

        if (isDismissed) _karl.IsDismissed = true;
        else _karl.IsKilledByExploration = true;

        Assert.Equal(["Karl", "Capitaine"], LeaderNames);
    }
}

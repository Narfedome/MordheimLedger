using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Jet des vétérans et renfort des groupes de la bande.</summary>
public partial class RecruitmentStepsViewModelTests
{
    [Fact]
    public void AvailableVeterans_WithoutRoll_BlocksNext()
    {
        var vm = Open();

        Assert.False(vm.CanGoNext(StepKind.AvailableVeterans));
        Assert.Equal("Jet requis avant de continuer.", vm.VeteranExperienceRollError);

        vm.VeteranExperienceRoll = "6";
        Assert.Null(vm.VeteranExperienceRollError);
        Assert.True(vm.CanGoNext(StepKind.AvailableVeterans));
    }

    [Fact]
    public void AvailableVeterans_AutoRoll_IsTwoDice()
    {
        var vm = Open();

        vm.AutoRollVeteranExperienceCommand.Execute(null);

        Assert.InRange(int.Parse(vm.VeteranExperienceRoll!), 2, 12);
    }

    /// <summary>Un jet de 5 paie deux recrues à 2 XP, pas trois.</summary>
    [Fact]
    public void TopUp_BeyondTheVeteranBudget_Refused()
    {
        var vm = Open();
        vm.VeteranExperienceRoll = "5";
        var topUp = vm.ExistingHenchmanTopUps.Single();
        var log = new PropertyChangedLog(vm);

        for (var i = 0; i < 3; i++) vm.IncrementHenchmanTopUpCommand.Execute(topUp);

        Assert.Equal((2, 1), (topUp.AddCount, vm.RemainingVeteranBudget));
        Assert.StartsWith("Budget de vétérans disponibles : 1 XP", vm.RecruitHenchmenExistingHintDisplay);
        Assert.True(log.Raised(nameof(vm.RecruitHenchmenExistingHintDisplay)));

        vm.DecrementHenchmanTopUpCommand.Execute(topUp);
        Assert.Equal((1, 3), (topUp.AddCount, vm.RemainingVeteranBudget));
    }

    [Fact]
    public void TopUp_NothingAdded_CannotGoBelowZero()
    {
        var vm = Open();
        var topUp = vm.ExistingHenchmanTopUps.Single();

        vm.DecrementHenchmanTopUpCommand.Execute(topUp);

        Assert.Equal((0, 0), (topUp.AddCount, topUp.Breakdown.Total));
    }

    /// <summary>Bande de 4 pour un maximum de 5.</summary>
    [Fact]
    public void TopUp_BeyondTheWarbandMaximum_Refused()
    {
        _warbandArchetype.MaxWarriors = 5;
        var vm = Open();
        vm.VeteranExperienceRoll = "12";
        var topUp = vm.ExistingHenchmanTopUps.Single();

        vm.IncrementHenchmanTopUpCommand.Execute(topUp);
        vm.IncrementHenchmanTopUpCommand.Execute(topUp);

        Assert.Equal((1, "5/5"), (topUp.AddCount, vm.RecruitmentRosterCountDisplay));
    }

    /// <summary>Quatre Lanciers au plus : le prisonnier rallié à l'Exploration est le quatrième.</summary>
    [Fact]
    public void TopUp_BeyondTheTypeMaximum_Refused()
    {
        _spearmanMaxCount = 4;
        _roster.Joined[Spearman.Id] = 1;
        var vm = Open();
        vm.VeteranExperienceRoll = "12";
        var topUp = vm.ExistingHenchmanTopUps.Single();

        vm.IncrementHenchmanTopUpCommand.Execute(topUp);

        Assert.Equal((0, "4/4", "5/15"), (topUp.AddCount, topUp.CountDisplay, vm.RecruitmentRosterCountDisplay));
    }

    /// <summary>Une deuxième dague par figurine se paie, comptée sur toutes les lignes de dagues du groupe ; une dague en Gromril
    /// n'est jamais la gratuite.</summary>
    [Fact]
    public void TopUp_OnlyTheFirstDaggerIsFree()
    {
        _spearmen.Warrior.Equipment =
        [
            new WarriorEquipment { Id = 21, Item = Dagger, Quantity = 1 },
            new WarriorEquipment { Id = 22, Item = Dagger, Quantity = 1 },
            new WarriorEquipment { Id = 23, Item = Dagger, MaterialRule = Gromril, Quantity = 1 },
        ];
        var vm = Open();
        vm.VeteranExperienceRoll = "12";
        var topUp = vm.ExistingHenchmanTopUps.Single();

        vm.IncrementHenchmanTopUpCommand.Execute(topUp);

        Assert.Equal(
            [new HenchmanEquipmentCostLine("Dague", 1, 0, 0), new HenchmanEquipmentCostLine("Dague", 1, 2, 0), new HenchmanEquipmentCostLine("Dague (G)", 1, 8, 0)],
            topUp.Breakdown.EquipmentLines);
    }

    /// <summary>Deux groupes et une seule épée en réserve : le premier la prend.</summary>
    [Fact]
    public void TopUp_TwoGroups_ShareTheReserveInOrder()
    {
        var pikes = Row(new Warrior
        {
            Id = 3,
            Name = "Piques",
            WarriorArchetypeId = Spearman.Id,
            HeadCount = 1,
            Equipment = [new WarriorEquipment { Id = 31, Item = Sword, Quantity = 1 }],
        });
        _rows.Add(pikes);
        var vm = Open(200, InReserve(Sword, 1, sourceId: 11));
        vm.VeteranExperienceRoll = "12";
        var (lances, second) = (vm.ExistingHenchmanTopUps[0], vm.ExistingHenchmanTopUps[1]);

        vm.IncrementHenchmanTopUpCommand.Execute(second);
        Assert.Equal(25, second.Breakdown.Total);

        vm.IncrementHenchmanTopUpCommand.Execute(lances);
        Assert.Equal((29, 35), (lances.Breakdown.Total, second.Breakdown.Total));
        Assert.Equal(136, FinalTreasury);
    }

    [Fact]
    public void TopUp_TreasuryOverspent_BlocksNext()
    {
        var vm = Open(treasury: 30);
        vm.VeteranExperienceRoll = "12";
        Assert.True(vm.CanGoNext(StepKind.RecruitVeteranTopUp));

        vm.IncrementHenchmanTopUpCommand.Execute(vm.ExistingHenchmanTopUps.Single());

        // 25 de recrutement, 10 d'épée, 4 d'expérience.
        Assert.Equal((-9, true), (FinalTreasury, vm.IsTreasuryBlocked));
        Assert.False(vm.CanGoNext(StepKind.RecruitVeteranTopUp));
    }

    /// <summary>Le groupe anéanti perd son renfort, et ne peut plus en recevoir ; revenu à la vie par Précédent, il est
    /// renforçable, sans recrue.</summary>
    [Fact]
    public void TopUp_GroupWipedOut_Cancelled()
    {
        var vm = Open();
        vm.VeteranExperienceRoll = "12";
        var topUp = vm.ExistingHenchmanTopUps.Single();
        vm.IncrementHenchmanTopUpCommand.Execute(topUp);
        Assert.Equal("5/15", vm.RecruitmentRosterCountDisplay);

        KillSpearmen(3);

        Assert.Equal((0, false), (topUp.AddCount, vm.HasExistingHenchmanGroups));
        Assert.Equal((200, "1/15", 12), (FinalTreasury, vm.RecruitmentRosterCountDisplay, vm.RemainingVeteranBudget));
        vm.IncrementHenchmanTopUpCommand.Execute(topUp);
        Assert.Equal(0, topUp.AddCount);

        _spearmen.OutOfActionCount = 0;
        Assert.Equal((0, "3/∞", true), (topUp.AddCount, topUp.CountDisplay, vm.HasExistingHenchmanGroups));
    }

    /// <summary>Figurines mortes sur leur D6 de Blessure.</summary>
    private void KillSpearmen(int count)
    {
        _spearmen.OutOfActionCount = count;
        foreach (var figure in _spearmen.FigureInjuryRolls) figure.ManualRoll = "1";
    }

    [Fact]
    public void RefreshRoster_AnnouncesTheLivingGroups()
    {
        var vm = Open();
        var log = new PropertyChangedLog(vm);

        vm.RefreshRoster();

        Assert.True(log.Raised(nameof(vm.LivingHenchmanTopUps)));
        Assert.True(log.Raised(nameof(vm.HasExistingHenchmanGroups)));
        Assert.True(log.Raised(nameof(vm.DismissibleWarriorRows)));
    }
}

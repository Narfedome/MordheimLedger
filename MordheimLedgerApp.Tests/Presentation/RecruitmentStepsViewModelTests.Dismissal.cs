using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Étape Renvoyer.</summary>
public partial class RecruitmentStepsViewModelTests
{
    /// <summary>Karl et deux des trois Lanciers rendent leurs épées, celle en Gromril à part ; une valeur trouvée suit l'objet.</summary>
    [Fact]
    public void Dismissed_EquipmentToReserve()
    {
        _karl.Warrior.Equipment =
        [
            new WarriorEquipment { Id = 11, Item = Sword, Quantity = 1 },
            new WarriorEquipment { Id = 12, Item = Sword, MaterialRule = Gromril, Quantity = 1, FoundValueOverride = 25 },
        ];
        var vm = Open();
        var log = new PropertyChangedLog(vm);

        _karl.IsDismissed = true;
        vm.IncrementDismissCommand.Execute(_spearmen);
        vm.IncrementDismissCommand.Execute(_spearmen);

        Assert.Equal(["Épée x3", "Épée (G)", "Dague x2"], vm.RecoveredDismissedEquipmentChips.Select(c => c.Name));
        Assert.True(log.Raised(nameof(vm.RecoveredDismissedEquipmentChips)));
        var reserve = _session.Draft(DraftStage.BeforeSales).Reserve.Lines;
        Assert.Equal([("Épée", 3, (int?)null), ("Épée", 1, 25), ("Dague", 2, null)], reserve.Select(l => (l.Item.Name, l.Quantity, l.FoundValueOverride)));
        Assert.All(reserve, l => Assert.Equal(ReserveLineOrigin.Dismissal, l.Origin));
        // Leur place se libère.
        Assert.Equal("1/15", vm.RecruitmentRosterCountDisplay);
        Assert.Equal("0/2", RowOf(vm, Champion).CountDisplay);
        Assert.Equal("1/∞", vm.ExistingHenchmanTopUps.Single().CountDisplay);
    }

    [Fact]
    public void Dismiss_StaysWithinTheSurvivors()
    {
        var vm = Open();
        KillSpearmen(1);

        for (var i = 0; i < 4; i++) vm.IncrementDismissCommand.Execute(_spearmen);
        Assert.Equal((2, "0/2"), (_spearmen.DismissCount, _spearmen.DismissLabel));

        for (var i = 0; i < 3; i++) vm.DecrementDismissCommand.Execute(_spearmen);
        Assert.Equal((0, "2/2"), (_spearmen.DismissCount, _spearmen.DismissLabel));
    }

    /// <summary>Dépouillé (36) : il n'a plus rien à rendre.</summary>
    [Fact]
    public void Dismissed_RobbedHero_GivesNothingBack()
    {
        _karl.Warrior.Equipment = [new WarriorEquipment { Id = 11, Item = Sword, Quantity = 1 }];
        var vm = Open();
        _karl.IsOutOfAction = true;
        _karl.ManualRoll = "36";

        _karl.IsDismissed = true;

        Assert.Empty(vm.RecoveredDismissedEquipmentChips);
        Assert.Empty(_session.Draft(DraftStage.BeforeSales).Reserve.Lines);
    }

    /// <summary>L'épée d'un renvoyé équipe la recrue du groupe.</summary>
    [Fact]
    public void Dismissed_Equipment_ServesTheTopUps()
    {
        _karl.Warrior.Equipment = [new WarriorEquipment { Id = 11, Item = Sword, Quantity = 1 }];
        var vm = Open();
        vm.VeteranExperienceRoll = "12";
        var topUp = vm.ExistingHenchmanTopUps.Single();
        vm.IncrementHenchmanTopUpCommand.Execute(topUp);
        Assert.Equal(39, topUp.Breakdown.Total);
        var treasuryRefreshes = 0;
        _session.PropertyChanged += (_, _) => treasuryRefreshes++;

        _karl.IsDismissed = true;

        Assert.Equal((29, 1), (topUp.Breakdown.Total, topUp.Breakdown.StashItemsUsed));
        Assert.True(treasuryRefreshes > 0);
    }

    /// <summary>Un groupe renvoyé en entier n'est plus renforcé : ni proposé, ni compté, ni payé. Son renfort revient avec lui si le
    /// renvoi est annulé en partie, équipé de ce que les deux autres ont rendu.</summary>
    [Fact]
    public void TopUp_GroupFullyDismissed_IgnoredNotErased()
    {
        var vm = Open();
        vm.VeteranExperienceRoll = "12";
        var topUp = vm.ExistingHenchmanTopUps.Single();
        vm.IncrementHenchmanTopUpCommand.Execute(topUp);
        var log = new PropertyChangedLog(vm);

        for (var i = 0; i < 3; i++) vm.IncrementDismissCommand.Execute(_spearmen);

        Assert.Equal((false, 200, 12, "1/15"),
            (vm.HasExistingHenchmanGroups, FinalTreasury, vm.RemainingVeteranBudget, vm.RecruitmentRosterCountDisplay));
        Assert.Empty(vm.CurrentDecisions().TopUps);
        Assert.Equal((WarriorStatus.Retired, 3), (Projected(2).Status, Projected(2).HeadCount));
        Assert.Equal((2, 1), (_session.Draft(DraftStage.Final).Reserve.Lines.Count, topUp.AddCount));
        Assert.True(log.Raised(nameof(vm.LivingHenchmanTopUps)));
        Assert.True(log.Raised(nameof(vm.HasExistingHenchmanGroups)));
        Assert.True(log.Raised(nameof(vm.RemainingVeteranBudget)));
        vm.IncrementHenchmanTopUpCommand.Execute(topUp);
        Assert.Equal(1, topUp.AddCount);

        vm.DecrementDismissCommand.Execute(_spearmen);

        Assert.Equal((true, 171, 10, "3/15"),
            (vm.HasExistingHenchmanGroups, FinalTreasury, vm.RemainingVeteranBudget, vm.RecruitmentRosterCountDisplay));
        Assert.Equal((WarriorStatus.Active, 2), (Projected(2).Status, Projected(2).HeadCount));
    }

    /// <summary>L'effectif réel décide, promotion et recrues de l'Exploration comprises : un promu parti, renvoyer les deux autres vide
    /// le groupe ; un prisonnier arrivé, il survit au renvoi des trois.</summary>
    [Theory]
    [InlineData(-1, 2, false)]
    [InlineData(1, 3, true)]
    public void TopUp_FollowsTheActualHeadCount(int change, int dismissed, bool canBeReinforced)
    {
        var vm = Open();
        _session.Register(new DelegateDraftContributor(DraftStage.AfterExperience,
            draft => draft.UpdateWarrior(2, w => w with { HeadCount = w.HeadCount + change })));

        for (var i = 0; i < dismissed; i++) vm.IncrementDismissCommand.Execute(_spearmen);

        Assert.Equal(canBeReinforced, vm.HasExistingHenchmanGroups);
    }

    /// <summary>L'épée des Lanciers s'est perdue dans la bataille, coché après le renvoi : les puces se relisent sans elle.</summary>
    [Fact]
    public void Dismissed_ConsumedItem_ChipsReadAgain()
    {
        var vm = Open();
        var lost = false;
        _session.Register(new DelegateDraftContributor(DraftStage.AfterInjuries, draft =>
        {
            if (lost) draft.ConsumedCopies[21] = 1;
        }));
        vm.IncrementDismissCommand.Execute(_spearmen);
        Assert.Equal(["Épée", "Dague"], vm.RecoveredDismissedEquipmentChips.Select(c => c.Name));
        var log = new PropertyChangedLog(vm);

        lost = true;
        _session.NotifyDecisionsChanged();

        Assert.True(log.Raised(nameof(vm.RecoveredDismissedEquipmentChips)));
        Assert.Equal(["Dague"], vm.RecoveredDismissedEquipmentChips.Select(c => c.Name));
    }

    /// <summary>Un des trois Lanciers est devenu Héros : il en reste deux à renvoyer, et le promu garde sa place dans la bande.</summary>
    [Fact]
    public async Task Dismissed_GroupWithAPromotedFigure()
    {
        _rosterCalls.Returns(nameof(IRosterChangeService.DismissAsync), true);
        _spearmen.Warrior.Experience = 1;
        var vm = Open();
        _spearmen.ExperienceGainedText = "1";
        var promotion = _spearmen.AdvanceRolls.Single();
        promotion.ManualRoll = "10";
        promotion.SelectedPromotionCategoryLabel1 = promotion.SkillCategoryOptions[0];
        promotion.SelectedPromotionCategoryLabel2 = promotion.SkillCategoryOptions[1];

        vm.IncrementDismissCommand.Execute(_spearmen);
        Assert.Equal(["Lances : 1 figurine(s) sur 2 renvoyée(s), leur équipement rejoint la réserve."], (await SaveAsync(vm, SaveStepName.Dismissals)).Sentences);

        for (var i = 0; i < 2; i++) vm.IncrementDismissCommand.Execute(_spearmen);

        Assert.Equal((2, "0/2"), (_spearmen.DismissCount, _spearmen.DismissLabel));
        Assert.Equal(["Épée x2", "Dague x2"], vm.RecoveredDismissedEquipmentChips.Select(c => c.Name));
        // Karl et le promu.
        Assert.Equal("2/15", vm.RecruitmentRosterCountDisplay);
        Assert.Equal(["Lances a été renvoyé, son équipement rejoint la réserve."], (await SaveAsync(vm, SaveStepName.Dismissals)).Sentences);
    }

    /// <summary>Francs-Tireurs et Dramatis Personae ont leur propre renvoi, un mort n'en a plus.</summary>
    [Fact]
    public void DismissibleWarriors_WithoutHiredSwordsNorTheDead()
    {
        _rows.Add(Row(new Warrior { Id = 8, Name = "Ogre", IsHero = true, HiredSwordId = 4 }));
        var vm = Open();
        Assert.Equal([_karl, _spearmen], vm.DismissibleWarriorRows);

        _karl.IsKilledInDuel = true;

        Assert.Equal([_spearmen], vm.DismissibleWarriorRows);
    }

    [Fact]
    public void ShowDismissedEquipmentDetail_OpensTheItem()
    {
        _karl.Warrior.Equipment = [new WarriorEquipment { Id = 11, Item = Sword, Quantity = 1 }];
        var vm = Open();
        _karl.IsDismissed = true;

        vm.ShowDismissedEquipmentDetailCommand.Execute(vm.RecoveredDismissedEquipmentChips.Single());

        Assert.Equal([Sword], _dialogs.ShownDetails);
    }
}

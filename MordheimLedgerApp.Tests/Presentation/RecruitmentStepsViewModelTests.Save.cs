using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Écritures de Terminer.</summary>
public partial class RecruitmentStepsViewModelTests
{
    private async Task<SaveContext> SaveAsync(RecruitmentStepsViewModel vm, params SaveStepName[] names)
    {
        var context = new SaveContext
        {
            Language = "fr",
            FinalDraft = _session.Draft(DraftStage.Final),
            Recruitment = vm.CurrentDecisions(),
        };
        foreach (var name in names) await vm.SaveSteps.Single(s => s.Name == name).RunAsync(context);
        return context;
    }

    private List<int> TreasuryChanges() => _rosterCalls.CallsTo(nameof(IRosterChangeService.AdjustTreasuryAsync)).Select(args => (int)args[1]!).ToList();

    [Fact]
    public void SaveSteps_InTheBookOrder() => Assert.Equal(
        [SaveStepName.AvailableVeterans, SaveStepName.Dismissals, SaveStepName.LeaderSuccession, SaveStepName.Recruitment,
            SaveStepName.HenchmanRecruitment, SaveStepName.RehiredLeader, SaveStepName.ArchiveWarband],
        Open().SaveSteps.Select(s => s.Name));

    [Theory]
    [InlineData("7", "Vétérans disponibles ce jour pour renforcer les groupes d'Hommes de main : 7 PX (non cumulables).")]
    [InlineData(null, null)]
    public async Task AvailableVeterans_OnlyInTheHistory(string? roll, string? sentence)
    {
        var vm = Open();
        vm.VeteranExperienceRoll = roll;

        var context = await SaveAsync(vm, SaveStepName.AvailableVeterans);

        Assert.Equal(sentence is null ? [] : [sentence], context.Sentences);
        Assert.Empty(_rosterCalls.Calls);
    }

    [Fact]
    public async Task Dismissals_PartialGroupThenWholeWarrior()
    {
        _rosterCalls.Returns(nameof(IRosterChangeService.DismissAsync), true);
        var vm = Open();
        _karl.IsDismissed = true;
        vm.IncrementDismissCommand.Execute(_spearmen);

        var context = await SaveAsync(vm, SaveStepName.Dismissals);

        Assert.Equal([(_karl.Warrior, 1), (_spearmen.Warrior, 1)],
            _rosterCalls.CallsTo(nameof(IRosterChangeService.DismissAsync)).Select(args => ((Warrior)args[0]!, (int)args[1]!)));
        Assert.Equal(["Karl a été renvoyé, son équipement rejoint la réserve.",
            "Lances : 1 figurine(s) sur 3 renvoyée(s), leur équipement rejoint la réserve."], context.Sentences);
    }

    /// <summary>Le service n'a renvoyé personne : rien dans l'Historique.</summary>
    [Fact]
    public async Task Dismissals_NobodyLeft_NoSentence()
    {
        var vm = Open();
        _karl.IsDismissed = true;

        Assert.Empty((await SaveAsync(vm, SaveStepName.Dismissals)).Sentences);
    }

    /// <summary>Un Mutant à 25 CO, avec un Tentacule à 35 CO et une épée à 10 CO.</summary>
    [Fact]
    public async Task Heroes_RecruitedThenPaidOnce()
    {
        var vm = Open(300, InReserve(Axe, 1, sourceId: 13));
        var mutant = RecruitHero(vm, Mutant);
        mutant.Name = " Gorak ";
        Mutate(vm, mutant, Tentacle);
        Buy(vm, mutant, Sword);
        Buy(vm, RecruitHero(vm, Champion), Axe);

        var context = await SaveAsync(vm, SaveStepName.Recruitment);

        Assert.Equal(["RecruitAsync", "RecruitAsync", "AdjustTreasuryAsync"], _rosterCalls.Calls.Select(c => c.Method));
        var drafts = _rosterCalls.CallsTo(nameof(IRosterChangeService.RecruitAsync)).Select(args => (RecruitDraft)args[1]!).ToList();
        Assert.Equal([("Champion", 1), ("Gorak", 1)], drafts.Select(d => (d.Name, d.HeadCount)));
        Assert.Equal([Axe], drafts[0].Equipment.Select(e => e.Item));
        Assert.Equal([Tentacle], drafts[1].Mutations);
        Assert.Equal([-105], TreasuryChanges());
        Assert.Equal(["Champion le Champion rejoint la bande (recrutement).", "Gorak le Mutant rejoint la bande (recrutement)."], context.Sentences);
    }

    /// <summary>Le renfort d'abord, puis le nouveau groupe, son équipement par figurine ; tout payé en une fois : 39 CO, puis
    /// 2 × (25 + 5) CO.</summary>
    [Fact]
    public async Task Henchmen_TopUpsThenNewGroups()
    {
        var vm = Open();
        vm.VeteranExperienceRoll = "12";
        vm.IncrementHenchmanTopUpCommand.Execute(vm.ExistingHenchmanTopUps.Single());
        Buy(vm, RecruitSpearmen(vm, 2), Axe);

        var context = await SaveAsync(vm, SaveStepName.HenchmanRecruitment);

        Assert.Equal(["TopUpAsync", "RecruitAsync", "AdjustTreasuryAsync"], _rosterCalls.Calls.Select(c => c.Method));
        Assert.Equal([_spearmen.Warrior, 1], _rosterCalls.Calls[0].Args);
        var draft = (RecruitDraft)_rosterCalls.Calls[1].Args[1]!;
        Assert.Equal(("Lancier", 2), (draft.Name, draft.HeadCount));
        Assert.Equal([Axe], draft.Equipment.Select(e => e.Item));
        Assert.Equal([-99], TreasuryChanges());
        Assert.Equal(["1 recrue(s) supplémentaire(s) ajoutée(s) au groupe Lances.", "Lancier le Lancier rejoint la bande (recrutement)."], context.Sentences);
    }

    /// <summary>L'XP de la partie, écrite sur le guerrier avant le recrutement, ne doit pas renchérir le renfort : coût et réserve sont
    /// ceux d'avant la première écriture.</summary>
    [Fact]
    public async Task Decisions_FrozenBeforeTheFirstWrite()
    {
        _karl.Warrior.Equipment = [new WarriorEquipment { Id = 11, Item = Axe, Quantity = 1 }];
        var vm = Open();
        vm.VeteranExperienceRoll = "12";
        vm.IncrementHenchmanTopUpCommand.Execute(vm.ExistingHenchmanTopUps.Single());
        _karl.IsDismissed = true;
        Buy(vm, RecruitSpearmen(vm, 1), Axe);
        var context = new SaveContext { Language = "fr", FinalDraft = _session.Draft(DraftStage.Final), Recruitment = vm.CurrentDecisions() };

        _spearmen.Warrior.Experience = 9;
        _karl.Warrior.Equipment.Clear();
        await vm.SaveSteps.Single(s => s.Name == SaveStepName.HenchmanRecruitment).RunAsync(context);

        Assert.Equal([-64], TreasuryChanges());
    }
}

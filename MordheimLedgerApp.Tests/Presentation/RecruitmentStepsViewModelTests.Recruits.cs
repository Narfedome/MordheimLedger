using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Héros et nouveaux groupes d'Hommes de main : effectif, noms, équipement et mutations.</summary>
public partial class RecruitmentStepsViewModelTests
{
    private static readonly EquipmentItem Axe = new() { Id = 3, Name = "Hache", Cost = 5, Category = EquipmentCategory.MeleeWeapon };
    private static readonly Mutation Tentacle = new() { Id = 60, Name = "Tentacule", Cost = 35 };
    private static readonly Mutation Claw = new() { Id = 61, Name = "Pince", Cost = 50 };

    private static WarriorNameSlot RecruitHero(RecruitmentStepsViewModel vm, WarriorArchetype archetype)
    {
        var row = RowOf(vm, archetype);
        vm.IncrementRecruitCommand.Execute(row);
        return row.NameSlots[^1];
    }

    private static HenchmanGroupDraft RecruitSpearmen(RecruitmentStepsViewModel vm, int count)
    {
        var row = RowOf(vm, Spearman);
        for (var i = 0; i < count; i++) vm.IncrementHenchmanGroupCommand.Execute(row);
        return row.HenchmanGroupDrafts.Single();
    }

    private EquipmentPick Buy(RecruitmentStepsViewModel vm, RecruitSlot recruit, EquipmentItem item)
    {
        _dialogs.PickedEquipment = () => [item];
        vm.AddRecruitEquipmentCommand.Execute(recruit);
        return recruit.Equipment[^1];
    }

    private void Mutate(RecruitmentStepsViewModel vm, RecruitSlot recruit, params Mutation[] mutations)
    {
        _dialogs.PickedMutations = mutations;
        vm.AddRecruitMutationCommand.Execute(recruit);
    }

    // --- Effectif -----------------------------------------------------------------------------------------------------

    /// <summary>Chaque recrue naît avec un nom proposé ; à deux, les étiquettes se numérotent.</summary>
    [Fact]
    public void Heroes_RecruitedAndNumbered()
    {
        _karl.Warrior.WarriorArchetypeId = null;
        var vm = Open();
        var row = RowOf(vm, Champion);
        var log = new PropertyChangedLog(vm);

        var first = RecruitHero(vm, Champion);
        Assert.Equal(("Champion", "Champion"), (first.Name, first.ArchetypeLabel));
        var second = RecruitHero(vm, Champion);

        Assert.Equal(["Champion 1", "Champion 2"], row.NameSlots.Select(s => s.ArchetypeLabel));
        Assert.Equal("Champion 2", second.Name);
        Assert.Equal((130, "6/15"), (FinalTreasury, vm.RecruitmentRosterCountDisplay));
        Assert.Equal([row], vm.RecruitedHeroRows);
        Assert.True(log.Raised(nameof(vm.RecruitedHeroRows)) && log.Raised(nameof(vm.RecruitedHenchmanRows)));

        vm.DecrementRecruitCommand.Execute(row);
        Assert.Equal(["Champion"], row.NameSlots.Select(s => s.ArchetypeLabel));
        vm.DecrementRecruitCommand.Execute(row);
        vm.DecrementRecruitCommand.Execute(row);
        Assert.Equal((0, 200), (row.Count, FinalTreasury));
        Assert.Empty(vm.RecruitedHeroRows);
    }

    /// <summary>Karl est déjà un des deux Champions permis.</summary>
    [Fact]
    public void Heroes_BeyondTheTypeMaximum_Refused()
    {
        var vm = Open();
        var row = RowOf(vm, Champion);
        Assert.Equal("1/2", row.CountDisplay);

        vm.IncrementRecruitCommand.Execute(row);
        vm.IncrementRecruitCommand.Execute(row);

        Assert.Equal((1, "2/2", false), (row.Count, row.CountDisplay, row.CanIncrement));
        Assert.Single(row.NameSlots);
    }

    /// <summary>Les Francs-Tireurs ne comptent pas dans le maximum de la bande, un malade resté au camp si.</summary>
    [Fact]
    public void Recruits_BeyondTheWarbandMaximum_Refused()
    {
        _warbandArchetype.MaxWarriors = 6;
        _roster.ActiveWarriors.Add(new Warrior { Id = 9, Name = "Malade", IsHero = true, WarriorArchetypeId = Mutant.Id });
        _roster.ActiveWarriors.Add(new Warrior { Id = 8, Name = "Ogre", IsHero = true, HiredSwordId = 4 });
        _roster.ActiveWarriors.Add(new Warrior { Id = 7, Name = "Johann", IsHero = true, DramatisPersonaId = 5 });
        var vm = Open();
        Assert.Equal("5/6", vm.RecruitmentRosterCountDisplay);

        RecruitHero(vm, Mutant);
        vm.IncrementRecruitCommand.Execute(RowOf(vm, Mutant));
        vm.IncrementHenchmanGroupCommand.Execute(RowOf(vm, Spearman));

        Assert.Equal((1, 0, "6/6"), (RowOf(vm, Mutant).Count, RowOf(vm, Spearman).Count, vm.RecruitmentRosterCountDisplay));
    }

    [Fact]
    public void Recruits_BeyondTheTreasury_Refused()
    {
        var vm = Open(treasury: 40);

        RecruitHero(vm, Champion);
        vm.IncrementHenchmanGroupCommand.Execute(RowOf(vm, Spearman));

        Assert.Equal((5, 0), (FinalTreasury, RowOf(vm, Spearman).Count));
        Assert.Equal("Trésorerie restante : 5 CO", vm.RecruitmentTreasuryDisplay);
        Assert.All(vm.RecruitRows, r => Assert.False(r.CanIncrement));
    }

    /// <summary>Un achat à l'étape Achat/Vente grise le « + » des types devenus trop chers ; l'achat retiré, il revient.</summary>
    [Fact]
    public void Recruits_CanIncrementFollowsTheTreasury()
    {
        var vm = Open(treasury: 40);
        var spent = 10;
        _session.Register(new DelegateDraftContributor(DraftStage.Final,
            draft => draft.TreasuryInput = draft.TreasuryInput with { ReservePurchasesCost = spent }));

        _session.NotifyDecisionsChanged();
        Assert.Equal((30, false, true), (FinalTreasury, RowOf(vm, Champion).CanIncrement, RowOf(vm, Spearman).CanIncrement));

        spent = 0;
        _session.NotifyDecisionsChanged();
        Assert.Equal((40, true, true), (FinalTreasury, RowOf(vm, Champion).CanIncrement, RowOf(vm, Spearman).CanIncrement));
    }

    [Fact]
    public void Henchmen_OneGroupPerType()
    {
        var vm = Open();
        var row = RowOf(vm, Spearman);

        var group = RecruitSpearmen(vm, 2);

        Assert.Equal(("Lancier", 2, 150), (group.Name, group.Count, FinalTreasury));
        Assert.Equal([row], vm.RecruitedHenchmanRows);

        vm.DecrementHenchmanGroupCommand.Execute(row);
        Assert.Equal(1, group.Count);
        vm.DecrementHenchmanGroupCommand.Execute(row);
        vm.DecrementHenchmanGroupCommand.Execute(row);
        Assert.Empty(row.HenchmanGroupDrafts);
        Assert.Equal((0, 200), (row.Count, FinalTreasury));
    }

    /// <summary>Deux des cinq passent dans un groupe à part, sans équipement, inséré juste après et renuméroté.</summary>
    [Fact]
    public void Henchmen_SplitGroup()
    {
        var vm = Open();
        var group = RecruitSpearmen(vm, 5);
        Buy(vm, group, Axe);
        Assert.Equal(50, FinalTreasury);
        _dialogs.PromptAnswer = "2";

        vm.SplitHenchmanGroupDraftCommand.Execute(group);

        var groups = RowOf(vm, Spearman).HenchmanGroupDrafts;
        Assert.Equal([("Lancier 1", 3, 1), ("Lancier 2", 2, 0)], groups.Select(g => (g.Name, g.Count, g.Equipment.Count)));
        Assert.Equal(("Diviser le groupe", "Combien de guerriers dans le nouveau groupe ? (1-4)", ""), _dialogs.Prompts.Single());
        Assert.Equal(60, FinalTreasury);

        _dialogs.PromptAnswer = "1";
        vm.SplitHenchmanGroupDraftCommand.Execute(groups[0]);
        Assert.Equal([("Lancier 1", 2), ("Lancier 2", 1), ("Lancier 3", 2)], groups.Select(g => (g.Name, g.Count)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("3")]
    public void Henchmen_SplitGroup_InvalidCount_Ignored(string? answer)
    {
        var vm = Open();
        var group = RecruitSpearmen(vm, 3);
        _dialogs.PromptAnswer = answer;

        vm.SplitHenchmanGroupDraftCommand.Execute(group);

        Assert.Equal((3, 1), (group.Count, group.Row.HenchmanGroupDrafts.Count));
    }

    [Fact]
    public void Henchmen_SplitGroup_OfOne_AsksNothing()
    {
        var vm = Open();

        vm.SplitHenchmanGroupDraftCommand.Execute(RecruitSpearmen(vm, 1));

        Assert.Empty(_dialogs.Prompts);
    }

    // --- Équipement ---------------------------------------------------------------------------------------------------

    /// <summary>Une épée par figurine d'un groupe de trois : 3 × 10 CO, une seule ligne ; les dagues gratuites, puis une deuxième
    /// payée pour chacun.</summary>
    [Fact]
    public void NewHenchmanGroup_EquipmentQuantityPerModel()
    {
        var vm = Open();
        var group = RecruitSpearmen(vm, 3);

        Buy(vm, group, Sword);
        Assert.Equal((95, 1), (FinalTreasury, group.Equipment.Count));

        Buy(vm, group, Dagger);
        Assert.Equal((95, true), (FinalTreasury, group.Equipment[^1].IsFree));
        Buy(vm, group, Dagger);
        Assert.Equal((89, false), (FinalTreasury, group.Equipment[^1].IsFree));
    }

    /// <summary>Le sélecteur se limite à la liste d'équipement du type recruté, avec la réserve et son matériau en tête.</summary>
    [Fact]
    public void RecruitEquipment_PickerRequest()
    {
        var vm = Open(200, InReserve(Sword, 1, sourceId: 11), InReserve(Sword, 2, sourceId: 12, Gromril), InReserve(Axe, 1, sourceId: 13));
        var group = RecruitSpearmen(vm, 2);
        group.Equipment.Add(new EquipmentPick(Dagger, null) { IsFree = true });
        _dialogs.PickedEquipment = () => [];

        vm.AddRecruitEquipmentCommand.Execute(group);

        var request = _dialogs.RecruitEquipmentRequests.Single();
        Assert.Equal((3, 6, 20, 150, 2, true), (request.WarbandArchetypeId, request.EquipmentListId, request.WarriorArchetypeId, request.AvailableGold,
            request.UnitCount, request.AlreadyHasFreeDagger));
        Assert.Equal([(Sword.Id, 3, Gromril), (Axe.Id, 1, null)],
            request.ReserveQuantities.Select(q => (q.Key, q.Value.Quantity, q.Value.MaterialRule)));
    }

    /// <summary>L'épée de la réserve équipe le Champion pour rien, avec son matériau ; la suivante s'achète.</summary>
    [Fact]
    public void RecruitEquipment_ReserveFirst()
    {
        var vm = Open(200, InReserve(Sword, 1, sourceId: 11, Gromril));
        var hero = RecruitHero(vm, Champion);

        var fromReserve = Buy(vm, hero, Sword);
        Assert.Equal((true, Gromril, 165), (fromReserve.FromReserve, fromReserve.MaterialRule, FinalTreasury));
        Assert.Empty(_session.Draft(DraftStage.AfterRecruitment).Reserve.Lines);

        var bought = Buy(vm, hero, Sword);
        Assert.Equal((false, null, 155), (bought.FromReserve, bought.MaterialRule, FinalTreasury));

        vm.RemoveRecruitEquipmentCommand.Execute(fromReserve);
        Assert.Equal([bought], hero.Equipment);
        Assert.Single(_session.Draft(DraftStage.AfterRecruitment).Reserve.Lines);
    }

    /// <summary>Une dague de la réserve n'est pas la dague gratuite, et la deuxième se paie.</summary>
    [Fact]
    public void RecruitEquipment_DaggerFromTheReserve()
    {
        var vm = Open(200, InReserve(Dagger, 1, sourceId: 11));
        var hero = RecruitHero(vm, Champion);

        var first = Buy(vm, hero, Dagger);
        var second = Buy(vm, hero, Dagger);

        Assert.Equal((true, false), (first.FromReserve, first.IsFree));
        Assert.Equal((false, false, 163), (second.FromReserve, second.IsFree, FinalTreasury));
    }

    /// <summary>Une épée en réserve ne suffit pas pour deux : tout le groupe achète.</summary>
    [Fact]
    public void RecruitEquipment_ReserveTooShortForTheGroup_Bought()
    {
        var vm = Open(200, InReserve(Sword, 1, sourceId: 11));
        var group = RecruitSpearmen(vm, 2);

        var pick = Buy(vm, group, Sword);

        Assert.Equal((false, 130), (pick.FromReserve, FinalTreasury));
    }

    /// <summary>L'épée prise dans la réserve n'y est plus quand le renvoi qui l'avait rendue est annulé : elle se paie.</summary>
    [Fact]
    public void RecruitEquipment_NoLongerInTheReserve_PaidAgain()
    {
        _karl.Warrior.Equipment = [new WarriorEquipment { Id = 11, Item = Sword, Quantity = 1 }];
        var vm = Open();
        _karl.IsDismissed = true;
        var pick = Buy(vm, RecruitHero(vm, Champion), Sword);
        Assert.Equal((0, 165), (vm.RecruitPurchaseCost(pick), FinalTreasury));

        _karl.IsDismissed = false;

        Assert.Equal((10, 155), (vm.RecruitPurchaseCost(pick), FinalTreasury));
    }

    /// <summary>Réallouer donne l'épée achetée à un autre Héros : la recrue l'a payée quand même.</summary>
    [Fact]
    public void RecruitEquipment_GivenAwayAtReallocation_StillPaid()
    {
        var vm = Open();
        var hero = RecruitHero(vm, Champion);
        var sword = Buy(vm, hero, Sword);
        _recruitedWith = _ => [sword];

        hero.Equipment.Clear();

        Assert.Equal(155, FinalTreasury);
        Assert.Equal([sword], vm.RecruitPurchases);
    }

    [Fact]
    public void RecruitEquipment_Overspent_BlocksNext()
    {
        var vm = Open(treasury: 30);
        var group = RecruitSpearmen(vm, 1);
        Assert.True(vm.CanGoNext(StepKind.RecruitHenchmenEquipment));

        Buy(vm, group, Sword);

        Assert.Equal(-5, FinalTreasury);
        Assert.False(vm.CanGoNext(StepKind.RecruitHenchmenEquipment));
        vm.RemoveRecruitEquipmentCommand.Execute(group.Equipment.Single());
        Assert.True(vm.CanGoNext(StepKind.RecruitHenchmenEquipment));
    }

    /// <summary>Lus par le Marchandage et Réallouer.</summary>
    [Fact]
    public void RecruitPurchases_HeroesThenGroups()
    {
        var vm = Open();
        var group = RecruitSpearmen(vm, 1);
        var axe = Buy(vm, group, Axe);
        var hero = RecruitHero(vm, Champion);
        var sword = Buy(vm, hero, Sword);

        Assert.Equal([sword, axe], vm.RecruitPurchases);
        Assert.Equal([hero], vm.RecruitedHeroes);
    }

    [Fact]
    public void RecruitDetails_OpenTheirSheet()
    {
        var vm = Open();

        vm.ShowRecruitEquipmentDetailCommand.Execute(new EquipmentPick(Axe, null));
        vm.ShowRecruitMutationDetailCommand.Execute(Claw);
        vm.ShowWarriorDetailCommand.Execute(RowOf(vm, Champion));

        Assert.Equal([Axe], _dialogs.ShownDetails);
        Assert.Equal([Claw], _dialogs.ShownMutations);
        Assert.Equal([Champion.Id], _dialogs.ShownWarriorArchetypes);
    }

    // --- Mutations ----------------------------------------------------------------------------------------------------

    /// <summary>La plus chère compte comme la première, l'autre coûte le double : 50 + 70.</summary>
    [Fact]
    public void RecruitMutations_PaidAndRemoved()
    {
        var vm = Open();
        var mutant = RecruitHero(vm, Mutant);

        Mutate(vm, mutant, Tentacle, Claw);

        var request = _dialogs.MutationRequests.Single();
        Assert.Equal((3, 175, 1, 0), (request.WarbandArchetypeId, request.AvailableGold, request.UnitCount, request.Owned.Count));
        Assert.Equal(55, FinalTreasury);

        vm.RemoveRecruitMutationCommand.Execute(Claw);
        Assert.Equal([Tentacle], mutant.Mutations);
        Assert.Equal(140, FinalTreasury);
    }

    [Fact]
    public void RecruitMutations_PaidByEachFigureOfAGroup()
    {
        var vm = Open();
        var group = RecruitSpearmen(vm, 2);

        Mutate(vm, group, Tentacle);

        Assert.Equal((2, 80), (_dialogs.MutationRequests.Single().UnitCount, FinalTreasury));
    }

    // --- Suivant ------------------------------------------------------------------------------------------------------

    [Fact]
    public void HeroDetail_EmptyName_BlocksNext()
    {
        var vm = Open();
        var hero = RecruitHero(vm, Champion);
        hero.Name = " ";

        Assert.False(vm.CanGoNextOnHeroDetail(hero));
        Assert.Equal("Renseignez un nom pour chaque Champion recruté.", vm.RecruitHeroDetailError);

        hero.Name = "Otto";
        Assert.True(vm.CanGoNextOnHeroDetail(hero));
        Assert.Null(vm.RecruitHeroDetailError);
    }

    /// <summary>L'erreur s'efface dès que la mutation est achetée.</summary>
    [Fact]
    public void HeroDetail_MandatoryMutationMissing_BlocksNext()
    {
        var vm = Open();
        var mutant = RecruitHero(vm, Mutant);

        Assert.False(vm.CanGoNextOnHeroDetail(mutant));
        Assert.Equal("Mutant doit commencer la partie avec au moins une mutation.", vm.RecruitHeroDetailError);

        Mutate(vm, mutant, Tentacle);
        Assert.Null(vm.RecruitHeroDetailError);
        Assert.True(vm.CanGoNextOnHeroDetail(mutant));
    }

    [Fact]
    public void HeroDetail_Overspent_BlocksNextWithoutError()
    {
        var vm = Open(treasury: 35);
        var hero = RecruitHero(vm, Champion);
        Buy(vm, hero, Sword);

        Assert.False(vm.CanGoNextOnHeroDetail(hero));
        Assert.Null(vm.RecruitHeroDetailError);
    }

    [Fact]
    public void HenchmenNames_EmptyName_BlocksNext()
    {
        var vm = Open();
        var group = RecruitSpearmen(vm, 1);
        group.Name = "";

        Assert.False(vm.CanGoNext(StepKind.RecruitHenchmenNames));
        Assert.Equal("Renseignez un nom pour chaque Lancier recruté.", vm.RecruitHenchmenNamesError);

        group.Name = "Piques";
        Assert.True(vm.CanGoNext(StepKind.RecruitHenchmenNames));
        Assert.Null(vm.RecruitHenchmenNamesError);
    }

    // --- Limite d'armes -----------------------------------------------------------------------------------------------

    /// <summary>Trois armes de corps à corps, dague gratuite à part : un message par recrue fautive, jamais un blocage.</summary>
    [Fact]
    public async Task WeaponLimits_WarnPerRecruit()
    {
        var vm = Open(treasury: 500);
        var hero = RecruitHero(vm, Champion);
        foreach (var item in new[] { Dagger, Sword, Axe }) Buy(vm, hero, item);
        await vm.WarnOfWeaponLimitsAsync(StepKind.RecruitHeroDetail, hero);
        Assert.Empty(_dialogs.InfoMessages);

        Buy(vm, hero, Axe);
        hero.Name = "Otto";
        await vm.WarnOfWeaponLimitsAsync(StepKind.RecruitHeroDetail, hero);
        hero.Name = "";
        await vm.WarnOfWeaponLimitsAsync(StepKind.RecruitHeroDetail, hero);

        var group = RecruitSpearmen(vm, 1);
        foreach (var item in new[] { Sword, Axe, Axe }) Buy(vm, group, item);
        await vm.WarnOfWeaponLimitsAsync(StepKind.RecruitHenchmenCount, null);
        await vm.WarnOfWeaponLimitsAsync(StepKind.RecruitHenchmenEquipment, null);

        Assert.All(_dialogs.InfoMessages, m => Assert.Equal("Limite d'armes dépassée", m.Title));
        Assert.Equal(["Otto", "Champion", "Lancier"], _dialogs.InfoMessages.Select(m => m.Message.Split(" dépasse la limite habituelle")[0]));
    }
}

using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Grimoire (livre + FAQ) : un sort de plus au lanceur de la bande, au moment où le livre est acquis.</summary>
public partial class TradingStepsViewModelTests
{
    private static readonly EquipmentItem Tome = new() { Id = 5, Name = "Grimoire", OfficialId = OfficialIds.TomeOfMagicItem, Cost = 200, Rarity = 12 };
    private static readonly MagicSchool Necromancy = new() { Id = 80, Name = "Nécromancie" };
    private static readonly MagicSchool LesserMagic = new() { Id = 81, Name = "Magie Mineure", OfficialId = OfficialIds.LesserMagicSchool };
    private static readonly Spell Vigour = new() { Id = 90, Name = "Vigueur", MagicSchoolId = 80, RollValue = 3, Difficulty = 8 };
    private static readonly Spell Fire = new() { Id = 91, Name = "Feux d'U'Zhul", MagicSchoolId = 81, RollValue = 1, Difficulty = 7 };

    private readonly Warrior _wizard = new() { Id = 20, Name = "Malachi", IsHero = true };

    private async Task<TradingStepsViewModel> OpenWithTomeAsync(int count = 1)
    {
        _rows.Add(Row(_wizard));
        _catalog = _catalog with
        {
            GetSpellsAsync = () => Task.FromResult<IReadOnlyList<Spell>>([Vigour, Fire]),
            GetMagicSchoolsAsync = () => Task.FromResult<IReadOnlyList<MagicSchool>>([Necromancy, LesserMagic]),
        };
        var vm = Open(1000);
        for (var i = 0; i < count; i++) Find(vm.RareItemSearchEntries[i], Tome);
        await vm.BuildTomeEntriesAsync();
        return vm;
    }

    private void IsWizard() => _roster.LivingWarriors.Add(new TradingWarrior(_wizard, "Nécromancien", [Necromancy]));

    private WarriorDraft WizardDraft => _session.Draft(DraftStage.Final).Warriors.Single(w => w.WarriorId == 20);

    [Fact]
    public async Task Tome_Bought_WizardRollsInHisListOrLesserMagic()
    {
        IsWizard();
        var vm = await OpenWithTomeAsync();

        Assert.Equal(1, vm.TomeAcquiredCount);
        var entry = Assert.Single(vm.TomeEntries);
        Assert.Equal((1, "Lanceur de sorts qui l'utilise : un sort de plus, définitivement"), (entry.Index, entry.UsersLabel));
        Assert.Equal(("Malachi", "Nécromancien"), (entry.SelectedUser!.Name, entry.SelectedUser.RoleName));
        Assert.Equal(["Nécromancie (sa liste)", "Magie Mineure"], entry.Lists.Select(l => l.Label));
        Assert.True(entry.ShowLists);

        entry.Roll = "3";
        Assert.Same(Vigour, entry.ResolvedSpell);
        vm.SelectTomeListCommand.Execute(entry.Lists[1]);
        Assert.Null(entry.ResolvedSpell);
        entry.Roll = "1";

        Assert.Equal("Magie Mineure", entry.ListName);
        Assert.Equal([91], WizardDraft.SpellIds);
        Assert.Empty(_session.Draft(DraftStage.AfterExploration).Warriors.Single(w => w.WarriorId == 20).SpellIds);
    }

    [Fact]
    public async Task Tome_Saved_WizardLearnsTheSpell()
    {
        IsWizard();
        var vm = await OpenWithTomeAsync();
        vm.TomeEntries[0].Roll = "3";

        var context = await SaveAsync(vm, SaveStepName.TomeOfMagic);

        Assert.Equal(["Malachi apprend Vigueur grâce au Grimoire."], context.Sentences);
        Assert.Equal([_wizard, Vigour], _spellCalls.CallsTo(nameof(ISpellLearningService.LearnAsync)).Single());
    }

    /// <summary>Sort déjà connu : sa difficulté baisse de 1.</summary>
    [Fact]
    public async Task Tome_KnownSpell_LowersItsDifficulty()
    {
        _wizard.Spells.Add(new WarriorSpell { Item = Vigour });
        _spellCalls.Returns(nameof(ISpellLearningService.LearnAsync), SpellLearningOutcome.DifficultyReduced);
        IsWizard();
        var vm = await OpenWithTomeAsync();
        var entry = vm.TomeEntries[0];

        entry.Roll = "3";

        Assert.Equal("Vigueur est déjà connu : comme le prévoit le livre, le doublon réduit sa difficulté de 1 (8 → 7).", entry.DuplicateText);
        Assert.Equal([90], WizardDraft.SpellIds);
        Assert.Equal(1, WizardDraft.SpellDifficultyReductions[90]);
        Assert.Equal(["Le Grimoire fait baisser de 1 la difficulté de Vigueur pour Malachi."],
            (await SaveAsync(vm, SaveStepName.TomeOfMagic)).Sentences);
    }

    /// <summary>Sans lanceur, un Héros avec Savoir Arcanique apprend la Magie Mineure et tire son premier sort.</summary>
    [Fact]
    public async Task Tome_ArcaneLore_LearnsLesserMagic()
    {
        _wizard.Skills.Add(new WarriorSkill { Item = new Skill { Id = 73, Name = "Savoir Arcanique", OfficialId = OfficialIds.ArcaneLoreSkill } });
        _roster.LivingWarriors.Add(new TradingWarrior(_wizard, "Érudit", []));
        var vm = await OpenWithTomeAsync();
        var entry = vm.TomeEntries[0];

        entry.Roll = "1";

        Assert.True(entry.IsArcaneLore);
        Assert.False(entry.ShowLists);
        Assert.Equal("Héros qui l'utilise (pas de lanceur de sorts dans la bande)", entry.UsersLabel);
        Assert.Equal([91], WizardDraft.SpellIds);
        Assert.Equal(["Malachi apprend la Magie Mineure grâce au Grimoire, et le sort Feux d'U'Zhul."],
            (await SaveAsync(vm, SaveStepName.TomeOfMagic)).Sentences);
        Assert.Equal([_wizard, LesserMagic, Fire], _spellCalls.CallsTo(nameof(ISpellLearningService.LearnSchoolAsync)).Single());
    }

    [Fact]
    public async Task Tome_NobodyCanUseIt_EffectLost()
    {
        _roster.LivingWarriors.Add(new TradingWarrior(_karl.Warrior, "Capitaine", []));
        var vm = await OpenWithTomeAsync();

        Assert.True(vm.TomeEntries[0].IsNobody);
        Assert.False(vm.TomeEntries[0].HasUsers);
        Assert.Equal(["Personne ne peut utiliser le Grimoire : il rejoint la réserve sans effet."],
            (await SaveAsync(vm, SaveStepName.TomeOfMagic)).Sentences);
    }

    /// <summary>Un Dramatis Persona sorcier n'utilise que son propre équipement : jamais le Grimoire.</summary>
    [Fact]
    public async Task DramatisPersona_NeverACarrier()
    {
        var nicodemus = new Warrior { Id = 21, Name = "Nicodemus", IsHero = true, DramatisPersonaId = 32 };
        _roster.LivingWarriors.Add(new TradingWarrior(nicodemus, "Dramatis Persona", [Necromancy]));
        IsWizard();

        var vm = await OpenWithTomeAsync();

        Assert.Equal(["Malachi"], vm.TomeEntries[0].Users.Select(u => u.Name));
    }

    /// <summary>Sans jet, aucun sort n'est appris et rien n'est bloqué.</summary>
    [Fact]
    public async Task Tome_NotRolled_NothingLearned()
    {
        IsWizard();
        var vm = await OpenWithTomeAsync();

        Assert.True(vm.CanGoNext(StepKind.TomeOfMagic));
        Assert.Empty((await SaveAsync(vm, SaveStepName.TomeOfMagic)).Sentences);
        Assert.Empty(WizardDraft.SpellIds);
    }

    /// <summary>L'étape rouverte garde le jet ; un Grimoire de plus la reconstruit.</summary>
    [Fact]
    public async Task Tome_StepReopened_KeepsTheChoices()
    {
        IsWizard();
        var vm = await OpenWithTomeAsync();
        vm.TomeEntries[0].Roll = "3";

        await vm.BuildTomeEntriesAsync();
        Assert.Equal("3", Assert.Single(vm.TomeEntries).Roll);

        Find(vm.RareItemSearchEntries[1], Tome);
        await vm.BuildTomeEntriesAsync();
        Assert.Equal([1, 2], vm.TomeEntries.Select(e => e.Index));
    }

    /// <summary>Un seul guerrier par Grimoire : en choisir un autre remplace le premier.</summary>
    [Fact]
    public async Task Tome_AnotherUser_ReplacesTheFirst()
    {
        _roster.LivingWarriors.Add(new TradingWarrior(_karl.Warrior, "Magister", [LesserMagic]));
        IsWizard();
        var vm = await OpenWithTomeAsync(count: 2);

        vm.SelectTomeUserCommand.Execute(vm.TomeEntries[1].Users[1]);

        Assert.Equal(["Karl", "Malachi"], vm.TomeEntries.Select(e => e.SelectedUser!.Name));
        Assert.Equal(["Magie Mineure (sa liste)"], vm.TomeEntries[0].Lists.Select(l => l.Label));
        for (var i = 0; i < 30; i++)
        {
            vm.AutoRollTomeCommand.Execute(vm.TomeEntries[1]);
            Assert.InRange(int.Parse(vm.TomeEntries[1].Roll), 1, 6);
        }
    }

    /// <summary>Le Grimoire n'est finalement pas acheté (retour en arrière) : le sort déjà tiré n'est pas appris.</summary>
    [Fact]
    public async Task Tome_NoLongerBought_SpellNotLearned()
    {
        IsWizard();
        var vm = await OpenWithTomeAsync();
        vm.TomeEntries[0].Roll = "3";

        vm.RareItemSearchEntries[0].WantsToBuy = false;

        Assert.Equal(0, vm.TomeAcquiredCount);
        Assert.Empty(vm.UsedTomes);
        Assert.Empty(WizardDraft.SpellIds);
        Assert.Empty((await SaveAsync(vm, SaveStepName.TomeOfMagic)).Sentences);
    }

    /// <summary>Le lanceur choisi meurt (retour en arrière) : il n'est plus proposé.</summary>
    [Fact]
    public async Task Tome_UserDies_NoLongerOffered()
    {
        IsWizard();
        var vm = await OpenWithTomeAsync();
        vm.TomeEntries[0].Roll = "3";

        _roster.LivingWarriors.Clear();
        await vm.BuildTomeEntriesAsync();

        Assert.True(Assert.Single(vm.TomeEntries).IsNobody);
        Assert.Empty(WizardDraft.SpellIds);
    }

    /// <summary>Un Grimoire déjà dans la réserve à l'ouverture a servi à son acquisition ; ceux de l'Exploration et du scénario
    /// comptent.</summary>
    [Theory]
    [InlineData(ReserveLineOrigin.Exploration, 1)]
    [InlineData(ReserveLineOrigin.Scenario, 1)]
    [InlineData(ReserveLineOrigin.Dismissal, 0)]
    [InlineData(ReserveLineOrigin.Purchase, 0)]
    public void Tome_CountsOnlyWhatThisGameBrings(ReserveLineOrigin origin, int expected)
    {
        var vm = Open(100, 0, new ReserveLine(Tome, null, 1, ReserveLineOrigin.PreExisting, sourceId: 12));

        _session.Register(new DelegateDraftContributor(DraftStage.BeforeSales, draft => draft.Reserve.Add(Tome, null, 1, origin)));

        Assert.Equal(expected, vm.TomeAcquiredCount);
    }

    /// <summary>Changer de guerrier, de liste ou de jet fait relire à la carte tout ce qui en dépend.</summary>
    [Fact]
    public async Task Tome_ChoiceChanged_RefreshesTheCard()
    {
        _roster.LivingWarriors.Add(new TradingWarrior(_karl.Warrior, "Magister", [LesserMagic]));
        IsWizard();
        var vm = await OpenWithTomeAsync();
        var entry = vm.TomeEntries[0];
        Assert.Equal(("", "", false, false), (entry.Roll, entry.ResultText, entry.HasResolvedSpell, entry.ShowLists));
        var log = new PropertyChangedLog(entry);
        string[] shown = [nameof(entry.SelectedUser), nameof(entry.SelectedList), nameof(entry.ShowLists), nameof(entry.ListName), nameof(entry.ResolvedSpell),
            nameof(entry.HasResolvedSpell), nameof(entry.ResultText), nameof(entry.IsDuplicate), nameof(entry.DuplicateText)];

        vm.SelectTomeUserCommand.Execute(entry.Users[1]);
        Assert.All(shown, name => Assert.True(log.Raised(name), name));
        Assert.Equal(("Nécromancie", true, 2), (entry.ListName, entry.ShowLists, entry.Lists.Count));

        log.Clear();
        vm.SelectTomeListCommand.Execute(entry.Lists[1]);
        Assert.All(shown, name => Assert.True(log.Raised(name), name));

        entry.Roll = "1";
        Assert.True(entry.HasResolvedSpell);
        Assert.Equal("", entry.DuplicateText);
    }
}

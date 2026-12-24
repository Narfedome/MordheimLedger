using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Réallouer : un objet passe d'un porteur à un autre, gratuitement, jusqu'à ce que Précédent l'annule.</summary>
public partial class TradingStepsViewModelTests
{
    private static readonly WarriorArchetype Champion = new() { Id = 42, Name = "Champion", IsHero = true, EquipmentListId = 62 };

    private WarriorNameSlot Recruit(string name, params EquipmentPick[] picks)
    {
        var recruit = new WarriorNameSlot(new WarriorRecruitRow(Champion, AppText.Instance), isExistingWarband: false) { Name = name };
        foreach (var pick in picks) recruit.Equipment.Add(pick);
        _recruits.RecruitedHeroes.Add(recruit);
        return recruit;
    }

    private TradingStepsViewModel OpenReallocation(params ReserveLine[] reserve) => Enter(Open(100, 0, reserve));

    private static TradingStepsViewModel Enter(TradingStepsViewModel vm)
    {
        vm.BeginReallocation();
        return vm;
    }

    /// <summary>Déplace l'objet nommé vers ce porteur ; <paramref name="quantity"/> répond à « Déplacer combien ? ».</summary>
    private void Move(TradingStepsViewModel vm, string from, string item, string to, int? quantity = null)
    {
        _dialogs.PromptAnswer = quantity?.ToString();
        _dialogs.ActionSheetChoice = names => names.ToList().IndexOf(to);
        vm.MoveReallocationItemCommand.Execute(vm.ReallocationCarriers.Single(c => c.Name == from).Items.First(i => i.Name == item));
    }

    /// <summary>« Karl : Épée x2, Arc elfique », un par porteur.</summary>
    private static List<string> Shown(TradingStepsViewModel vm) =>
        vm.ReallocationCarriers.Select(c => $"{c.Name} : {string.Join(", ", c.Items.Select(i => i.Name))}").ToList();

    [Fact]
    public void Reallocation_ReserveThenHeroesThenRecruits()
    {
        Carry(_karl, 71, Sword, 2);
        Carry(Spearmen, 73, Sword);
        Recruit("Gunther", new EquipmentPick(Shade, null));
        Recruit("  ");

        var vm = OpenReallocation(Reserve(Bow));

        Assert.True(vm.HasEligibleReallocationCarriers);
        Assert.Equal(["Réserve : Arc elfique", "Karl : Épée x2", "Otto : ", "Gunther : Ombre cramoisie", "Champion : "], Shown(vm));
    }

    [Fact]
    public void Reallocation_NoHeroNoRecruit_NoStep()
    {
        var vm = OpenReallocation(Reserve(Bow));
        _karl.IsKilledByExploration = true;
        Assert.True(vm.HasEligibleReallocationCarriers);
        _otto.DismissCount = 1;
        Assert.False(vm.HasEligibleReallocationCarriers);
        Assert.Equal(["Réserve : Arc elfique"], Shown(vm));

        Recruit("Gunther");

        Assert.True(vm.HasEligibleReallocationCarriers);
    }

    /// <summary>Un Franc-Tireur ou un Dramatis Persona n'utilise que son propre équipement : il ne donne ni ne reçoit.</summary>
    [Fact]
    public void Reallocation_HiredSwordAndDramatisPersona_NeverCarriers()
    {
        _rows.Add(Row(new Warrior { Id = 4, Name = "Johann", IsHero = true, DramatisPersonaId = 30 }));
        _rows.Add(Row(new Warrior { Id = 5, Name = "Ogre", HiredSwordId = 20 }));
        Carry(_rows[3], 74, Bow);
        Carry(_rows[4], 75, Bow);
        var vm = OpenReallocation(Reserve(Sword));
        IReadOnlyList<string>? destinations = null;
        _dialogs.ActionSheetChoice = names =>
        {
            destinations = names;
            return -1;
        };

        vm.MoveReallocationItemCommand.Execute(vm.ReallocationCarriers[0].Items[0]);

        Assert.Equal(["Réserve : Épée", "Karl : ", "Otto : "], Shown(vm));
        Assert.Equal(["Karl", "Otto"], destinations);
        Assert.Equal(["Déplacer vers…"], _dialogs.ActionSheetTitles);
    }

    [Fact]
    public void Reallocation_BetweenHeroes_DraftFollows()
    {
        var sword = Carry(_karl, 71, Sword, material: Gromril);
        sword.BlessingRule = Blessed;
        sword.FoundValueOverride = 90;
        var vm = OpenReallocation();
        var log = new PropertyChangedLog(vm);

        Move(vm, "Karl", "Épée (G, B)", "Otto");

        Assert.True(log.Raised(nameof(vm.ReallocationCarriers)));
        Assert.Equal(["Réserve : ", "Karl : ", "Otto : Épée (G, B)"], Shown(vm));
        Assert.Empty(CarriedAt(DraftStage.Final, _karl));
        Assert.Equal([(2, 50, 1)], CarriedAt(DraftStage.Final, _otto));
        Assert.Equal([(2, 50, 1)], CarriedAt(DraftStage.AfterRecruitment, _karl));
        var received = Assert.Single(_otto.Warrior.Equipment);
        Assert.Empty(_karl.Warrior.Equipment);
        Assert.Equal((-1, 2, 90, 1), (received.Id, received.WarriorId, received.FoundValueOverride, received.Quantity));
        Assert.Empty(_dialogs.Prompts);

        vm.ShowReallocationItemDetailCommand.Execute(vm.ReallocationCarriers[2].Items[0]);
        Assert.Equal([(Sword, Gromril, 90, Blessed)], _dialogs.ShownFullDetails);
    }

    /// <summary>Une pile de trois dont une part à la réserve, puis de la réserve à Otto.</summary>
    [Fact]
    public void Reallocation_PartOfAStack()
    {
        Carry(_karl, 71, Sword, 3);
        var vm = OpenReallocation(Reserve(Shade, 2));

        Move(vm, "Karl", "Épée x3", "Réserve", 1);

        Assert.Equal([("Déplacer combien ?", "Combien d'exemplaires déplacer ? (1-3)", "3")], _dialogs.Prompts);
        Assert.Equal(["Réserve : Ombre cramoisie, Épée", "Karl : Épée x2", "Otto : "], Shown(vm));
        Assert.Equal([(2, null, 2)], CarriedAt(DraftStage.Final, _karl));

        Move(vm, "Réserve", "Épée", "Otto");
        Move(vm, "Réserve", "Ombre cramoisie", "Otto", 2);

        Assert.Equal(["Réserve : ", "Karl : Épée x2", "Otto : Épée, Ombre cramoisie x2"], Shown(vm));
        Assert.Equal([(2, null, 1), (3, null, 2)], CarriedAt(DraftStage.Final, _otto));
        Assert.Empty(ReserveAt(DraftStage.Final));
        Assert.Equal([("Ombre cramoisie", 2)], ReserveAt(DraftStage.AfterRecruitment));
        Assert.Equal([-1, -2], _otto.Warrior.Equipment.Select(e => e.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("4")]
    public void Reallocation_QuantityRefused_NothingMoves(string? answer)
    {
        Carry(_karl, 71, Sword, 3);
        var vm = OpenReallocation();
        _dialogs.PromptAnswer = answer;
        _dialogs.ActionSheetChoice = _ => 0;

        vm.MoveReallocationItemCommand.Execute(vm.ReallocationCarriers[1].Items[0]);

        Assert.Equal(["Réserve : ", "Karl : Épée x3", "Otto : "], Shown(vm));
        Assert.Empty(_dialogs.ActionSheetTitles);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void Reallocation_DestinationCancelled_NothingMoves(int index)
    {
        Carry(_karl, 71, Sword);
        var vm = OpenReallocation();
        _dialogs.ActionSheetChoice = _ => index;

        vm.MoveReallocationItemCommand.Execute(vm.ReallocationCarriers[1].Items[0]);

        Assert.Equal(["Réserve : ", "Karl : Épée", "Otto : "], Shown(vm));
    }

    /// <summary>Une recrue reçoit un choix gratuit par exemplaire, et peut rendre un objet à la réserve.</summary>
    [Fact]
    public void Reallocation_RecruitGivesAndReceives()
    {
        Carry(_karl, 71, Sword, 2);
        var gunther = Recruit("Gunther", new EquipmentPick(Shade, null));
        var vm = OpenReallocation();

        Move(vm, "Karl", "Épée x2", "Gunther", 2);
        Move(vm, "Gunther", "Ombre cramoisie", "Réserve");

        Assert.Equal(["Réserve : Ombre cramoisie", "Karl : ", "Otto : ", "Gunther : Épée, Épée"], Shown(vm));
        Assert.All(gunther.Equipment, p => Assert.Equal((true, 0), (p.IsReallocated, p.Cost)));
        Assert.Empty(CarriedAt(DraftStage.Final, _karl));
        Assert.Equal([("Ombre cramoisie", 1)], ReserveAt(DraftStage.Final));
    }

    /// <summary>L'objet qu'une recrue cède reste payé, ou pris dans la réserve : la céder ne rembourse rien.</summary>
    [Fact]
    public void Reallocation_RecruitGivesHerPurchase_StillPaid()
    {
        var bought = new EquipmentPick(Sword, null);
        var fromReserve = new EquipmentPick(Shade, null) { FromReserve = true };
        var gunther = Recruit("Gunther", bought, fromReserve);
        var vm = Open(100);
        Assert.Equal([bought, fromReserve], vm.RecruitedWith(gunther));
        Enter(vm);

        Move(vm, "Gunther", "Épée", "Karl");
        Move(vm, "Gunther", "Ombre cramoisie", "Réserve");
        Move(vm, "Karl", "Épée", "Gunther");

        Assert.Equal([bought, fromReserve], vm.RecruitedWith(gunther));
        Assert.Equal(["Épée"], gunther.Equipment.Select(p => p.Name));

        vm.OnLeavingBack(StepKind.EquipmentReallocation);
        gunther.Equipment.Remove(bought);

        Assert.Equal([fromReserve], vm.RecruitedWith(gunther));
    }

    /// <summary>Un objet déjà vendu n'est plus à déplacer ; d'une pile, seul le reste l'est.</summary>
    [Fact]
    public void Reallocation_SoldItem_NotOffered()
    {
        Carry(_karl, 71, Sword, 3);
        Carry(_karl, 72, Shade);
        var vm = Open(100);
        Sell(vm, "Épée", 1);
        Sell(vm, "Ombre cramoisie", 1);
        Enter(vm);

        Assert.Equal(["Réserve : ", "Karl : Épée x2", "Otto : "], Shown(vm));

        Move(vm, "Karl", "Épée x2", "Otto", 2);

        Assert.Equal(["Réserve : ", "Karl : ", "Otto : Épée x2"], Shown(vm));
        Assert.Empty(CarriedAt(DraftStage.Final, _karl));
        Assert.Equal([(2, null, 2)], CarriedAt(DraftStage.Final, _otto));
    }

    /// <summary>Un dépouillé a perdu son équipement, mais garde ce qu'on lui donne ensuite.</summary>
    [Fact]
    public void Reallocation_RobbedHero_KeepsOnlyWhatHeReceives()
    {
        Carry(_karl, 71, Sword);
        var vm = Open(100, 0, Reserve(Bow));
        _karl.IsOutOfAction = true;
        _karl.ManualRoll = "36";
        Enter(vm);
        Assert.Equal(["Réserve : Arc elfique", "Karl : ", "Otto : "], Shown(vm));

        Move(vm, "Réserve", "Arc elfique", "Karl");

        Assert.Equal(["Réserve : ", "Karl : Arc elfique", "Otto : "], Shown(vm));
    }

    /// <summary>Précédent rend à chacun son équipement et ses quantités ; un autre départ ne touche à rien.</summary>
    [Fact]
    public void Reallocation_UndoneOnBack()
    {
        Carry(_karl, 71, Sword, 3);
        var kept = Carry(_karl, 72, Bow);
        var pick = new EquipmentPick(Map, null);
        var gunther = Recruit("Gunther", pick);
        var vm = OpenReallocation(Reserve(Shade));
        Move(vm, "Karl", "Épée x3", "Réserve", 2);
        Move(vm, "Karl", "Arc elfique", "Gunther");
        Move(vm, "Gunther", "Carte", "Otto");
        Move(vm, "Réserve", "Ombre cramoisie", "Karl");
        vm.OnLeavingBack(StepKind.EquipmentTrading);
        Assert.Equal(["Réserve : Épée", "Karl : Épée, Ombre cramoisie", "Otto : Carte", "Gunther : Arc elfique"], Shown(vm));
        Assert.Equal([("Épée", 2)], ReserveAt(DraftStage.Final));
        var session = new PropertyChangedLog(_session);
        var log = new PropertyChangedLog(vm);

        vm.OnLeavingBack(StepKind.EquipmentReallocation);

        Assert.Equal(["Réserve : Ombre cramoisie", "Karl : Épée x3, Arc elfique", "Otto : ", "Gunther : Carte"], Shown(vm));
        Assert.Same(kept, _karl.Warrior.Equipment[1]);
        Assert.Same(pick, gunther.Equipment.Single());
        Assert.Equal([(2, null, 3), (1, null, 1)], CarriedAt(DraftStage.Final, _karl));
        Assert.True(session.Raised(nameof(_session.Draft)));
        Assert.True(log.Raised(nameof(vm.ReallocationCarriers)));
    }

    /// <summary>Troisième arme de corps à corps : prévenu, pas bloqué. La réserve n'a pas de limite.</summary>
    [Fact]
    public void Reallocation_WeaponLimitExceeded_Warns()
    {
        Carry(_karl, 71, Sword);
        Carry(_karl, 72, Sword);
        Carry(_otto, 73, Sword);
        var vm = OpenReallocation(Reserve(Sword), Reserve(Sword, sourceId: 22), Reserve(Sword, sourceId: 23));
        Move(vm, "Otto", "Épée", "Réserve");
        Assert.Empty(_dialogs.InfoMessages);

        Move(vm, "Réserve", "Épée", "Karl");

        Assert.Equal(3, vm.ReallocationCarriers[1].Items.Count);
        Assert.Equal([("Limite d'armes dépassée", "Karl dépasse la limite habituelle (2 armes de corps à corps, 2 armes de tir différentes) - à valider si une règle spéciale l'autorise (ex. Combat de Queue chez les Skavens).")],
            _dialogs.InfoMessages);
    }

    /// <summary>Hors de la liste d'équipement : signalé une fois les listes chargées, jamais pour la réserve.</summary>
    [Fact]
    public async Task Reallocation_OutOfListWarning()
    {
        _karl.Warrior.EquipmentListId = 60;
        Carry(_karl, 71, Sword);
        Carry(_karl, 72, Bow);
        Carry(_karl, 73, Bow);
        Carry(_karl, 75, Shade);
        _otto.Warrior.WarriorArchetypeId = 40;
        Carry(_otto, 74, Sword);
        Recruit("Gunther", new EquipmentPick(Sword, null));
        _catalog = _catalog with
        {
            EquipmentListIdsByArchetypeId = new Dictionary<int, int?> { [40] = 60, [42] = 62 },
            GetListItemIdsAsync = id => Task.FromResult<IReadOnlySet<int>>(id == 60 ? new HashSet<int> { 2 } : new HashSet<int> { 1 }),
        };
        var vm = OpenReallocation(Reserve(Bow));
        Assert.All(vm.ReallocationCarriers, c => Assert.False(c.HasOutOfListWarning));
        var log = new PropertyChangedLog(vm);

        await vm.PrepareReallocationAsync();

        Assert.True(log.Raised(nameof(vm.ReallocationCarriers)));
        Assert.Equal([null, "Arc elfique, Ombre cramoisie : hors de la liste d'équipement de Karl.", null, "Épée : hors de la liste d'équipement de Gunther."],
            vm.ReallocationCarriers.Select(c => c.OutOfListWarning));
        Assert.True(vm.ReallocationCarriers[1].HasOutOfListWarning);
    }

    /// <summary>Un Grimoire n'agit qu'à son acquisition : prévenu quand il change de mains, pas chez qui l'avait déjà.</summary>
    [Fact]
    public void Reallocation_SpentTome_Warns()
    {
        Carry(_otto, 71, Tome);
        Recruit("Gunther");
        var vm = OpenReallocation(Reserve(Tome), Reserve(Tome, sourceId: 22));
        Assert.All(vm.ReallocationCarriers, c => Assert.False(c.HasSpentTomeWarning));

        Move(vm, "Réserve", "Grimoire", "Karl");
        Move(vm, "Réserve", "Grimoire", "Gunther");

        Assert.Equal([false, true, false, true], vm.ReallocationCarriers.Select(c => c.HasSpentTomeWarning));
    }

    // --- Enregistrement ----------------------------------------------------------------------------------------------

    /// <summary>Les lignes de guerriers retiennent l'équipement porté à l'ouverture de la Fin de partie.</summary>
    private void ReopenRows()
    {
        for (var i = 0; i < _rows.Count; i++) _rows[i] = Row(_rows[i].Warrior);
    }

    [Fact]
    public async Task Reallocation_Saved_HeroesAndSentences()
    {
        Carry(_karl, 71, Sword, 2);
        Carry(_otto, 72, Sword, material: Gromril);
        ReopenRows();
        _rosterCalls.Returns(nameof(_rosterChanges.ApplyEquipmentChangesAsync), new List<WarriorEquipment> { new() { Item = Bow, Quantity = 2 } });
        var vm = OpenReallocation();
        Move(vm, "Otto", "Épée (G)", "Réserve");
        _rows[1].IsKilledByExploration = true;

        var context = await SaveAsync(vm, SaveStepName.EquipmentReallocation);

        var call = Assert.Single(_rosterCalls.CallsTo(nameof(_rosterChanges.ApplyEquipmentChangesAsync)));
        Assert.Same(_karl.Warrior, call[0]);
        Assert.Equal(new Dictionary<int, int> { [71] = 2 }, call[1]);
        Assert.Equal(["Arc elfique x2 rejoint Karl.", "Épée (G) rejoint Réserve."], context.Sentences);
    }

    /// <summary>La vente a déjà récrit la ligne au reliquat : Réallouer ne la récrit pas.</summary>
    [Fact]
    public async Task Reallocation_SoldLine_LeftToTheSale()
    {
        Carry(_karl, 71, Sword, 3);
        Carry(_karl, 72, Bow);
        ReopenRows();
        _rosterCalls.Returns(nameof(_rosterChanges.ApplyEquipmentChangesAsync), new List<WarriorEquipment>());
        var vm = Open(100);
        Sell(vm, "Épée", 1);
        Enter(vm);
        Move(vm, "Karl", "Épée x2", "Otto", 1);

        await SaveAsync(vm, SaveStepName.EquipmentReallocation);

        Assert.Equal(new Dictionary<int, int> { [72] = 1 }, _rosterCalls.CallsTo(nameof(_rosterChanges.ApplyEquipmentChangesAsync))[0][1]);
    }
}

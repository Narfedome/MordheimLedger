using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Components;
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

    /// <summary>« Karl : Épée x2, Arc elfique », un par porteur ; les Lanciers seulement s'ils portent quelque chose.</summary>
    private List<string> Shown(TradingStepsViewModel vm) =>
        vm.ReallocationCarriers.Where(c => c.Row != Spearmen || c.Items.Count > 0).Select(c => $"{c.Label} : {string.Join(", ", c.Items.Select(i => i.Name))}").ToList();

    [Fact]
    public void Reallocation_ReserveThenHeroesThenRecruitsThenGroups()
    {
        Carry(_karl, 71, Sword, 2);
        Carry(Spearmen, 73, Sword);
        Recruit("Gunther", new EquipmentPick(Shade, null));
        Recruit("  ");

        var vm = OpenReallocation(Reserve(Bow));

        Assert.True(vm.HasEligibleReallocationCarriers);
        Assert.Equal(["Réserve : Arc elfique", "Karl : Épée x2", "Otto : ", "Gunther : Ombre cramoisie", "Champion : ", "Lanciers ×1 : Épée"], Shown(vm));
    }

    [Fact]
    public void Reallocation_NobodyToEquip_NoStep()
    {
        var vm = OpenReallocation(Reserve(Bow));
        Leaves(Spearmen, WarriorStatus.Dead);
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
        Assert.Equal(["Karl", "Otto", "Lanciers ×1"], destinations);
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
        Assert.Equal(["Réserve : Ombre cramoisie x2, Épée", "Karl : Épée x2", "Otto : "], Shown(vm));
        Assert.Equal([(2, null, 2)], CarriedAt(DraftStage.Final, _karl));

        Move(vm, "Réserve", "Épée", "Otto");
        Move(vm, "Réserve", "Ombre cramoisie x2", "Otto", 2);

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
        Assert.Single(_dialogs.ActionSheetTitles);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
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
        Assert.Equal(["Réserve : Épée x2", "Karl : Épée, Ombre cramoisie", "Otto : Carte", "Gunther : Arc elfique"], Shown(vm));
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
        Assert.Equal([null, "Arc elfique, Ombre cramoisie : hors de la liste d'équipement de Karl.", null, "Épée : hors de la liste d'équipement de Gunther.", null],
            vm.ReallocationCarriers.Select(c => c.OutOfListWarning));
        Assert.True(vm.ReallocationCarriers[1].HasOutOfListWarning);
    }

    /// <summary>Un objet divers est réservé aux Héros, recrues comprises ; un groupe est prévenu, sauf si sa liste le cite.</summary>
    [Theory]
    [InlineData(false, "Arc elfique, Corde : hors de la liste d'équipement de Lanciers.")]
    [InlineData(true, "Arc elfique : hors de la liste d'équipement de Lanciers.")]
    public async Task Reallocation_HeroesOnlyItem_WarnsForAGroup(bool isInTheirList, string expected)
    {
        var rope = new EquipmentItem { Id = 40, Name = "Corde", Category = EquipmentCategory.MiscellaneousEquipment };
        Spearmen.Warrior.EquipmentListId = 60;
        Carry(Spearmen, 71, Bow);
        Carry(Spearmen, 72, rope);
        Carry(_karl, 73, rope);
        Recruit("Gunther", new EquipmentPick(rope, null));
        _catalog = _catalog with { GetListItemIdsAsync = _ => Task.FromResult<IReadOnlySet<int>>(isInTheirList ? new HashSet<int> { rope.Id } : new HashSet<int>()) };
        var vm = OpenReallocation(Reserve(rope));

        await vm.PrepareReallocationAsync();

        Assert.Equal([null, null, null, null, expected], vm.ReallocationCarriers.Select(c => c.OutOfListWarning));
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

        Assert.Equal([false, true, false, true, false], vm.ReallocationCarriers.Select(c => c.HasSpentTomeWarning));
    }

    // --- Groupes d'Hommes de main ------------------------------------------------------------------------------------

    /// <summary>Trois Lanciers à la place de la figurine seule.</summary>
    private void ThreeSpearmen(params SpecialRuleChip[] rules) =>
        _rows[2] = new WarriorOutcomeRow(AppText.Instance, new Warrior { Id = 3, Name = "Lanciers", HeadCount = 3 }, "Type", gainsExperience: true, specialRules: rules);

    /// <summary>Ce que font au brouillon une blessure mortelle ou un renvoi, dont les étapes sont absentes ici.</summary>
    private void Leaves(WarriorOutcomeRow row, WarriorStatus status) => _session.Register(
        new DelegateDraftContributor(DraftStage.AfterExploration, draft => draft.UpdateWarrior(row.Warrior.Id, w => w with { Status = status })));

    private WarriorEquipment CarryAsGroup(int lineId, EquipmentItem item)
    {
        var line = Carry(Spearmen, lineId, item);
        ReopenRows();
        return line;
    }

    /// <summary>Trois arcs pris dans deux lignes de la réserve, la ligne choisie d'abord : un par figurine, sans rien demander.</summary>
    [Fact]
    public void Reallocation_ReserveToGroup_OneCopyPerModel()
    {
        ThreeSpearmen();
        var vm = OpenReallocation(Reserve(Bow), Reserve(Sword), Reserve(Bow, 4, sourceId: 22));

        Move(vm, "Réserve", "Arc elfique", "Lanciers ×3");

        Assert.Equal(["Réserve : Épée, Arc elfique x2", "Karl : ", "Otto : ", "Lanciers ×3 : Arc elfique"], Shown(vm));
        Assert.Equal([("Épée", 1), ("Arc elfique", 2)], ReserveAt(DraftStage.Final));
        Assert.Equal([(1, null, 1)], CarriedAt(DraftStage.Final, Spearmen));
        Assert.Empty(_dialogs.Prompts);
        Assert.Empty(_dialogs.InfoMessages);
    }

    [Fact]
    public void Reallocation_NotEnoughForTheGroup_NothingMoves()
    {
        ThreeSpearmen();
        Carry(_karl, 71, Sword, 2);
        var vm = OpenReallocation(Reserve(Bow, 2));

        Move(vm, "Réserve", "Arc elfique x2", "Lanciers ×3");
        Move(vm, "Karl", "Épée x2", "Lanciers ×3", 2);

        Assert.Equal([("Pas assez d'exemplaires", "Il faut 3 × Arc elfique pour équiper Lanciers (un par figurine) : 2 disponible(s)."),
            ("Pas assez d'exemplaires", "Il faut 3 × Épée pour équiper Lanciers (un par figurine) : 2 disponible(s).")], _dialogs.InfoMessages);
        Assert.Equal(["Réserve : Arc elfique x2", "Karl : Épée x2", "Otto : "], Shown(vm));
        Assert.Equal([("Arc elfique", 2)], ReserveAt(DraftStage.Final));
    }

    /// <summary>Autre matériau, autre valeur trouvée : ce ne sont pas les mêmes objets.</summary>
    [Fact]
    public void Reallocation_OtherMaterialInTheReserve_NotCounted()
    {
        ThreeSpearmen();
        var vm = OpenReallocation(Reserve(Sword, 2), new ReserveLine(Sword, Gromril, 1, ReserveLineOrigin.PreExisting, sourceId: 22),
            new ReserveLine(Sword, null, 1, ReserveLineOrigin.PreExisting, sourceId: 23, foundValueOverride: 90));

        Move(vm, "Réserve", "Épée x2", "Lanciers ×3");

        Assert.EndsWith(": 2 disponible(s).", Assert.Single(_dialogs.InfoMessages).Item2);
    }

    [Fact]
    public void Reallocation_HeroStackToGroup_KeepsTheRest()
    {
        ThreeSpearmen();
        Carry(_karl, 71, Sword, 4);
        var vm = OpenReallocation();

        Move(vm, "Karl", "Épée x4", "Lanciers ×3");

        Assert.Equal(["Réserve : ", "Karl : Épée", "Otto : ", "Lanciers ×3 : Épée"], Shown(vm));
        Assert.Equal([(2, null, 1)], CarriedAt(DraftStage.Final, _karl));
        Assert.Equal([(2, null, 1)], CarriedAt(DraftStage.Final, Spearmen));
    }

    /// <summary>Un groupe rend un exemplaire par figurine ; un Héros n'en garde qu'un, le reste va à la réserve. La fiche du groupe
    /// n'a pas changé : les étapes d'avant la relisent.</summary>
    [Theory]
    [InlineData("Réserve", 3, 0)]
    [InlineData("Karl", 2, 1)]
    public void Reallocation_GroupGives_OneCopyPerModel(string to, int inReserve, int onKarl)
    {
        ThreeSpearmen();
        var line = CarryAsGroup(71, Sword);
        var vm = OpenReallocation();

        Move(vm, "Lanciers", "Épée", to);

        Assert.Equal([("Épée", inReserve)], ReserveAt(DraftStage.Final));
        Assert.Equal(onKarl, _rows[0].Warrior.Equipment.Sum(e => e.Quantity));
        Assert.Empty(CarriedAt(DraftStage.Final, Spearmen));
        Assert.Empty(vm.ReallocatedEquipmentOf(Spearmen));
        Assert.Same(line, Assert.Single(Spearmen.Warrior.Equipment));

        vm.OnLeavingBack(StepKind.EquipmentReallocation);

        Assert.Equal(["Réserve : ", "Karl : ", "Otto : ", "Lanciers ×3 : Épée"], Shown(vm));
        Assert.Same(line, Assert.Single(vm.ReallocatedEquipmentOf(Spearmen)));
    }

    /// <summary>D'un groupe de trois à un groupe de deux : le troisième exemplaire va à la réserve. L'inverse est refusé.</summary>
    [Fact]
    public void Reallocation_GroupToGroup()
    {
        ThreeSpearmen();
        Carry(Spearmen, 71, Sword);
        _rows.Add(Row(new Warrior { Id = 4, Name = "Archers", HeadCount = 2 }));
        Carry(_rows[3], 72, Bow);
        var vm = OpenReallocation();

        Move(vm, "Archers", "Arc elfique", "Lanciers ×3");
        Assert.Single(_dialogs.InfoMessages);
        Move(vm, "Lanciers", "Épée", "Archers ×2");

        Assert.Equal(["Réserve : Épée", "Karl : ", "Otto : ", "Archers ×2 : Arc elfique, Épée"], Shown(vm));
        Assert.Equal([("Épée", 1)], ReserveAt(DraftStage.Final));
    }

    /// <summary>Un groupe mort, renvoyé en entier ou qui ne porte pas d'équipement n'est pas
    /// proposé, sauf s'il en a à rendre.</summary>
    [Fact]
    public void Reallocation_GroupsOffered()
    {
        ThreeSpearmen(new SpecialRuleChip { Item = new SpecialRule { OfficialId = "rule.no-equipment" }, Name = "Pas d'équipement" });
        Assert.DoesNotContain(OpenReallocation().ReallocationCarriers, c => c.IsGroup);

        Carry(Spearmen, 71, Sword);
        _rows.Add(Row(new Warrior { Id = 4, Name = "Morts", HeadCount = 2 }));
        _rows.Add(Row(new Warrior { Id = 5, Name = "Partis", HeadCount = 2 }));
        var vm = OpenReallocation();
        Leaves(_rows[3], WarriorStatus.Dead);
        Leaves(_rows[4], WarriorStatus.Retired);
        Assert.Equal(["Lanciers"], vm.ReallocationCarriers.Where(c => c.IsGroup).Select(c => c.Name));
    }

    [Fact]
    public void Reallocation_GroupWeaponLimitExceeded_Warns()
    {
        ThreeSpearmen();
        Carry(Spearmen, 71, Sword);
        Carry(Spearmen, 72, Sword);
        var vm = OpenReallocation(Reserve(Sword, 3));

        Move(vm, "Réserve", "Épée x3", "Lanciers ×3");

        Assert.StartsWith("Lanciers dépasse", Assert.Single(_dialogs.InfoMessages).Item2);
    }

    /// <summary>Seul un groupe touché est récrit, avec ce que Réallouer lui laisse.</summary>
    [Fact]
    public async Task Reallocation_Group_Saved()
    {
        ThreeSpearmen();
        Carry(Spearmen, 71, Sword);
        _rows.Add(Row(new Warrior { Id = 4, Name = "Archers", HeadCount = 2 }));
        ReopenRows();
        _rosterCalls.Returns(nameof(_rosterChanges.ApplyEquipmentChangesAsync), new List<WarriorEquipment>());
        var vm = OpenReallocation(Reserve(Bow, 3));
        Move(vm, "Lanciers", "Épée", "Réserve");
        Move(vm, "Réserve", "Arc elfique x3", "Lanciers ×3");

        await SaveAsync(vm, SaveStepName.EquipmentReallocation);

        var calls = _rosterCalls.CallsTo(nameof(_rosterChanges.ApplyEquipmentChangesAsync));
        Assert.Equal(["Karl", "Otto", "Lanciers"], calls.Select(c => ((Warrior)c[0]!).Name));
        Assert.Equal(new Dictionary<int, int> { [71] = 1 }, calls[2][1]);
        Assert.Equal(["Arc elfique"], Spearmen.Warrior.Equipment.Select(e => e.Name));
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

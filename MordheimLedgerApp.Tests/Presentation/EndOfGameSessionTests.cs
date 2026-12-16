using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Tests.Presentation;

public class EndOfGameSessionTests
{
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée", Cost = 10 };
    private static readonly EquipmentItem Axe = new() { Id = 2, Name = "Hache", Cost = 5 };
    private static readonly SpecialRule Gromril = new() { Id = 50, Name = "Gromril", CostMultiplier = 3, Abbreviation = "G" };
    private static readonly EquipmentItem Herbs = new() { Id = 3, Name = "Herbes curatives" };
    private static readonly EquipmentItem Mandrake = new() { Id = 4, Name = "Racine de Mandragore" };
    private static readonly EquipmentItem Rope = new() { Id = 5, Name = "Corde" };

    private static WarbandSnapshot Opening(int treasury = 100) => new(7, treasury, 3, new List<ReserveLine>
    {
        new(Sword, null, 2, ReserveLineOrigin.PreExisting, sourceId: 11),
        new(Axe, null, 1, ReserveLineOrigin.PreExisting, sourceId: 12),
    });

    private static List<(int ItemId, int Quantity, int? SourceId)> Lines(WarbandDraft draft) =>
        draft.Reserve.Lines.Select(l => (l.Item.Id, l.Quantity, l.SourceId)).ToList();

    [Fact]
    public void Draft_Opening_EqualsSnapshot()
    {
        var session = new EndOfGameSession(Opening(treasury: 100));

        var draft = session.Draft(DraftStage.Opening);

        Assert.Equal(new List<(int, int, int?)> { (1, 2, 11), (2, 1, 12) }, Lines(draft));
        Assert.Equal(100, draft.Treasury);
        Assert.Equal(3, draft.Wyrdstone);
    }

    [Fact]
    public void Draft_AppliesContributorsUpToStage()
    {
        var session = new EndOfGameSession(new WarbandSnapshot(7, 100, 0, new List<ReserveLine>()));
        session.Register(new DelegateDraftContributor(DraftStage.AfterSales,
            d => d.Reserve.ConsumeUpTo(Sword.Id, null, 1)));
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales,
            d => d.Reserve.Add(Sword, null, 1, ReserveLineOrigin.Purchase)));

        Assert.Equal(1, session.Draft(DraftStage.BeforeSales).Reserve.TotalQuantity(Sword.Id, null));
        Assert.Equal(0, session.Draft(DraftStage.Final).Reserve.TotalQuantity(Sword.Id, null));
    }

    [Fact]
    public void Draft_SameStage_RegistrationOrder()
    {
        var session = new EndOfGameSession(Opening());
        session.Register(new DelegateDraftContributor(DraftStage.AfterRecruitment,
            d => d.Reserve.ConsumeUpTo(Sword.Id, null, 2)));
        session.Register(new DelegateDraftContributor(DraftStage.AfterRecruitment,
            d => d.Reserve.Add(Sword, null, 1, ReserveLineOrigin.Reallocation)));

        var draft = session.Draft(DraftStage.AfterRecruitment);

        // Dans l'ordre inverse, le retrait aurait pris l'exemplaire ajouté et laissé une ligne d'avant la partie.
        Assert.Equal(new List<(int, int, int?)> { (2, 1, 12), (1, 1, null) }, Lines(draft));
    }

    [Fact]
    public void Draft_NeverMutatesOpening()
    {
        var opening = Opening();
        var session = new EndOfGameSession(opening);
        session.Register(new DelegateDraftContributor(DraftStage.AfterSales,
            d => d.Reserve.RemoveByKey(new ReserveLineKey(11, Sword.Id, null, null, ReserveLineOrigin.PreExisting), 1)));
        session.Register(new DelegateDraftContributor(DraftStage.Final, d => d.Reserve.RemoveSource(12)));

        session.Draft(DraftStage.Final);

        Assert.Same(opening, session.Opening);
        Assert.Equal(new List<(int, int, int?)> { (1, 2, 11), (2, 1, 12) },
            opening.Reserve.Select(l => (l.Item.Id, l.Quantity, l.SourceId)).ToList());
    }

    [Fact]
    public void NotifyDecisionsChanged_RaisesDraftChanged()
    {
        var session = new EndOfGameSession(Opening());
        var changed = new List<string?>();
        session.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        session.NotifyDecisionsChanged();

        Assert.Equal(new List<string?> { "Draft" }, changed);
    }

    [Fact]
    public void Draft_DecisionWithoutTarget_IgnoredNotErased()
    {
        var bought = false;
        var session = new EndOfGameSession(new WarbandSnapshot(7, 100, 0, new List<ReserveLine>()));
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales, d =>
        {
            if (bought) d.Reserve.Add(Sword, null, 2, ReserveLineOrigin.Purchase);
        }));
        var sale = new ReserveLineKey(null, Sword.Id, null, null, ReserveLineOrigin.Purchase);
        session.Register(new DelegateDraftContributor(DraftStage.AfterSales, d => d.Reserve.RemoveByKey(sale, 1)));

        var withoutTarget = session.Draft(DraftStage.Final);
        bought = true;
        var withTarget = session.Draft(DraftStage.Final);

        Assert.Empty(withoutTarget.Reserve.Lines);
        Assert.Equal(1, withTarget.Reserve.TotalQuantity(Sword.Id, null));
    }

    private static WarbandDraft FinalDraft(WarbandSnapshot opening, Action<WarbandDraft> decisions)
    {
        var session = new EndOfGameSession(opening);
        session.Register(new DelegateDraftContributor(DraftStage.Final, decisions));
        return session.Draft(DraftStage.Final);
    }

    private static List<(int ItemId, int? MaterialRuleId, int Quantity, ReserveLineOrigin Origin, int? FoundValue)> Detail(WarbandDraft draft) =>
        draft.Reserve.Lines.Select(l => (l.Item.Id, l.MaterialRule?.Id, l.Quantity, l.Origin, l.FoundValueOverride)).ToList();

    [Fact]
    public void Draft_AddedLines_MergeOnlyWhenIdentical()
    {
        var draft = FinalDraft(new WarbandSnapshot(7, 100, 0, new List<ReserveLine>()), d =>
        {
            d.Reserve.Add(Sword, null, 1, ReserveLineOrigin.Purchase);
            d.Reserve.Add(Axe, null, 1, ReserveLineOrigin.Purchase);
            d.Reserve.Add(Sword, Gromril, 1, ReserveLineOrigin.Purchase);
            d.Reserve.Add(Sword, null, 1, ReserveLineOrigin.Purchase, foundValueOverride: 4);
            d.Reserve.Add(Sword, null, 1, ReserveLineOrigin.Exploration);
            d.Reserve.Add(Sword, null, 2, ReserveLineOrigin.Purchase);
        });

        Assert.Equal(new List<(int, int?, int, ReserveLineOrigin, int?)>
        {
            (1, null, 3, ReserveLineOrigin.Purchase, null),
            (2, null, 1, ReserveLineOrigin.Purchase, null),
            (1, 50, 1, ReserveLineOrigin.Purchase, null),
            (1, null, 1, ReserveLineOrigin.Purchase, 4),
            (1, null, 1, ReserveLineOrigin.Exploration, null),
        }, Detail(draft));
    }

    [Fact]
    public void Draft_AddedLine_NeverMergesWithLineFromBeforeTheGame()
    {
        var draft = FinalDraft(Opening(), d => d.Reserve.Add(Sword, null, 1, ReserveLineOrigin.Purchase));

        Assert.Equal(new List<(int, int, int?)> { (1, 2, 11), (2, 1, 12), (1, 1, null) }, Lines(draft));
    }

    [Fact]
    public void Draft_ZeroQuantity_AddsNothing()
    {
        var draft = FinalDraft(new WarbandSnapshot(7, 100, 0, new List<ReserveLine>()),
            d => d.Reserve.Add(Sword, null, 0, ReserveLineOrigin.Purchase));

        Assert.Empty(draft.Reserve.Lines);
    }

    [Fact]
    public void Draft_QuantitiesCountByItemAndMaterial()
    {
        var draft = FinalDraft(Opening(), d =>
        {
            d.Reserve.Add(Sword, null, 1, ReserveLineOrigin.Purchase);
            d.Reserve.Add(Sword, Gromril, 1, ReserveLineOrigin.Purchase);
        });

        Assert.Equal(3, draft.Reserve.TotalQuantity(Sword.Id, null));
        Assert.Equal(new Dictionary<(int, int?), int> { [(1, null)] = 3, [(2, null)] = 1, [(1, 50)] = 1 }, draft.Reserve.ToPool());
    }

    [Fact]
    public void Draft_ConsumeUpTo_TakesLinesInOrderAndReturnsWhatWasTaken()
    {
        var taken = 0;
        var draft = FinalDraft(Opening(), d =>
        {
            d.Reserve.Add(Sword, null, 1, ReserveLineOrigin.Purchase);
            taken = d.Reserve.ConsumeUpTo(Sword.Id, null, 2);
        });

        Assert.Equal(2, taken);
        Assert.Equal(new List<(int, int, int?)> { (2, 1, 12), (1, 1, null) }, Lines(draft));
    }

    [Fact]
    public void Draft_ConsumeUpTo_MoreThanAvailable_ReturnsAvailable()
    {
        var taken = 0;
        var draft = FinalDraft(Opening(), d => taken = d.Reserve.ConsumeUpTo(Sword.Id, null, 3));

        Assert.Equal(2, taken);
        Assert.Equal(new List<(int, int, int?)> { (2, 1, 12) }, Lines(draft));
    }

    [Fact]
    public void Draft_RemoveSource_RemovesOnlyThatLine()
    {
        var draft = FinalDraft(Opening(), d => d.Reserve.RemoveSource(12));

        Assert.Equal(new List<(int, int, int?)> { (1, 2, 11) }, Lines(draft));
    }

    [Fact]
    public void Draft_SellValue_CountsMaterialFoundValueAndQuantity()
    {
        var draft = FinalDraft(new WarbandSnapshot(7, 100, 0, new List<ReserveLine>()), d =>
        {
            d.Reserve.Add(Sword, null, 2, ReserveLineOrigin.Exploration);
            d.Reserve.Add(Sword, Gromril, 1, ReserveLineOrigin.Exploration);
            d.Reserve.Add(Axe, null, 2, ReserveLineOrigin.Exploration, foundValueOverride: 7);
        });

        Assert.Equal(new List<int> { 20, 30, 14 }, draft.Reserve.Lines.Select(l => l.SellValue).ToList());
    }

    // --- Chargement de l'instantané d'ouverture (WarbandSnapshot.LoadAsync) -----------------------------------------

    [Fact]
    public async Task Load_ItemsTakenFromReserveForTheGame_LeftOutOfOpening()
    {
        var (warbands, calls) = CallRecorder<IWarbandService>.Create();
        calls.Returns(nameof(IWarbandService.GetWarbandAsync), new Warband { Id = 7, GameInProgress = true });
        calls.Returns(nameof(IWarbandService.GetWarbandEquipmentAsync), new List<WarbandEquipment>
        {
            new() { Id = 31, Item = Herbs, Quantity = 2 },
            new() { Id = 32, Item = Mandrake, Quantity = 1 },
            new() { Id = 33, Item = Rope, Quantity = 1 },
        });
        calls.Returns(nameof(IWarbandService.GetGameItemUsesAsync), new List<GameItemUse>
        {
            new() { EquipmentItemId = Herbs.Id, WarbandEquipmentId = 31 },
            new() { EquipmentItemId = Mandrake.Id, WarbandEquipmentId = 32 },
            new() { EquipmentItemId = Rope.Id, WarriorEquipmentId = 99 },
        });

        calls.Returns(nameof(IWarbandService.GetWarriorsAsync), new List<Warrior>());
        var opening = await WarbandSnapshot.LoadAsync(warbands, 7, "fr");

        Assert.Equal([(31, Herbs.Id, 1), (33, Rope.Id, 1)],
            new EndOfGameSession(opening).Draft(DraftStage.Opening).Reserve.Lines.Select(l => (l.SourceId!.Value, l.Item.Id, l.Quantity)));
    }

    [Fact]
    public async Task Load_GameNotStarted_ReserveWhole()
    {
        var (warbands, calls) = CallRecorder<IWarbandService>.Create();
        calls.Returns(nameof(IWarbandService.GetWarbandAsync), new Warband { Id = 7 });
        calls.Returns(nameof(IWarbandService.GetWarbandEquipmentAsync), new List<WarbandEquipment> { new() { Id = 31, Item = Herbs, Quantity = 2 } });

        calls.Returns(nameof(IWarbandService.GetWarriorsAsync), new List<Warrior>());
        var opening = await WarbandSnapshot.LoadAsync(warbands, 7, "fr");

        Assert.Equal(2, Assert.Single(opening.Reserve).Quantity);
    }

    [Fact]
    public async Task Load_WarriorsAsInDatabase()
    {
        var (warbands, calls) = CallRecorder<IWarbandService>.Create();
        calls.Returns(nameof(IWarbandService.GetWarbandAsync), new Warband { Id = 7 });
        calls.Returns(nameof(IWarbandService.GetWarbandEquipmentAsync), new List<WarbandEquipment>());
        calls.Returns(nameof(IWarbandService.GetWarriorsAsync), new List<Warrior>
        {
            new()
            {
                Id = 21, Status = WarriorStatus.Sick, Experience = 9, HeadCount = 1, Movement = 4, WeaponSkill = 4, BallisticSkill = 3,
                Strength = 3, Toughness = 3, Wounds = 1, Initiative = 3, Attacks = 1, Leadership = 7,
                Injuries = [new WarriorInjury { Item = new Injury { Id = 61 } }],
                Skills = [new WarriorSkill { Item = new Skill { Id = 62 } }],
                Spells = [new WarriorSpell { Item = new Spell { Id = 63 } }],
                Equipment = [new WarriorEquipment { Item = Sword, MaterialRule = Gromril, Quantity = 2 }],
            },
        });

        var warrior = Assert.Single((await WarbandSnapshot.LoadAsync(warbands, 7, "fr")).Warriors);

        Assert.Equal((21, WarriorStatus.Sick, 9, 1), (warrior.WarriorId, warrior.Status, warrior.Experience, warrior.HeadCount));
        Assert.Equal([61], warrior.InjuryIds);
        Assert.Equal([62], warrior.SkillIds);
        Assert.Equal([63], warrior.SpellIds);
        Assert.Equal([(Sword.Id, (int?)Gromril.Id, 2)], warrior.Equipment);
        Assert.Equal(new CharacteristicProfile(4, 4, 3, 3, 3, 1, 3, 1, 7), warrior.Profile);
    }
}

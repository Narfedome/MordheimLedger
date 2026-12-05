using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Tests.Presentation;

public class EndOfGameSessionTests
{
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée", Cost = 10 };
    private static readonly EquipmentItem Axe = new() { Id = 2, Name = "Hache", Cost = 5 };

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
}

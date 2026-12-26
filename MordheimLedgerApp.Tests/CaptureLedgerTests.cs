using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests;

/// <summary>Captifs de la Fin de partie connectée (v2, lot 4b) : registre de chaque appareil, messages passés à la main
/// de l'un à l'autre (le réseau est couvert par LobbyTests).</summary>
public class CaptureLedgerTests
{
    private readonly CaptureLedger _cyril = new("cyril");
    private readonly CaptureLedger _marc = new("marc");

    /// <summary>Remet à l'autre appareil les messages qu'un appareil vient de produire.</summary>
    private void Deliver(CaptureLedger from, IEnumerable<LobbyOutgoing> outgoing)
    {
        foreach (var message in outgoing)
        {
            var to = message.To == _cyril.Me ? _cyril : _marc;
            Assert.True(to.Apply(new LobbyEvent(from.Me, message.To, message.Kind, message.Payload)));
        }
    }

    [Fact]
    public void Ransom_Offered_ThenPaid_IsSeenTheSameWayOnBothDevices()
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        var held = Assert.Single(_marc.Held);
        Assert.Equal((CaptureStatus.AwaitingOffer, "Ulrike Brandt", "cyril", (int?)null), (held.Status, held.WarriorName, held.OwnerPlayerId, held.OwnerWarriorId));

        Deliver(_marc, _marc.Offer(held.Id, 40));
        var mine = _cyril.FindByWarrior(42)!;
        Assert.Equal((CaptureStatus.Offered, (int?)40), (mine.Status, mine.Amount));

        Deliver(_cyril, _cyril.Answer(mine.Id, accepted: true));
        Assert.Equal(CaptureStatus.Accepted, _marc.Find(held.Id)!.Status);
        Assert.Equal(CaptureStatus.Accepted, _cyril.Find(held.Id)!.Status);
        Assert.Empty(_cyril.Held);
        Assert.Empty(_marc.Mine);
    }

    [Fact]
    public void Refusal_TableDecision_CancelAndChangedCaptor_AreSynchronised()
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        var id = _cyril.FindByWarrior(42)!.Id;
        Deliver(_marc, _marc.Offer(id, 25));
        Deliver(_cyril, _cyril.Answer(id, accepted: false));
        Assert.Equal(CaptureStatus.Refused, _marc.Find(id)!.Status);
        Assert.Empty(_cyril.Answer(id, accepted: true)); // déjà répondu

        Deliver(_cyril, _cyril.Declare(7, "marc", "Klaus", "Jeune Loup", "Les Roses Sanglantes"));
        var klaus = _cyril.FindByWarrior(7)!.Id;
        Deliver(_marc, _marc.GoManual(klaus));
        Assert.Equal(CaptureStatus.Manual, _cyril.Find(klaus)!.Status);
        Assert.Empty(_marc.Offer(klaus, 10)); // plus d'échange une fois à la table

        // Jet changé : la déclaration disparaît chez le capteur.
        Deliver(_cyril, _cyril.Declare(9, "marc", "Hans", "Guerrier", "Les Roses Sanglantes"));
        Deliver(_cyril, _cyril.Cancel(9));
        Assert.Equal(2, _marc.Held.Count);

        // Autre capteur choisi : retirée chez l'ancien, déclarée chez le nouveau.
        var julie = new CaptureLedger("julie");
        var outgoing = _cyril.Declare(42, "julie", "Ulrike Brandt", "Champion", "Les Roses Sanglantes");
        Assert.Equal([LobbyEventKinds.CaptureCancel, LobbyEventKinds.Capture], outgoing.Select(o => o.Kind));
        Assert.True(julie.Apply(new LobbyEvent("cyril", "julie", outgoing[1].Kind, outgoing[1].Payload)));
        Assert.Single(julie.Held);
    }

    [Fact]
    public void PlayerLeaving_SendsTheirPendingExchangesToTheTable_AndForeignMessagesAreIgnored()
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        var id = _cyril.FindByWarrior(42)!.Id;

        Assert.False(_cyril.Apply(new LobbyEvent("julie", "cyril", LobbyEventKinds.RansomOffer,
            LobbyEventKinds.Serialize(new RansomOfferPayload(id, 999))))); // pas le capteur
        Assert.False(_cyril.Apply(new LobbyEvent("marc", "cyril", "inconnu", "{}")));
        Assert.Equal(CaptureStatus.AwaitingOffer, _cyril.Find(id)!.Status);

        Assert.True(_cyril.PlayerLeft("marc"));
        Assert.Equal(CaptureStatus.Manual, _cyril.Find(id)!.Status);
    }

    /// <summary>Recette du 2026-12-11 : l'hôte quitte la partie pendant que le capteur attend la réponse à sa rançon - le
    /// capteur restait bloqué. Partie fermée = tous les échanges en cours passent à la table, les tranchés restent.</summary>
    [Fact]
    public void GameClosed_PendingExchangesGoToTheTable_SettledOnesStay()
    {
        Deliver(_cyril, _cyril.Declare(1, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        Deliver(_cyril, _cyril.Declare(2, "marc", "Gunther Hassel", "Capitaine", "Les Roses Sanglantes"));
        Deliver(_cyril, _cyril.Declare(3, "marc", "Karl", "Champion", "Les Roses Sanglantes"));
        var offered = _marc.Held.Single(c => c.WarriorName == "Gunther Hassel").Id;
        var paid = _marc.Held.Single(c => c.WarriorName == "Karl").Id;
        Deliver(_marc, _marc.Offer(offered, 40));
        Deliver(_marc, _marc.Offer(paid, 30));
        Deliver(_cyril, _cyril.Answer(paid, accepted: true));

        Assert.True(_marc.GameClosed());

        Assert.All(_marc.Held.Where(c => c.Id != paid), c => Assert.Equal(CaptureStatus.Manual, c.Status));
        Assert.Equal(CaptureStatus.Accepted, _marc.Find(paid)!.Status);
        Assert.False(_marc.GameClosed());
    }

    /// <summary>Messages mal formés (contenu absent, vide ou incomplet) : ignorés, sans exception ni changement.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"captureId\":null,\"warriorName\":\"A\",\"roleName\":\"B\",\"warbandName\":\"C\",\"amount\":5,\"accepted\":true}")]
    public void MalformedPayload_IsIgnored_ForEveryKind(string? payload)
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        var before = _marc.Held;

        foreach (var kind in new[]
                 {
                     LobbyEventKinds.Capture, LobbyEventKinds.CaptureCancel, LobbyEventKinds.RansomOffer,
                     LobbyEventKinds.RansomAnswer, LobbyEventKinds.CaptureManual,
                 })
            Assert.False(_marc.Apply(new LobbyEvent("cyril", "marc", kind, payload!)), kind);

        Assert.Equal(before, _marc.Held);
        Assert.Null(LobbyEventKinds.Deserialize<GameResultPayload>(payload!));
    }

    [Fact]
    public void Capture_WithoutAWarriorName_IsIgnored()
    {
        Assert.False(_marc.Apply(new LobbyEvent("cyril", "marc", LobbyEventKinds.Capture,
            "{\"captureId\":\"c1\",\"warriorName\":null,\"roleName\":\"B\",\"warbandName\":\"C\"}")));
        Assert.Empty(_marc.Held);
    }

    /// <summary>Match nul : le vainqueur null est toujours écrit, il reste lisible.</summary>
    [Fact]
    public void Result_Draw_IsStillRead()
    {
        var read = LobbyEventKinds.Deserialize<GameResultPayload>(LobbyEventKinds.Serialize(new GameResultPayload(null)));
        Assert.Equal(new GameResultPayload(null), read);
    }

    /// <summary>Déclaration reçue avec un identifiant déjà connu, du même joueur ou d'un autre : l'échange en cours reste
    /// tel quel, et se poursuit.</summary>
    [Fact]
    public void Capture_WithAKnownId_DoesNotReplaceTheExchange()
    {
        var declared = _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes");
        Deliver(_cyril, declared);
        var id = _cyril.FindByWarrior(42)!.Id;
        Deliver(_marc, _marc.Offer(id, 40));
        var offered = _marc.Find(id);

        Assert.False(_marc.Apply(new LobbyEvent("cyril", "marc", declared[0].Kind, declared[0].Payload)));
        Assert.False(_marc.Apply(new LobbyEvent("julie", "marc", declared[0].Kind, declared[0].Payload)));
        Assert.False(_cyril.Apply(new LobbyEvent("marc", "cyril", declared[0].Kind, declared[0].Payload)));

        Assert.Equal(offered, _marc.Find(id));
        Assert.Equal(42, _cyril.Find(id)!.OwnerWarriorId);
        Deliver(_cyril, _cyril.Answer(id, accepted: true));
        Assert.Equal(CaptureStatus.Accepted, _marc.Find(id)!.Status);
    }

    /// <summary>Le même guerrier déclaré de nouveau (jet annulé puis refait, ou échange passé à la table) est un nouvel
    /// échange, toujours reçu.</summary>
    [Fact]
    public void Capture_DeclaredAgain_IsReceived()
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        Deliver(_cyril, _cyril.Cancel(42));
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        Assert.Equal(CaptureStatus.AwaitingOffer, Assert.Single(_marc.Held).Status);

        Deliver(_marc, _marc.GoManual(_marc.Held[0].Id));
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        Assert.Equal([CaptureStatus.Manual, CaptureStatus.AwaitingOffer], _marc.Held.Select(c => c.Status));
    }

    [Fact]
    public void RansomOffer_Negative_IsIgnored_ZeroIsAccepted()
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        var id = _cyril.FindByWarrior(42)!.Id;

        Assert.False(_cyril.Apply(new LobbyEvent("marc", "cyril", LobbyEventKinds.RansomOffer,
            LobbyEventKinds.Serialize(new RansomOfferPayload(id, -1)))));
        Assert.Equal((CaptureStatus.AwaitingOffer, (int?)null), (_cyril.Find(id)!.Status, _cyril.Find(id)!.Amount));

        Deliver(_marc, _marc.Offer(id, 0));
        Assert.Equal((CaptureStatus.Offered, (int?)0), (_cyril.Find(id)!.Status, _cyril.Find(id)!.Amount));
    }
}

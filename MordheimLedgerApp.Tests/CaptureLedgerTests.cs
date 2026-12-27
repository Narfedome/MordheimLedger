using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests;

/// <summary>Captifs de la Fin de partie connectée (v2, lot 4b) : registre de chaque appareil, messages passés à la main
/// de l'un à l'autre (le réseau est couvert par LobbyTests).</summary>
public partial class CaptureLedgerTests
{
    private readonly CaptureLedger _cyril = new("cyril");
    private readonly CaptureLedger _marc = new("marc");

    /// <summary>Remet à l'autre appareil les messages qu'un appareil vient de produire.</summary>
    private void Deliver(CaptureLedger from, IEnumerable<LobbyOutgoing> outgoing)
    {
        foreach (var message in outgoing)
        {
            var to = message.To == _cyril.Me ? _cyril : _marc;
            Assert.True(to.Apply(new LobbyEvent(from.Me, message.To, message.Kind, message.Payload), out _));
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
        Assert.True(julie.Apply(new LobbyEvent("cyril", "julie", outgoing[1].Kind, outgoing[1].Payload), out _));
        Assert.Single(julie.Held);
    }

    [Fact]
    public void PlayerLeaving_SendsTheirPendingExchangesToTheTable_AndForeignMessagesAreIgnored()
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        var id = _cyril.FindByWarrior(42)!.Id;

        Assert.False(_cyril.Apply(new LobbyEvent("julie", "cyril", LobbyEventKinds.RansomOffer,
            LobbyEventKinds.Serialize(new RansomOfferPayload(id, 999))), out _)); // pas le capteur
        Assert.False(_cyril.Apply(new LobbyEvent("marc", "cyril", "inconnu", "{}"), out _));
        Assert.Equal(CaptureStatus.AwaitingOffer, _cyril.Find(id)!.Status);

        Assert.True(_cyril.KeepOnlyPresent(["cyril", "julie"]));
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

    /// <summary>Un joueur qui a enregistré sa Fin de partie mais reste dans la partie (l'hôte, pour ses invités) : ses échanges en
    /// cours passent à la table des deux côtés, les tranchés restent.</summary>
    [Fact]
    public void Finished_PendingExchangesGoToTheTableOnBothDevices_SettledOnesStay()
    {
        Deliver(_cyril, _cyril.Declare(1, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        Deliver(_cyril, _cyril.Declare(2, "marc", "Gunther Hassel", "Capitaine", "Les Roses Sanglantes"));
        Deliver(_cyril, _cyril.Declare(3, "marc", "Karl", "Champion", "Les Roses Sanglantes"));
        var ids = new[] { 1, 2, 3 }.Select(w => _cyril.FindByWarrior(w)!.Id).ToList();
        Deliver(_marc, _marc.Offer(ids[1], 40));
        Deliver(_marc, _marc.Offer(ids[2], 30));
        Deliver(_cyril, _cyril.Answer(ids[2], accepted: true));

        Deliver(_marc, _marc.Finish());

        CaptureStatus[] expected = [CaptureStatus.Manual, CaptureStatus.Manual, CaptureStatus.Accepted];
        Assert.Equal(expected, ids.Select(id => _marc.Find(id)!.Status));
        Assert.Equal(expected, ids.Select(id => _cyril.Find(id)!.Status));
        Assert.Empty(_marc.AwaitingMe());
        Assert.Empty(_cyril.AwaitingMe());
    }

    /// <summary>Captif déclaré après coup : jamais présenté au capteur, et le propriétaire apprend qu'il se règle à la table.</summary>
    [Fact]
    public void Finished_CaptiveDeclaredAfterwards_GoesToTheTableOnBothDevices()
    {
        Assert.Empty(_marc.Finish());
        var declared = Assert.Single(_cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));

        Assert.True(_marc.Apply(new LobbyEvent("cyril", "marc", declared.Kind, declared.Payload), out var replies));

        Assert.Equal(CaptureStatus.Manual, Assert.Single(_marc.Held).Status);
        Assert.Empty(_marc.AwaitingMe());
        Assert.Equal(("cyril", LobbyEventKinds.CaptureManual), (Assert.Single(replies).To, replies[0].Kind));
        Deliver(_marc, replies);
        Assert.Equal(CaptureStatus.Manual, _cyril.FindByWarrior(42)!.Status);
    }

    /// <summary>Tant que ce joueur n'a pas fini, une déclaration n'appelle aucune réponse.</summary>
    [Fact]
    public void NotFinished_NoReply()
    {
        var declared = Assert.Single(_cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));

        Assert.True(_marc.Apply(new LobbyEvent("cyril", "marc", declared.Kind, declared.Payload), out var replies));

        Assert.Empty(replies);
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
            Assert.False(_marc.Apply(new LobbyEvent("cyril", "marc", kind, payload!), out _), kind);

        Assert.Equal(before, _marc.Held);
        Assert.Null(LobbyEventKinds.Deserialize<GameResultPayload>(payload!));
    }

    [Fact]
    public void Capture_WithoutAWarriorName_IsIgnored()
    {
        Assert.False(_marc.Apply(new LobbyEvent("cyril", "marc", LobbyEventKinds.Capture,
            "{\"captureId\":\"c1\",\"warriorName\":null,\"roleName\":\"B\",\"warbandName\":\"C\"}"), out _));
        Assert.Empty(_marc.Held);
    }

    /// <summary>Noms reçus trop longs : coupés à 100 caractères, l'échange se poursuit.</summary>
    [Fact]
    public void Capture_LongNames_AreCut()
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", new string('a', 101), new string('b', 5000), new string('c', 100)));

        var held = Assert.Single(_marc.Held);
        Assert.Equal((new string('a', 100), new string('b', 100), new string('c', 100)), (held.WarriorName, held.RoleName, held.WarbandName));
    }

    /// <summary>Caractère sur deux unités à la coupe : retiré en entier.</summary>
    [Fact]
    public void Capture_LongName_IsNotCutInsideACharacter()
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", new string('a', 99) + "\U0001F480", "Champion", "Les Roses Sanglantes"));

        Assert.Equal(new string('a', 99), Assert.Single(_marc.Held).WarriorName);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(64, true)]
    [InlineData(65, false)]
    public void Capture_WithAnAbnormalIdLength_IsIgnored(int length, bool accepted)
    {
        var payload = LobbyEventKinds.Serialize(new CapturePayload(new string('1', length), "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));

        Assert.Equal(accepted, _marc.Apply(new LobbyEvent("cyril", "marc", LobbyEventKinds.Capture, payload), out _));

        Assert.Equal(accepted ? 1 : 0, _marc.Held.Count);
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

        Assert.False(_marc.Apply(new LobbyEvent("cyril", "marc", declared[0].Kind, declared[0].Payload), out _));
        Assert.False(_marc.Apply(new LobbyEvent("julie", "marc", declared[0].Kind, declared[0].Payload), out _));
        Assert.False(_cyril.Apply(new LobbyEvent("marc", "cyril", declared[0].Kind, declared[0].Payload), out _));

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
            LobbyEventKinds.Serialize(new RansomOfferPayload(id, -1))), out _));
        Assert.Equal((CaptureStatus.AwaitingOffer, (int?)null), (_cyril.Find(id)!.Status, _cyril.Find(id)!.Amount));

        Deliver(_marc, _marc.Offer(id, 0));
        Assert.Equal((CaptureStatus.Offered, (int?)0), (_cyril.Find(id)!.Status, _cyril.Find(id)!.Amount));
    }

    /// <summary>Échange qui attend ce joueur : chez le capteur, un captif déclaré jusqu'à ce qu'il propose une rançon.</summary>
    [Fact]
    public void AwaitingMe_Captor_DeclaredWithoutOffer()
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        var id = _cyril.FindByWarrior(42)!.Id;

        var awaiting = Assert.Single(_marc.AwaitingMe());
        Assert.Equal((id, ExchangeAwaiting.RansomOffer), (awaiting.CaptureId, awaiting.Kind));
        Assert.Empty(_cyril.AwaitingMe()); // c'est le capteur qu'on attend

        _marc.Offer(id, 40);
        Assert.Empty(_marc.AwaitingMe());
    }

    /// <summary>Chez le propriétaire, une rançon proposée l'attend jusqu'à sa réponse.</summary>
    [Fact]
    public void AwaitingMe_Owner_OfferWithoutAnswer()
    {
        Deliver(_cyril, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        var id = _cyril.FindByWarrior(42)!.Id;
        Deliver(_marc, _marc.Offer(id, 40));

        var awaiting = Assert.Single(_cyril.AwaitingMe());
        Assert.Equal((id, ExchangeAwaiting.RansomAnswer), (awaiting.CaptureId, awaiting.Kind));
        Assert.Empty(_marc.AwaitingMe()); // c'est le propriétaire qu'on attend

        _cyril.Answer(id, accepted: false);
        Assert.Empty(_cyril.AwaitingMe());
    }

    /// <summary>L'ordre est celui des messages reçus, pas celui des déclarations, les deux sortes d'échange mêlées.</summary>
    [Fact]
    public void AwaitingMe_OrderedByArrival()
    {
        Deliver(_cyril, _cyril.Declare(1, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        Deliver(_cyril, _cyril.Declare(2, "marc", "Gunther Hassel", "Capitaine", "Les Roses Sanglantes"));
        var ulrike = _cyril.FindByWarrior(1)!.Id;
        var gunther = _cyril.FindByWarrior(2)!.Id;

        Deliver(_marc, _marc.Offer(gunther, 40));
        Deliver(_marc, _marc.Declare(3, "cyril", "Sigrid", "Championne", "Les Loups de Marc"));
        var sigrid = _marc.FindByWarrior(3)!.Id;
        Deliver(_marc, _marc.Offer(ulrike, 25));

        var awaiting = _cyril.AwaitingMe();
        Assert.Equal([gunther, sigrid, ulrike], awaiting.Select(a => a.CaptureId));
        Assert.Equal([ExchangeAwaiting.RansomAnswer, ExchangeAwaiting.RansomOffer, ExchangeAwaiting.RansomAnswer], awaiting.Select(a => a.Kind));
        Assert.True(awaiting[0].Arrival < awaiting[1].Arrival && awaiting[1].Arrival < awaiting[2].Arrival);
    }

    /// <summary>Un second échange arrive pendant que le premier attend encore : les deux restent, chacun une fois, et une
    /// rançon proposée de nouveau garde sa place dans la file.</summary>
    [Fact]
    public void AwaitingMe_SecondArrivesWhileFirstPending_BothKept()
    {
        Deliver(_cyril, _cyril.Declare(1, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        Deliver(_cyril, _cyril.Declare(2, "marc", "Gunther Hassel", "Capitaine", "Les Roses Sanglantes"));
        var ulrike = _cyril.FindByWarrior(1)!.Id;
        var gunther = _cyril.FindByWarrior(2)!.Id;
        Deliver(_marc, _marc.Offer(ulrike, 40));
        var first = Assert.Single(_cyril.AwaitingMe());

        Deliver(_marc, _marc.Offer(gunther, 25));
        Deliver(_marc, _marc.Offer(ulrike, 30));

        var awaiting = _cyril.AwaitingMe();
        Assert.Equal([ulrike, gunther], awaiting.Select(a => a.CaptureId));
        Assert.Equal(first, awaiting[0]);
        Assert.Equal(30, _cyril.Find(ulrike)!.Amount);

        Deliver(_cyril, _cyril.Answer(ulrike, accepted: true));
        Assert.Equal(gunther, Assert.Single(_cyril.AwaitingMe()).CaptureId);
    }

    /// <summary>Un échange passé à la table (par l'autre joueur, ou parce qu'il est parti), annulé ou réglé n'attend plus
    /// personne.</summary>
    [Fact]
    public void AwaitingMe_ToTableOrSettled_Leaves()
    {
        foreach (var warrior in new[] { 1, 2, 3, 4 })
            Deliver(_cyril, _cyril.Declare(warrior, "marc", $"Guerrier {warrior}", "Champion", "Les Roses Sanglantes"));
        var ids = new[] { 1, 2, 3, 4 }.Select(w => _cyril.FindByWarrior(w)!.Id).ToList();
        Deliver(_marc, _marc.Offer(ids[0], 40));
        Deliver(_marc, _marc.Offer(ids[1], 25));
        Assert.Equal([ids[0], ids[1]], _cyril.AwaitingMe().Select(a => a.CaptureId));
        Assert.Equal([ids[2], ids[3]], _marc.AwaitingMe().Select(a => a.CaptureId));

        Deliver(_marc, _marc.GoManual(ids[0]));
        Assert.Equal([ids[1]], _cyril.AwaitingMe().Select(a => a.CaptureId));
        Deliver(_cyril, _cyril.Answer(ids[1], accepted: true));
        Assert.Empty(_cyril.AwaitingMe());

        Deliver(_cyril, _cyril.Cancel(3));
        Assert.Equal([ids[3]], _marc.AwaitingMe().Select(a => a.CaptureId));
        _marc.KeepOnlyPresent(["marc"]);
        Assert.Empty(_marc.AwaitingMe());
    }

    /// <summary>Joueurs présents dans l'état reçu : seuls les échanges en cours avec un absent passent à la table.</summary>
    [Fact]
    public void KeepOnlyPresent_PendingExchangesWithAbsentPlayers_GoToTheTable_OthersStay()
    {
        var julie = new CaptureLedger("julie");
        Deliver(_cyril, _cyril.Declare(1, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        Deliver(_cyril, _cyril.Declare(2, "marc", "Karl", "Champion", "Les Roses Sanglantes"));
        var toJulie = Assert.Single(_cyril.Declare(3, "julie", "Hans", "Guerrier", "Les Roses Sanglantes"));
        Assert.True(julie.Apply(new LobbyEvent("cyril", "julie", toJulie.Kind, toJulie.Payload), out _));
        var paid = _cyril.FindByWarrior(2)!.Id;
        Deliver(_marc, _marc.Offer(paid, 30));
        Deliver(_cyril, _cyril.Answer(paid, accepted: true));

        Assert.False(_cyril.KeepOnlyPresent(["cyril", "marc", "julie"]));
        Assert.True(_cyril.KeepOnlyPresent(["cyril", "julie"]));

        Assert.Equal([CaptureStatus.Manual, CaptureStatus.Accepted, CaptureStatus.AwaitingOffer],
            new[] { 1, 2, 3 }.Select(w => _cyril.FindByWarrior(w)!.Status));
        Assert.False(_cyril.KeepOnlyPresent(["cyril", "julie"]));
    }
}

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests;

/// <summary>Reprise après un relancement de l'appli : registre des captifs relu, puis renvoi de ce que l'autre joueur a pu ne
/// jamais recevoir. Cyril est le propriétaire, Marc le capteur.</summary>
public partial class CaptureLedgerTests
{
    /// <summary>Remet les messages à l'autre joueur, qui peut en ignorer ; ceux qui ont changé quelque chose chez lui.</summary>
    private static List<string> TryDeliver(CaptureLedger from, CaptureLedger to, IEnumerable<LobbyOutgoing> outgoing) =>
        outgoing.Where(m => to.Apply(new LobbyEvent(from.Me, m.To, m.Kind, m.Payload), out _)).Select(m => m.Kind).ToList();

    private string Declare()
    {
        TryDeliver(_cyril, _marc, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        return _cyril.FindByWarrior(42)!.Id;
    }

    private void Reach(CaptureStatus status)
    {
        var id = Declare();
        if (status is CaptureStatus.Offered or CaptureStatus.Accepted or CaptureStatus.Refused)
            TryDeliver(_marc, _cyril, _marc.Offer(id, 40));
        if (status is CaptureStatus.Accepted or CaptureStatus.Refused)
            TryDeliver(_cyril, _marc, _cyril.Answer(id, status == CaptureStatus.Accepted));
        if (status is CaptureStatus.Manual)
            TryDeliver(_marc, _cyril, _marc.GoManual(id));
    }

    private static CaptureLedger Relaunch(CaptureLedger ledger) => CaptureLedger.FromJson(ledger.ToJson(), ledger.Me);

    // --- Renvoi -------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(CaptureStatus.AwaitingOffer, new[] { "capture" }, new string[0])]
    [InlineData(CaptureStatus.Offered, new[] { "capture" }, new[] { "ransom-offer" })]
    [InlineData(CaptureStatus.Accepted, new[] { "capture", "ransom-answer" }, new string[0])]
    [InlineData(CaptureStatus.Refused, new[] { "capture", "ransom-answer" }, new string[0])]
    [InlineData(CaptureStatus.Manual, new[] { "capture", "capture-manual" }, new[] { "capture-manual" })]
    public void Resync_UpToDatePlayers_MessagesChangeNothing(CaptureStatus status, string[] fromOwner, string[] fromCaptor)
    {
        Reach(status);
        var mine = _cyril.Mine;
        var held = _marc.Held;

        var owner = _cyril.Resync();
        var captor = _marc.Resync();

        Assert.Equal(fromOwner, owner.Select(m => m.Kind));
        Assert.Equal(fromCaptor, captor.Select(m => m.Kind));
        Assert.Empty(TryDeliver(_cyril, _marc, owner));
        Assert.Empty(TryDeliver(_marc, _cyril, captor));
        Assert.Equal(mine, _cyril.Mine);
        Assert.Equal(held, _marc.Held);
        Assert.Equal(status, Assert.Single(_marc.Held).Status);
    }

    [Theory]
    [InlineData(true, CaptureStatus.Accepted)]
    [InlineData(false, CaptureStatus.Refused)]
    public void Resync_LostAnswer_ReachesTheCaptor(bool accepted, CaptureStatus expected)
    {
        var id = Declare();
        TryDeliver(_marc, _cyril, _marc.Offer(id, 40));
        _cyril.Answer(id, accepted); // perdue avec l'appli

        TryDeliver(_cyril, _marc, Relaunch(_cyril).Resync());

        Assert.Equal(expected, _marc.Find(id)!.Status);
    }

    [Fact]
    public void Resync_LostDeclaration_ReachesTheCaptor()
    {
        _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"); // perdue avec l'appli

        TryDeliver(_cyril, _marc, Relaunch(_cyril).Resync());

        var held = Assert.Single(_marc.Held);
        Assert.Equal(("Ulrike Brandt", "Champion", "Les Roses Sanglantes", CaptureStatus.AwaitingOffer),
            (held.WarriorName, held.RoleName, held.WarbandName, held.Status));
    }

    [Fact]
    public void Resync_LostOffer_ReachesTheOwner()
    {
        var id = Declare();
        _marc.Offer(id, 40); // perdue avec l'appli

        TryDeliver(_marc, _cyril, Relaunch(_marc).Resync());

        Assert.Equal((CaptureStatus.Offered, (int?)40), (_cyril.Find(id)!.Status, _cyril.Find(id)!.Amount));
    }

    [Fact]
    public void Resync_LostTableDecision_ReachesTheOther()
    {
        var id = Declare();
        _marc.GoManual(id); // perdu avec l'appli

        TryDeliver(_marc, _cyril, Relaunch(_marc).Resync());

        Assert.Equal(CaptureStatus.Manual, _cyril.Find(id)!.Status);
    }

    /// <summary>Jet changé, puis appli tuée avant que l'annulation parte : renvoyée, elle retire le captif chez le capteur,
    /// une fois.</summary>
    [Fact]
    public void Resync_LostCancellation_ReachesTheCaptor()
    {
        Declare();
        _cyril.Cancel(42); // perdue avec l'appli
        var cyril = Relaunch(_cyril);

        Assert.Equal([LobbyEventKinds.CaptureCancel], TryDeliver(cyril, _marc, cyril.Resync()));

        Assert.Empty(_marc.Held);
        Assert.Empty(TryDeliver(cyril, _marc, Relaunch(cyril).Resync()));
    }

    /// <summary>Capteur changé, puis appli tuée : l'ancien capteur perd le captif, le nouveau le reçoit.</summary>
    [Fact]
    public void Resync_LostChangeOfCaptor_ReachesBoth()
    {
        Declare();
        var julie = new CaptureLedger("julie");
        _cyril.Declare(42, "julie", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"); // perdus avec l'appli

        var resent = Relaunch(_cyril).Resync();
        TryDeliver(_cyril, _marc, resent.Where(m => m.To == "marc"));
        TryDeliver(_cyril, julie, resent.Where(m => m.To == "julie"));

        Assert.Empty(_marc.Held);
        Assert.Equal(CaptureStatus.AwaitingOffer, Assert.Single(julie.Held).Status);
    }

    /// <summary>Un échange passé à la table puis retiré reste à la table chez le capteur, même si l'appli a été tuée avant
    /// que « à la table » parte.</summary>
    [Fact]
    public void Resync_CancelledAtTheTable_StaysThereForTheCaptor()
    {
        var id = Declare();
        _cyril.GoManual(id); // perdu avec l'appli
        Assert.Empty(_cyril.Cancel(42));

        TryDeliver(_cyril, _marc, Relaunch(_cyril).Resync());

        Assert.Equal(CaptureStatus.Manual, Assert.Single(_marc.Held).Status);
        Assert.Empty(TryDeliver(_cyril, _marc, Relaunch(_cyril).Resync()));
    }

    /// <summary>Seules les 50 dernières annulations sont gardées.</summary>
    [Fact]
    public void Resync_Cancellations_AreBounded()
    {
        var cancelled = new List<string>();
        for (var i = 0; i < 60; i++)
        {
            _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes");
            cancelled.Add(Assert.Single(_cyril.Cancel(42)).Payload);
        }

        Assert.Equal(cancelled[10..], Relaunch(_cyril).Resync().Select(m => m.Payload));
    }

    /// <summary>La rançon est tranchée pendant que « à la table » voyage dans l'autre sens : « à la table » l'emporte sur les
    /// deux appareils (le capteur saisit peut-être déjà la rançon à la main), dans chaque ordre d'arrivée.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void TableDecision_CrossingAnAnswer_TableWinsOnBothDevices(bool accepted, bool answerArrivesFirst)
    {
        var id = Declare();
        TryDeliver(_marc, _cyril, _marc.Offer(id, 40));
        var toTable = _marc.GoManual(id);
        var answer = _cyril.Answer(id, accepted);

        if (answerArrivesFirst) TryDeliver(_cyril, _marc, answer);
        TryDeliver(_marc, _cyril, toTable);
        if (!answerArrivesFirst) TryDeliver(_cyril, _marc, answer);

        Assert.Equal((CaptureStatus.Manual, CaptureStatus.Manual), (_cyril.Find(id)!.Status, _marc.Find(id)!.Status));
        Assert.Empty(TryDeliver(_cyril, _marc, _cyril.Resync()));
        Assert.Empty(TryDeliver(_marc, _cyril, _marc.Resync()));
    }

    /// <summary>État des deux appareils et messages encore en route dans chaque sens. Done : actions déjà faites.</summary>
    private sealed record World(string Owner, string Captor, LobbyOutgoing[] ToCaptor, LobbyOutgoing[] ToOwner, int Done);

    /// <summary>Actions du propriétaire puis du capteur, chacune au plus une fois par déroulement, sur le dernier échange que
    /// chacun connaît. Relancer l'appli perd ses messages en route et renvoie Resync.</summary>
    private static readonly (string Name, bool ByOwner, Func<CaptureLedger, IReadOnlyList<LobbyOutgoing>> Act)[] Actions =
    [
        ("payer", true, l => l.Answer(LastMine(l), accepted: true)),
        ("refuser", true, l => l.Answer(LastMine(l), accepted: false)),
        ("table (propriétaire)", true, l => l.GoManual(LastMine(l))),
        ("annuler", true, l => l.Cancel(42)),
        ("redéclarer", true, l => l.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes")),
        (RelaunchOwner, true, l => l.Resync()),
        ("proposer 40", false, l => l.Offer(LastHeld(l), 40)),
        ("proposer 30", false, l => l.Offer(LastHeld(l), 30)),
        ("table (capteur)", false, l => l.GoManual(LastHeld(l))),
        (RelaunchCaptor, false, l => l.Resync()),
    ];

    private static string LastMine(CaptureLedger ledger) => ledger.FindByWarrior(42)?.Id ?? "";

    private static string LastHeld(CaptureLedger ledger) => ledger.Held.LastOrDefault()?.Id ?? "";

    private const string RelaunchOwner = "relancer (propriétaire)";
    private const string RelaunchCaptor = "relancer (capteur)";

    /// <summary>Tous les croisements : une fois les messages arrivés, quel que soit leur ordre, les deux appareils sont
    /// d'accord sur chaque échange, issue et rançon payée. Annulé une fois à la table, un échange y reste chez le
    /// capteur. Toutes les actions à la fois feraient trop d'états : chaque cas en laisse une de côté.</summary>
    [Theory]
    [InlineData("redéclarer")]
    [InlineData("proposer 30")]
    public void EveryCrossing_BothDevicesEndUpAgreeing(string leftOut)
    {
        var actions = Actions.Where(a => a.Name != leftOut).ToArray();
        Assert.Equal(Actions.Length - 1, actions.Length);
        var declaration = _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes");
        var id = _cyril.FindByWarrior(42)!.Id;
        var seen = new HashSet<string>();
        var toVisit = new Stack<(World World, string Path)>();
        toVisit.Push((new World(_cyril.ToJson(), _marc.ToJson(), [.. declaration], [], 0), "déclarer"));

        while (toVisit.TryPop(out var visit))
        {
            var (world, path) = visit;
            var state = string.Join('|', world.Owner, world.Captor, world.Done,
                string.Join(',', world.ToCaptor.Select(m => m.Kind + m.Payload)), string.Join(',', world.ToOwner.Select(m => m.Kind + m.Payload)));
            // L'échange redéclaré, un seul par déroulement, a un identifiant tiré au hasard.
            if (!seen.Add(Regex.Replace(state.Replace(id, "premier"), "[0-9a-f]{32}", "second"))) continue;
            if (world.ToCaptor.Length == 0 && world.ToOwner.Length == 0) AssertAgree(world, path);
            if (world.ToCaptor.Length > 0)
            {
                var captor = CaptureLedger.FromJson(world.Captor, "marc");
                TryDeliver(_cyril, captor, world.ToCaptor[..1]);
                toVisit.Push((world with { Captor = captor.ToJson(), ToCaptor = world.ToCaptor[1..] }, $"{path} > reçu par le capteur"));
            }
            if (world.ToOwner.Length > 0)
            {
                var owner = CaptureLedger.FromJson(world.Owner, "cyril");
                TryDeliver(_marc, owner, world.ToOwner[..1]);
                toVisit.Push((world with { Owner = owner.ToJson(), ToOwner = world.ToOwner[1..] }, $"{path} > reçu par le propriétaire"));
            }
            for (var i = 0; i < actions.Length; i++)
                if ((world.Done & (1 << i)) == 0)
                    toVisit.Push((Act(world with { Done = world.Done | (1 << i) }, actions[i]), $"{path} > {actions[i].Name}"));
        }
        Assert.True(seen.Count > 1000, $"{seen.Count} états parcourus");
    }

    private static World Act(World world, (string Name, bool ByOwner, Func<CaptureLedger, IReadOnlyList<LobbyOutgoing>> Act) action)
    {
        if (action.ByOwner)
        {
            var owner = CaptureLedger.FromJson(world.Owner, "cyril");
            var sent = action.Act(owner);
            return world with { Owner = owner.ToJson(), ToCaptor = [.. action.Name == RelaunchOwner ? [] : world.ToCaptor, .. sent] };
        }
        var captor = CaptureLedger.FromJson(world.Captor, "marc");
        var outgoing = action.Act(captor);
        return world with { Captor = captor.ToJson(), ToOwner = [.. action.Name == RelaunchCaptor ? [] : world.ToOwner, .. outgoing] };
    }

    private static void AssertAgree(World world, string path)
    {
        var owner = CaptureLedger.FromJson(world.Owner, "cyril");
        var captor = CaptureLedger.FromJson(world.Captor, "marc");
        foreach (var id in owner.Mine.Concat(captor.Held).Select(c => c.Id).Distinct())
        {
            var (mine, held) = (owner.Find(id), captor.Find(id));
            var agree = mine is null
                ? held is { Status: CaptureStatus.Manual }
                : held?.Status == mine.Status && (mine.Status != CaptureStatus.Accepted || held.Amount == mine.Amount);
            Assert.True(agree, $"{mine?.Status} {mine?.Amount} / {held?.Status} {held?.Amount} : {path}");
        }
    }

    /// <summary>Un échange conclu ne repasse plus à la table : l'autre joueur ne le suivrait pas.</summary>
    [Fact]
    public void GoManual_OnASettledExchange_DoesNothing()
    {
        Reach(CaptureStatus.Accepted);
        var id = _cyril.FindByWarrior(42)!.Id;

        Assert.Empty(_cyril.GoManual(id));

        Assert.Equal(CaptureStatus.Accepted, _cyril.Find(id)!.Status);
    }

    /// <summary>Une réponse à un échange pour lequel aucune rançon n'a été proposée est ignorée, même à la table.</summary>
    [Fact]
    public void Answer_WithoutAnyOffer_IsIgnored()
    {
        Reach(CaptureStatus.Manual);
        var id = _cyril.FindByWarrior(42)!.Id;

        Assert.False(_marc.Apply(new LobbyEvent("cyril", "marc", LobbyEventKinds.RansomAnswer,
            LobbyEventKinds.Serialize(new RansomAnswerPayload(id, true, 40))), out _));

        Assert.Equal(CaptureStatus.Manual, _marc.Find(id)!.Status);
    }

    private static LobbyEvent AnswerFromCyril(string id, bool accepted, int amount) => new("cyril", "marc", LobbyEventKinds.RansomAnswer,
        LobbyEventKinds.Serialize(new RansomAnswerPayload(id, accepted, amount)));

    /// <summary>Le capteur n'encaisse que ce qu'il a demandé : une réponse à un autre montant, ou sans montant, est ignorée.</summary>
    [Theory]
    [InlineData("""{"captureId":"c1","accepted":true,"amount":39}""")]
    [InlineData("""{"captureId":"c1","accepted":true,"amount":2147483647}""")]
    [InlineData("""{"captureId":"c1","accepted":false,"amount":0}""")]
    [InlineData("""{"captureId":"c1","accepted":true}""")]
    public void Answer_ToAnAmountNeverOffered_IsIgnored(string answer)
    {
        TryDeliver(_cyril, _marc, [new LobbyOutgoing("marc", LobbyEventKinds.Capture,
            LobbyEventKinds.Serialize(new CapturePayload("c1", "Ulrike Brandt", "Champion", "Les Roses Sanglantes")))]);
        _marc.Offer("c1", 40);

        Assert.False(_marc.Apply(new LobbyEvent("cyril", "marc", LobbyEventKinds.RansomAnswer, answer), out _));

        Assert.Equal((CaptureStatus.Offered, (int?)40), (_marc.Find("c1")!.Status, _marc.Find("c1")!.Amount));
    }

    /// <summary>Le propriétaire répond à 40 pendant que la nouvelle proposition, 30, voyage : 40 des deux côtés, appli du
    /// capteur relancée ou non entre-temps.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void Answer_CrossingANewOffer_KeepsTheAmountAnswered(bool accepted, bool relaunched)
    {
        var id = Declare();
        TryDeliver(_marc, _cyril, _marc.Offer(id, 40));
        var newOffer = _marc.Offer(id, 30);
        var answer = _cyril.Answer(id, accepted);
        var marc = relaunched ? Relaunch(_marc) : _marc;

        TryDeliver(_marc, _cyril, newOffer);
        TryDeliver(_cyril, marc, answer);

        var expected = (accepted ? CaptureStatus.Accepted : CaptureStatus.Refused, (int?)40);
        Assert.Equal(expected, (_cyril.Find(id)!.Status, _cyril.Find(id)!.Amount));
        Assert.Equal(expected, (marc.Find(id)!.Status, marc.Find(id)!.Amount));
    }

    /// <summary>Seuls les 50 derniers montants proposés sont gardés ; proposer deux fois le même n'en prend qu'un.</summary>
    [Fact]
    public void OfferedAmounts_AreBounded()
    {
        var id = Declare();
        for (var amount = 1; amount <= 60; amount++) _marc.Offer(id, amount);
        _marc.Offer(id, 60);
        var marc = Relaunch(_marc);

        Assert.False(marc.Apply(AnswerFromCyril(id, accepted: true, 10), out _));
        Assert.True(marc.Apply(AnswerFromCyril(id, accepted: true, 11), out _));

        Assert.Equal((CaptureStatus.Accepted, (int?)11), (marc.Find(id)!.Status, marc.Find(id)!.Amount));
    }

    /// <summary>Rançon payée, appli relancée, même guerrier déclaré de nouveau au même capteur (la Fin de partie est à
    /// ressaisir) : ni second captif, ni second paiement.</summary>
    [Fact]
    public void Relaunched_SameWarriorDeclaredAgain_KeepsThePaidExchange()
    {
        Reach(CaptureStatus.Accepted);
        var cyril = Relaunch(_cyril);

        Assert.Empty(cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        TryDeliver(cyril, _marc, cyril.Resync());

        Assert.Equal((CaptureStatus.Accepted, (int?)40), (cyril.FindByWarrior(42)!.Status, cyril.FindByWarrior(42)!.Amount));
        Assert.Equal((CaptureStatus.Accepted, (int?)40), (Assert.Single(_marc.Held).Status, _marc.Held[0].Amount));
    }

    // --- Registre gardé -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(CaptureStatus.AwaitingOffer)]
    [InlineData(CaptureStatus.Offered)]
    [InlineData(CaptureStatus.Accepted)]
    [InlineData(CaptureStatus.Refused)]
    [InlineData(CaptureStatus.Manual)]
    public void Json_RoundTrip_KeepsEveryExchange(CaptureStatus status)
    {
        Reach(status);

        Assert.Equal(_cyril.Mine, Relaunch(_cyril).Mine);
        Assert.Equal(_marc.Held, Relaunch(_marc).Held);
        Assert.Equal(status, Assert.Single(Relaunch(_marc).Held).Status);
    }

    /// <summary>Ordre d'arrivée gardé, et un échange reçu après la relecture prend place derrière.</summary>
    [Fact]
    public void Json_RoundTrip_KeepsArrivalOrder_AndItsNumbering()
    {
        foreach (var warrior in new[] { 1, 2 })
            TryDeliver(_cyril, _marc, _cyril.Declare(warrior, "marc", $"Guerrier {warrior}", "Champion", "Les Roses Sanglantes"));
        var before = _marc.AwaitingMe();
        var marc = Relaunch(_marc);

        TryDeliver(_cyril, marc, _cyril.Declare(3, "marc", "Guerrier 3", "Champion", "Les Roses Sanglantes"));

        var awaiting = marc.AwaitingMe();
        Assert.Equal(before, awaiting.Take(2));
        Assert.Equal(["Guerrier 1", "Guerrier 2", "Guerrier 3"], awaiting.Select(a => marc.Find(a.CaptureId)!.WarriorName));
        Assert.Equal([1L, 2L, 3L], awaiting.Select(a => a.Arrival));
    }

    [Fact]
    public void Json_RoundTrip_FinishedPlayer_StaysFinished()
    {
        _marc.Finish();
        var marc = Relaunch(_marc);

        TryDeliver(_cyril, marc, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));

        Assert.Equal(CaptureStatus.Manual, Assert.Single(marc.Held).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pas du json")]
    [InlineData("[1,2]")]
    [InlineData("null")]
    [InlineData("{}")]
    public void Json_Garbage_IsAnEmptyLedger(string? json)
    {
        var ledger = CaptureLedger.FromJson(json, "marc");

        Assert.Equal("marc", ledger.Me);
        Assert.Empty(ledger.Held);
        Assert.Empty(ledger.Mine);
    }

    [Fact]
    public void Json_OfAnotherPlayer_IsIgnored()
    {
        Reach(CaptureStatus.Accepted);

        Assert.Empty(CaptureLedger.FromJson(_marc.ToJson(), "cyril").Mine);
        Assert.Empty(CaptureLedger.FromJson(_marc.ToJson(), "julie").Held);
    }

    /// <summary>Un échange abîmé rend tout le registre inutilisable : vide.</summary>
    [Theory]
    [InlineData("""{"status":99}""")]
    [InlineData("""{"status":"Perdu"}""")]
    [InlineData("""{"status":null}""")]
    [InlineData("""{"amount":-1}""")]
    [InlineData("""{"amount":null}""")]
    [InlineData("""{"id":null}""")]
    [InlineData("""{"warriorName":null}""")]
    [InlineData("""{"ownerPlayerId":"marc"}""")]
    [InlineData("""{"captorPlayerId":"julie"}""")]
    [InlineData("""{"arrival":-1}""")]
    [InlineData("""{"arrival":50}""")]
    public void Json_DamagedExchange_IsAnEmptyLedger(string changes)
    {
        Reach(CaptureStatus.Offered);
        var json = JsonNode.Parse(_marc.ToJson())!.AsObject();
        var exchange = json["captures"]![0]!.AsObject();

        foreach (var (key, value) in JsonNode.Parse(changes)!.AsObject())
        {
            Assert.True(exchange.ContainsKey(key));
            exchange[key] = value?.DeepClone();
        }

        Assert.Empty(CaptureLedger.FromJson(json.ToJsonString(), "marc").Held);
    }

    [Fact]
    public void Json_MissingOrRepeatedExchange_IsAnEmptyLedger()
    {
        Reach(CaptureStatus.Offered);
        var missing = JsonNode.Parse(_marc.ToJson())!.AsObject();
        missing["captures"]!.AsArray().Add(null);
        var repeated = JsonNode.Parse(_marc.ToJson())!.AsObject();
        repeated["captures"]!.AsArray().Add(repeated["captures"]![0]!.DeepClone());

        Assert.Empty(CaptureLedger.FromJson(missing.ToJsonString(), "marc").Held);
        Assert.Empty(CaptureLedger.FromJson(repeated.ToJsonString(), "marc").Held);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"captureId":null,"captorPlayerId":"marc","wasManual":false}""")]
    [InlineData("""{"captureId":"c1"}""")]
    public void Json_DamagedCancellation_IsAnEmptyLedger(string cancellation)
    {
        Reach(CaptureStatus.Offered);
        var json = JsonNode.Parse(_cyril.ToJson())!.AsObject();
        json["cancelled"]!.AsArray().Add(JsonNode.Parse(cancellation));

        Assert.Empty(CaptureLedger.FromJson(json.ToJsonString(), "cyril").Mine);
    }

    /// <summary>Chez le capteur, la rançon proposée fait partie des montants gardés.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"ID":null}""")]
    [InlineData("""{"ID":[39]}""")]
    public void Json_DamagedOffers_IsAnEmptyLedger(string offers)
    {
        Reach(CaptureStatus.Offered);
        var json = JsonNode.Parse(_marc.ToJson())!.AsObject();
        Assert.True(json.ContainsKey("offers"));
        json["offers"] = JsonNode.Parse(offers.Replace("ID", _marc.Held[0].Id));

        Assert.Empty(CaptureLedger.FromJson(json.ToJsonString(), "marc").Held);
    }

    /// <summary>Un guerrier de ce joueur sans son identifiant local ne se rattache plus à rien.</summary>
    [Fact]
    public void Json_OwnWarriorWithoutItsId_IsAnEmptyLedger()
    {
        Reach(CaptureStatus.Offered);
        var json = JsonNode.Parse(_cyril.ToJson())!.AsObject();
        json["captures"]![0]!["ownerWarriorId"] = null;

        Assert.Empty(CaptureLedger.FromJson(json.ToJsonString(), "cyril").Mine);
    }
}

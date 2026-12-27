using System.Text.Json.Nodes;
using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests;

/// <summary>Reprise après un relancement de l'appli : registre des captifs relu, puis renvoi de ce que l'autre joueur a pu ne
/// jamais recevoir. Cyril est le propriétaire, Marc le capteur.</summary>
public class CaptureLedgerResyncTests
{
    private readonly CaptureLedger _cyril = new("cyril");
    private readonly CaptureLedger _marc = new("marc");

    /// <summary>Remet les messages à l'autre joueur ; ceux qui ont changé quelque chose chez lui.</summary>
    private static List<string> Deliver(CaptureLedger from, CaptureLedger to, IEnumerable<LobbyOutgoing> outgoing) =>
        outgoing.Where(m => to.Apply(new LobbyEvent(from.Me, m.To, m.Kind, m.Payload), out _)).Select(m => m.Kind).ToList();

    private string Declare()
    {
        Deliver(_cyril, _marc, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        return _cyril.FindByWarrior(42)!.Id;
    }

    private void Reach(CaptureStatus status)
    {
        var id = Declare();
        if (status is CaptureStatus.Offered or CaptureStatus.Accepted or CaptureStatus.Refused)
            Deliver(_marc, _cyril, _marc.Offer(id, 40));
        if (status is CaptureStatus.Accepted or CaptureStatus.Refused)
            Deliver(_cyril, _marc, _cyril.Answer(id, status == CaptureStatus.Accepted));
        if (status is CaptureStatus.Manual)
            Deliver(_marc, _cyril, _marc.GoManual(id));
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
        Assert.Empty(Deliver(_cyril, _marc, owner));
        Assert.Empty(Deliver(_marc, _cyril, captor));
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
        Deliver(_marc, _cyril, _marc.Offer(id, 40));
        _cyril.Answer(id, accepted); // perdue avec l'appli

        Deliver(_cyril, _marc, Relaunch(_cyril).Resync());

        Assert.Equal(expected, _marc.Find(id)!.Status);
    }

    [Fact]
    public void Resync_LostDeclaration_ReachesTheCaptor()
    {
        _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"); // perdue avec l'appli

        Deliver(_cyril, _marc, Relaunch(_cyril).Resync());

        Assert.Equal(("Ulrike Brandt", "Champion", "Les Roses Sanglantes", CaptureStatus.AwaitingOffer),
            Assert.Single(_marc.Held) is var held ? (held.WarriorName, held.RoleName, held.WarbandName, held.Status) : default);
    }

    [Fact]
    public void Resync_LostOffer_ReachesTheOwner()
    {
        var id = Declare();
        _marc.Offer(id, 40); // perdue avec l'appli

        Deliver(_marc, _cyril, Relaunch(_marc).Resync());

        Assert.Equal((CaptureStatus.Offered, (int?)40), (_cyril.Find(id)!.Status, _cyril.Find(id)!.Amount));
    }

    [Fact]
    public void Resync_LostTableDecision_ReachesTheOther()
    {
        var id = Declare();
        _marc.GoManual(id); // perdu avec l'appli

        Deliver(_marc, _cyril, Relaunch(_marc).Resync());

        Assert.Equal(CaptureStatus.Manual, _cyril.Find(id)!.Status);
    }

    /// <summary>La rançon est tranchée pendant que « à la table » voyage dans l'autre sens : l'échange conclu l'emporte sur les
    /// deux appareils.</summary>
    [Theory]
    [InlineData(true, CaptureStatus.Accepted)]
    [InlineData(false, CaptureStatus.Refused)]
    public void TableDecision_CrossingAnAnswer_SettledWinsOnBothDevices(bool accepted, CaptureStatus expected)
    {
        var id = Declare();
        Deliver(_marc, _cyril, _marc.Offer(id, 40));
        var toTable = _marc.GoManual(id);
        var answer = _cyril.Answer(id, accepted);

        Deliver(_marc, _cyril, toTable);
        Deliver(_cyril, _marc, answer);
        Deliver(_marc, _cyril, _marc.Resync());

        Assert.Equal((expected, (int?)40), (_cyril.Find(id)!.Status, _cyril.Find(id)!.Amount));
        Assert.Equal((expected, (int?)40), (_marc.Find(id)!.Status, _marc.Find(id)!.Amount));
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
            LobbyEventKinds.Serialize(new RansomAnswerPayload(id, true))), out _));

        Assert.Equal(CaptureStatus.Manual, _marc.Find(id)!.Status);
    }

    /// <summary>Rançon payée, appli relancée, même guerrier déclaré de nouveau au même capteur (la Fin de partie est à
    /// ressaisir) : ni second captif, ni second paiement.</summary>
    [Fact]
    public void Relaunched_SameWarriorDeclaredAgain_KeepsThePaidExchange()
    {
        Reach(CaptureStatus.Accepted);
        var cyril = Relaunch(_cyril);

        Assert.Empty(cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));
        Deliver(cyril, _marc, cyril.Resync());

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
            Deliver(_cyril, _marc, _cyril.Declare(warrior, "marc", $"Guerrier {warrior}", "Champion", "Les Roses Sanglantes"));
        var before = _marc.AwaitingMe();
        var marc = Relaunch(_marc);

        Deliver(_cyril, marc, _cyril.Declare(3, "marc", "Guerrier 3", "Champion", "Les Roses Sanglantes"));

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

        Deliver(_cyril, marc, _cyril.Declare(42, "marc", "Ulrike Brandt", "Champion", "Les Roses Sanglantes"));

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

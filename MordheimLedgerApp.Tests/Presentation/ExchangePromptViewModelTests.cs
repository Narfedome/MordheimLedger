using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.Lobby;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Fenêtre d'échange de la partie connectée, posée sur de vrais registres : Cyril est ce joueur, Marc et Zoé les
/// deux autres.</summary>
[Collection(AppTextCollection.Name)]
public sealed class ExchangePromptViewModelTests : IDisposable
{
    private readonly string _previousLanguage = AppText.Instance.Language;
    private readonly CaptureLedger _cyril = new("cyril");
    private readonly CaptureLedger _marc = new("marc");
    private readonly CaptureLedger _zoe = new("zoe");
    private readonly ManualTime _time = new();
    private readonly FakeConnectedGame _game;
    private readonly ExchangePromptViewModel _prompt;

    public ExchangePromptViewModelTests()
    {
        AppText.Instance.Language = "fr";
        _game = new FakeConnectedGame
        {
            IsActive = true,
            LocalPlayerId = "cyril",
            Ledger = _cyril,
            Players =
            [
                new ConnectedPlayer("cyril", "Cyril", "Les Roses"),
                new ConnectedPlayer("marc", "Marc", "Les Rats"),
                new ConnectedPlayer("zoe", "Zoé", "Les Loups"),
            ],
        };
        _prompt = new ExchangePromptViewModel(_game, AppText.Instance, _time);
    }

    /// <summary>Horloge avancée par le test.</summary>
    private sealed class ManualTime : TimeProvider
    {
        private long _milliseconds;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => _milliseconds;

        public void Advance(int milliseconds) => _milliseconds += milliseconds;
    }

    /// <summary>Le joueur a eu le temps de lire l'échange qui vient d'apparaître.</summary>
    private void ReadShownExchange() => _time.Advance(600);

    public void Dispose() => AppText.Instance.Language = _previousLanguage;

    /// <summary>Remet leurs messages aux joueurs, puis prévient l'écran comme le lobby.</summary>
    private void Deliver(CaptureLedger from, IEnumerable<LobbyOutgoing> outgoing)
    {
        foreach (var message in outgoing)
        {
            var to = message.To == "cyril" ? _cyril : message.To == "marc" ? _marc : _zoe;
            Assert.True(to.Apply(new LobbyEvent(from.Me, message.To, message.Kind, message.Payload), out _));
        }
        _game.RaiseChanged();
    }

    /// <summary>Un adversaire déclare son guerrier capturé par Cyril ; renvoie l'identifiant de l'échange.</summary>
    private string Captive(CaptureLedger owner, int warriorId, string name)
    {
        Deliver(owner, owner.Declare(warriorId, "cyril", name, "Champion", "Les Rats"));
        return owner.FindByWarrior(warriorId)!.Id;
    }

    /// <summary>Cyril a déclaré son guerrier capturé, le capteur propose de le rendre.</summary>
    private string Offer(CaptureLedger captor, int warriorId, string name, int amount)
    {
        Deliver(_cyril, _cyril.Declare(warriorId, captor.Me, name, "Champion", "Les Roses"));
        var id = _cyril.FindByWarrior(warriorId)!.Id;
        Deliver(captor, captor.Offer(id, amount));
        return id;
    }

    [Fact]
    public void NewExchange_OpensOnCaptorSide()
    {
        Assert.False(_prompt.IsOpen);

        var id = Captive(_marc, 1, "Hans");

        Assert.True(_prompt.IsOpen);
        Assert.Equal(id, _prompt.Current?.CaptureId);
        Assert.True(_prompt.IsCaptor);
        Assert.False(_prompt.IsOwner);
        Assert.Equal("Captif à négocier", _prompt.Title);
        Assert.Equal("Hans, Champion de Marc, est votre prisonnier.", _prompt.Text);
        Assert.Equal("1 sur 1", _prompt.PositionText);
    }

    [Fact]
    public void Offer_OpensOnOwnerSide_WithAmount()
    {
        _prompt.Treasury = 195;
        var id = Offer(_marc, 7, "Ulrike", 40);

        Assert.True(_prompt.IsOpen);
        Assert.Equal(id, _prompt.Current?.CaptureId);
        Assert.True(_prompt.IsOwner);
        Assert.False(_prompt.IsCaptor);
        Assert.Equal("Rançon proposée", _prompt.Title);
        Assert.Equal("Marc propose de rendre Ulrike contre 40 CO.", _prompt.Text);
        Assert.Equal("Trésorerie : 195 CO → 155 CO si vous payez.", _prompt.TreasuryText);
        Assert.Equal("Payer 40 CO", _prompt.PayText);
        Assert.Equal("1 sur 1", _prompt.PositionText);
    }

    [Fact]
    public void Offer_AmountChangedWhileShown_TextsFollow()
    {
        _prompt.Treasury = 195;
        var id = Offer(_marc, 7, "Ulrike", 40);
        var text = new Displayed<string>(_prompt, nameof(_prompt.Text), () => _prompt.Text);
        var treasury = new Displayed<string>(_prompt, nameof(_prompt.TreasuryText), () => _prompt.TreasuryText);
        var pay = new Displayed<string>(_prompt, nameof(_prompt.PayText), () => _prompt.PayText);

        Deliver(_marc, _marc.Offer(id, 25));

        Assert.Equal("Marc propose de rendre Ulrike contre 25 CO.", text.Value);
        Assert.Equal("Trésorerie : 195 CO → 170 CO si vous payez.", treasury.Value);
        Assert.Equal("Payer 25 CO", pay.Value);
    }

    [Fact]
    public void Treasury_UnknownOrOnCaptorSide_NoTreasuryText()
    {
        Offer(_marc, 7, "Ulrike", 40);
        var shown = new Displayed<string>(_prompt, nameof(_prompt.TreasuryText), () => _prompt.TreasuryText);
        Assert.Equal(string.Empty, shown.Value);

        _prompt.Treasury = 100;
        Assert.Equal("Trésorerie : 100 CO → 60 CO si vous payez.", shown.Value);

        Deliver(_cyril, _cyril.Answer(_prompt.Current!.CaptureId, accepted: false));
        Captive(_zoe, 1, "Hans");
        Assert.Equal(string.Empty, shown.Value);
        Assert.Equal(string.Empty, _prompt.PayText);
    }

    [Fact]
    public void TwoPending_ShowOneOfTwo_InArrivalOrder()
    {
        var first = Captive(_zoe, 1, "Hans");
        Offer(_marc, 7, "Ulrike", 40);

        Assert.Equal(first, _prompt.Current?.CaptureId);
        Assert.Equal("1 sur 2", _prompt.PositionText);
        Assert.Equal(2, _prompt.PendingCount);
        Assert.True(_prompt.HasPending);
        Assert.Equal("2 échanges", _prompt.PendingText);
    }

    [Fact]
    public void Pending_ChipTextFollowsTheQueue()
    {
        var chip = new Displayed<string>(_prompt, nameof(_prompt.PendingText), () => _prompt.PendingText);
        var hasPending = new Displayed<bool>(_prompt, nameof(_prompt.HasPending), () => _prompt.HasPending);
        Assert.Equal((string.Empty, false), (chip.Value, hasPending.Value));

        Captive(_marc, 1, "Hans");
        Assert.Equal(("1 échange", true), (chip.Value, hasPending.Value));

        Deliver(_marc, _marc.Cancel(1));
        Assert.Equal((string.Empty, false), (chip.Value, hasPending.Value));
    }

    [Fact]
    public void Later_ClosesAndKeeps_PendingCountUnchanged()
    {
        Captive(_marc, 1, "Hans");
        Captive(_zoe, 2, "Klaus");

        _prompt.LaterCommand.Execute(null);
        Assert.False(_prompt.IsOpen);
        Assert.Equal(2, _prompt.PendingCount);

        // Un rafraîchissement sans échange nouveau (présence, résultat…) ne la rouvre pas, un échange réglé non plus.
        _game.RaiseChanged();
        Deliver(_marc, _marc.Cancel(1));
        Assert.False(_prompt.IsOpen);
        Assert.Equal(1, _prompt.PendingCount);
    }

    [Fact]
    public void Later_ThenNewExchange_Reopens()
    {
        var first = Captive(_marc, 1, "Hans");
        _prompt.LaterCommand.Execute(null);

        Captive(_zoe, 2, "Klaus");

        Assert.True(_prompt.IsOpen);
        Assert.Equal(first, _prompt.Current?.CaptureId);
        Assert.Equal("1 sur 2", _prompt.PositionText);
    }

    [Fact]
    public void Later_ThenOfferAmountChanged_StaysClosed()
    {
        var id = Offer(_marc, 7, "Ulrike", 40);
        _prompt.LaterCommand.Execute(null);

        Deliver(_marc, _marc.Offer(id, 25));

        Assert.False(_prompt.IsOpen);
    }

    [Fact]
    public void Reopen_ShowsTheQueueAgain_AndStaysOpen()
    {
        Captive(_marc, 1, "Hans");
        _prompt.LaterCommand.Execute(null);

        _prompt.ReopenCommand.Execute(null);
        Assert.True(_prompt.IsOpen);
        _game.RaiseChanged();
        Assert.True(_prompt.IsOpen);
    }

    [Fact]
    public void Reopen_NothingPending_StaysClosed()
    {
        _prompt.ReopenCommand.Execute(null);

        Assert.False(_prompt.IsOpen);
    }

    [Fact]
    public void ShownExchangeSettledElsewhere_NextShows_ThenCloses()
    {
        Captive(_marc, 1, "Hans");
        var second = Captive(_zoe, 2, "Klaus");

        Deliver(_marc, _marc.Cancel(1));
        Assert.True(_prompt.IsOpen);
        Assert.Equal(second, _prompt.Current?.CaptureId);

        _cyril.KeepOnlyPresent(["cyril", "marc"]);
        _game.RaiseChanged();
        Assert.False(_prompt.IsOpen);
        Assert.Null(_prompt.Current);
    }

    [Fact]
    public async Task Answer_RemovesFromQueue_NextShows()
    {
        var ulrike = Offer(_marc, 7, "Ulrike", 40);
        var greta = Offer(_zoe, 8, "Greta", 15);
        var hans = Captive(_marc, 1, "Hans");

        await _prompt.PayCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Accepted, _cyril.Find(ulrike)!.Status);
        Assert.Equal(greta, _prompt.Current?.CaptureId);
        Assert.Equal("1 sur 2", _prompt.PositionText);

        ReadShownExchange();
        await _prompt.RefuseCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Refused, _cyril.Find(greta)!.Status);
        Assert.Equal(hans, _prompt.Current?.CaptureId);

        ReadShownExchange();
        _prompt.RansomAmount = 30;
        await _prompt.ProposeCommand.ExecuteAsync(null);
        Assert.Equal((CaptureStatus.Offered, (int?)30), (_cyril.Find(hans)!.Status, _cyril.Find(hans)!.Amount));
        Assert.False(_prompt.IsOpen);
        Assert.Equal(0, _prompt.PendingCount);
    }

    [Fact]
    public async Task ToTable_RemovesFromQueue()
    {
        var hans = Captive(_marc, 1, "Hans");
        var ulrike = Offer(_marc, 7, "Ulrike", 40);

        await _prompt.ToTableCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Manual, _cyril.Find(hans)!.Status);
        Assert.Equal(ulrike, _prompt.Current?.CaptureId);

        ReadShownExchange();
        await _prompt.ToTableCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Manual, _cyril.Find(ulrike)!.Status);
        Assert.False(_prompt.IsOpen);
    }

    [Fact]
    public void RansomAmount_KeptWhileTheSameExchangeShows_ResetForTheNext()
    {
        Captive(_marc, 1, "Hans");
        Assert.Equal(0, _prompt.RansomAmount);
        _prompt.RansomAmount = 30;

        Captive(_zoe, 2, "Klaus");
        _prompt.LaterCommand.Execute(null);
        _prompt.ReopenCommand.Execute(null);
        Assert.Equal(30, _prompt.RansomAmount);

        var shown = new Displayed<int>(_prompt, nameof(_prompt.RansomAmount), () => _prompt.RansomAmount);
        Deliver(_marc, _marc.Cancel(1));
        Assert.Equal(0, shown.Value);
    }

    [Fact]
    public void RansomAmount_NeverNegative_AdjustedByFive()
    {
        Captive(_marc, 1, "Hans");
        var log = new PropertyChangedLog(_prompt);

        _prompt.RansomAmount = -3;
        Assert.Equal(0, _prompt.RansomAmount);
        Assert.True(log.Raised(nameof(_prompt.RansomAmount))); // annoncé même sans changement

        _prompt.IncreaseCommand.Execute(null);
        _prompt.IncreaseCommand.Execute(null);
        Assert.Equal(10, _prompt.RansomAmount);
        _prompt.RansomAmount = 7;
        _prompt.DecreaseCommand.Execute(null);
        Assert.Equal(2, _prompt.RansomAmount);
        _prompt.DecreaseCommand.Execute(null);
        Assert.Equal(0, _prompt.RansomAmount);
    }

    /// <summary>Le champ de saisie : vide au départ (« 0 » n'y est qu'une indication, taper 25 donne bien 25), il vaut
    /// alors 0 ; − et + y réécrivent le montant.</summary>
    [Fact]
    public async Task RansomText_FollowsTypingAndButtons()
    {
        var hans = Captive(_marc, 1, "Hans");
        var shown = new Displayed<string>(_prompt, nameof(_prompt.RansomText), () => _prompt.RansomText);
        Assert.Equal((0, ""), (_prompt.RansomAmount, shown.Value));

        _prompt.RansomText = "40";
        Assert.Equal(40, _prompt.RansomAmount);
        _prompt.IncreaseCommand.Execute(null);
        Assert.Equal("45", shown.Value);

        _prompt.RansomText = "";
        Assert.Equal((0, ""), (_prompt.RansomAmount, _prompt.RansomText));

        await _prompt.ProposeCommand.ExecuteAsync(null);
        Assert.Equal(0, _cyril.Find(hans)!.Amount);
    }

    /// <summary>− et + depuis le champ vide ; revenu à 0, il redevient vide plutôt que de réafficher un « 0 » devant
    /// lequel taper.</summary>
    [Fact]
    public void RansomText_ButtonsFromEmpty_EmptyAgainAtZero()
    {
        Captive(_marc, 1, "Hans");
        var shown = new Displayed<string>(_prompt, nameof(_prompt.RansomText), () => _prompt.RansomText);

        _prompt.DecreaseCommand.Execute(null);
        Assert.Equal((0, ""), (_prompt.RansomAmount, shown.Value));

        _prompt.IncreaseCommand.Execute(null);
        Assert.Equal((5, "5"), (_prompt.RansomAmount, shown.Value));

        _prompt.DecreaseCommand.Execute(null);
        Assert.Equal((0, ""), (_prompt.RansomAmount, shown.Value));
    }

    [Fact]
    public void RansomText_EmptyForTheNextExchange()
    {
        Captive(_marc, 1, "Hans");
        Captive(_zoe, 2, "Klaus");
        var shown = new Displayed<string>(_prompt, nameof(_prompt.RansomText), () => _prompt.RansomText);
        _prompt.RansomText = "40";

        Deliver(_marc, _marc.Cancel(1));

        Assert.Equal((0, ""), (_prompt.RansomAmount, shown.Value));
    }

    [Fact]
    public async Task Answer_NextShowsWhileStillSending_SecondTapIgnored()
    {
        var ulrike = Offer(_marc, 7, "Ulrike", 40);
        var greta = Offer(_zoe, 8, "Greta", 15);
        var sending = new TaskCompletionSource();
        _game.Sending = sending.Task;

        var pay = _prompt.PayCommand.ExecuteAsync(null);
        Assert.Equal(greta, _prompt.Current?.CaptureId);

        // Second appui avant la fin de l'envoi, même long : il visait Ulrike, il ne répond pas pour Greta.
        ReadShownExchange();
        var again = Task.WhenAll(_prompt.PayCommand.ExecuteAsync(null), _prompt.RefuseCommand.ExecuteAsync(null),
            _prompt.ToTableCommand.ExecuteAsync(null));
        sending.SetResult();
        await Task.WhenAll(pay, again);
        Assert.Equal([$"Answer {ulrike} True"], _game.Sent);
        Assert.Equal(CaptureStatus.Offered, _cyril.Find(greta)!.Status);

        await _prompt.RefuseCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Refused, _cyril.Find(greta)!.Status);
    }

    [Theory]
    [InlineData("Pay")]
    [InlineData("Refuse")]
    [InlineData("ToTable")]
    public async Task SecondTapAfterSending_NextExchangeUntouched_UntilTheDelayIsOver(string name)
    {
        var command = name switch
        {
            "Pay" => _prompt.PayCommand,
            "Refuse" => _prompt.RefuseCommand,
            _ => _prompt.ToTableCommand,
        };
        Offer(_marc, 7, "Ulrike", 40);
        var greta = Offer(_zoe, 8, "Greta", 15);

        await command.ExecuteAsync(null);
        _time.Advance(599);
        await command.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Offered, _cyril.Find(greta)!.Status);
        Assert.Single(_game.Sent);

        _time.Advance(1);
        await command.ExecuteAsync(null);
        Assert.NotEqual(CaptureStatus.Offered, _cyril.Find(greta)!.Status);
        Assert.Equal(2, _game.Sent.Count);
    }

    [Fact]
    public async Task SecondTapAfterSending_NextCaptiveNotOffered_UntilTheDelayIsOver()
    {
        Captive(_marc, 1, "Hans");
        var klaus = Captive(_zoe, 2, "Klaus");

        await _prompt.ProposeCommand.ExecuteAsync(null);
        await _prompt.ProposeCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.AwaitingOffer, _cyril.Find(klaus)!.Status);

        ReadShownExchange();
        await _prompt.ProposeCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Offered, _cyril.Find(klaus)!.Status);
    }

    [Fact]
    public async Task ShownExchangeChangedByTheOther_TapIgnored_UntilTheDelayIsOver()
    {
        var ulrike = Offer(_marc, 7, "Ulrike", 40);
        var greta = Offer(_zoe, 8, "Greta", 15);

        // Marc règle le premier juste avant l'appui : c'est Greta qui est sous le doigt.
        Deliver(_marc, _marc.GoManual(ulrike));
        await _prompt.PayCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Offered, _cyril.Find(greta)!.Status);

        // Zoé relève son prix juste avant l'appui : le nouveau montant n'a pas été lu.
        ReadShownExchange();
        Deliver(_zoe, _zoe.Offer(greta, 90));
        await _prompt.PayCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Offered, _cyril.Find(greta)!.Status);

        ReadShownExchange();
        await _prompt.PayCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Accepted, _cyril.Find(greta)!.Status);
    }

    [Fact]
    public async Task LastAnswered_NewExchangeArrivesAtOnce_SecondTapIgnored()
    {
        Offer(_marc, 7, "Ulrike", 40);
        await _prompt.PayCommand.ExecuteAsync(null);

        var greta = Offer(_zoe, 8, "Greta", 15);
        await _prompt.PayCommand.ExecuteAsync(null);

        Assert.Equal(CaptureStatus.Offered, _cyril.Find(greta)!.Status);
    }

    [Fact]
    public async Task Later_WorksDuringTheDelay()
    {
        Offer(_marc, 7, "Ulrike", 40);
        Offer(_zoe, 8, "Greta", 15);
        await _prompt.PayCommand.ExecuteAsync(null);

        _prompt.LaterCommand.Execute(null);

        Assert.False(_prompt.IsOpen);
        Assert.Equal(1, _prompt.PendingCount);
    }

    [Fact]
    public async Task Reopen_SameExchange_UsableAtOnce()
    {
        var ulrike = Offer(_marc, 7, "Ulrike", 40);
        _prompt.LaterCommand.Execute(null);
        _prompt.ReopenCommand.Execute(null);

        await _prompt.PayCommand.ExecuteAsync(null);

        Assert.Equal(CaptureStatus.Accepted, _cyril.Find(ulrike)!.Status);
    }

    /// <summary>Un appui destiné à l'écran du dessous peut tomber sur une réponse quand la fenêtre s'ouvre seule. Le délai part de
    /// son affichage : elle a pu attendre longtemps derrière un dialog.</summary>
    [Fact]
    public async Task OpenedByItself_TapIgnored_UntilTheDelayAfterItAppears()
    {
        var ulrike = Offer(_marc, 7, "Ulrike", 40);
        _time.Advance(60_000);
        _prompt.Appeared();

        _time.Advance(599);
        await _prompt.PayCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Offered, _cyril.Find(ulrike)!.Status);

        _time.Advance(1);
        await _prompt.PayCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Accepted, _cyril.Find(ulrike)!.Status);
    }

    /// <summary>Rouverte par la puce, le joueur l'attend : utilisable dès son affichage.</summary>
    [Fact]
    public async Task Reopened_Appears_UsableAtOnce()
    {
        var ulrike = Offer(_marc, 7, "Ulrike", 40);
        _prompt.Appeared();
        _prompt.LaterCommand.Execute(null);
        _prompt.ReopenCommand.Execute(null);
        _prompt.Appeared();

        await _prompt.PayCommand.ExecuteAsync(null);

        Assert.Equal(CaptureStatus.Accepted, _cyril.Find(ulrike)!.Status);
    }

    /// <summary>La puce ne vaut que pour l'ouverture demandée : la suivante, venue seule, attend de nouveau.</summary>
    [Fact]
    public async Task Reopened_ThenOpenedByItself_DelayAgain()
    {
        Offer(_marc, 7, "Ulrike", 40);
        _prompt.LaterCommand.Execute(null);
        _prompt.ReopenCommand.Execute(null);
        await _prompt.PayCommand.ExecuteAsync(null);
        Assert.False(_prompt.IsOpen);
        _time.Advance(60_000);
        var greta = Offer(_zoe, 8, "Greta", 15);
        _prompt.Appeared();

        await _prompt.PayCommand.ExecuteAsync(null);

        Assert.Equal(CaptureStatus.Offered, _cyril.Find(greta)!.Status);
    }

    /// <summary>L'hôte a enregistré sa Fin de partie et reste pour ses invités : ni fenêtre ni puce, ni pour l'échange en cours ni
    /// pour un captif déclaré ensuite.</summary>
    [Fact]
    public void Finished_NoWindowNorChip()
    {
        Captive(_marc, 1, "Hans");
        Assert.True(_prompt.IsOpen);

        Deliver(_cyril, _cyril.Finish());
        Assert.Equal((false, 0), (_prompt.IsOpen, _prompt.PendingCount));

        Captive(_zoe, 2, "Klaus");
        Assert.Equal((false, 0), (_prompt.IsOpen, _prompt.PendingCount));
    }

    [Fact]
    public void ExchangeAlreadyWaiting_WhenCreated_Opens()
    {
        var id = Captive(_marc, 1, "Hans");

        using var prompt = new ExchangePromptViewModel(_game, AppText.Instance, _time);

        Assert.True(prompt.IsOpen);
        Assert.Equal(id, prompt.Current?.CaptureId);
        Assert.Equal("1 sur 1", prompt.PositionText);
    }

    [Fact]
    public async Task Answer_SendingFails_NextAnswerStillPossible()
    {
        Offer(_marc, 7, "Ulrike", 40);
        var greta = Offer(_zoe, 8, "Greta", 15);
        _game.Sending = Task.FromException(new IOException());
        await Assert.ThrowsAsync<IOException>(() => _prompt.PayCommand.ExecuteAsync(null));

        _game.Sending = Task.CompletedTask;
        ReadShownExchange();
        await _prompt.PayCommand.ExecuteAsync(null);

        Assert.Equal(CaptureStatus.Accepted, _cyril.Find(greta)!.Status);
    }

    [Fact]
    public async Task Command_ExchangeSettledOrChangedSinceShown_DoesNothing()
    {
        // Le registre change sans que l'écran soit encore prévenu : réponse donnée depuis la ligne du jet 61…
        var ulrike = Offer(_marc, 7, "Ulrike", 40);
        _cyril.Answer(ulrike, accepted: true);
        await _prompt.ToTableCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Accepted, _cyril.Find(ulrike)!.Status);
        Assert.False(_prompt.IsOpen);

        ReadShownExchange();

        // … ou montant relevé : payer vaut pour le montant affiché.
        var greta = Offer(_zoe, 8, "Greta", 15);
        foreach (var m in _zoe.Offer(greta, 90)) _cyril.Apply(new LobbyEvent("zoe", m.To, m.Kind, m.Payload), out _);
        await _prompt.PayCommand.ExecuteAsync(null);
        Assert.Equal(CaptureStatus.Offered, _cyril.Find(greta)!.Status);
        Assert.Equal("Payer 90 CO", _prompt.PayText);
        Assert.Empty(_game.Sent);
    }

    [Fact]
    public async Task Command_WrongSideOrNothingShown_DoesNothing()
    {
        await _prompt.ProposeCommand.ExecuteAsync(null);
        await _prompt.PayCommand.ExecuteAsync(null);
        await _prompt.ToTableCommand.ExecuteAsync(null);

        Captive(_marc, 1, "Hans");
        await _prompt.PayCommand.ExecuteAsync(null);
        await _prompt.RefuseCommand.ExecuteAsync(null);
        await _prompt.ToTableCommand.ExecuteAsync(null);

        ReadShownExchange();
        Offer(_marc, 7, "Ulrike", 40);
        await _prompt.ProposeCommand.ExecuteAsync(null);

        Assert.Equal(["Table " + _marc.FindByWarrior(1)!.Id], _game.Sent);
    }

    [Fact]
    public void GameEnded_ClosesTheWindow()
    {
        Captive(_marc, 1, "Hans");

        _cyril.GameClosed();
        _game.RaiseEnded(LobbyCloseReason.HostClosed);

        Assert.False(_prompt.IsOpen);
        Assert.False(_prompt.HasPending);
    }

    [Fact]
    public void Dispose_StopsListening()
    {
        _prompt.Dispose();

        Assert.Equal((0, 0), (_game.ChangedSubscribers, _game.EndedSubscribers));
    }

    [Fact]
    public void View_FollowsTheShownExchange_ThenEmpties()
    {
        var current = new Displayed<string?>(_prompt, nameof(_prompt.Current), () => _prompt.Current?.CaptureId);
        var captor = new Displayed<bool>(_prompt, nameof(_prompt.IsCaptor), () => _prompt.IsCaptor);
        var owner = new Displayed<bool>(_prompt, nameof(_prompt.IsOwner), () => _prompt.IsOwner);
        var title = new Displayed<string>(_prompt, nameof(_prompt.Title), () => _prompt.Title);
        var position = new Displayed<string>(_prompt, nameof(_prompt.PositionText), () => _prompt.PositionText);
        var count = new Displayed<int>(_prompt, nameof(_prompt.PendingCount), () => _prompt.PendingCount);

        var hans = Captive(_marc, 1, "Hans");
        Assert.Equal((hans, true, false), (current.Value, captor.Value, owner.Value));
        Assert.Equal(("Captif à négocier", "1 sur 1", 1), (title.Value, position.Value, count.Value));

        var ulrike = Offer(_zoe, 7, "Ulrike", 40);
        Assert.Equal(("1 sur 2", 2), (position.Value, count.Value));
        Deliver(_marc, _marc.Cancel(1));
        Assert.Equal((ulrike, false, true), (current.Value, captor.Value, owner.Value));
        Assert.Equal(("Rançon proposée", "1 sur 1", 1), (title.Value, position.Value, count.Value));

        Deliver(_zoe, _zoe.GoManual(ulrike));
        Assert.Equal((null, false, false), (current.Value, captor.Value, owner.Value));
        Assert.Equal((string.Empty, string.Empty, 0), (title.Value, position.Value, count.Value));
        Assert.Equal(string.Empty, _prompt.Text);
    }
}

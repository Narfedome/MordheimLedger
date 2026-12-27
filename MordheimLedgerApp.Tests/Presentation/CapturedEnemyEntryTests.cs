using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Captifs : le sort d'un prisonnier ennemi, le captif connecté vu de son capteur, et vu de son propriétaire.</summary>
[Collection(AppTextCollection.Name)]
public class CapturedEnemyEntryTests
{
    private static ILocalizer Loc => AppText.Instance;
    private static string Fate(CapturedEnemyFate fate) => Loc[$"CapturedEnemyFate{fate}"];

    private static Capture Capture(CaptureStatus status, int? amount = null) =>
        new("c1", "p2", "p1", "Hans", "Capitaine", "Les Rats", status, amount, 21);

    // --- Sort d'un prisonnier ----------------------------------------------------------------------------------------

    [Fact]
    public void Fates_NoneFirstAndSelected_ThenWhatTheWarbandAllows()
    {
        var plain = new CapturedEnemyEntry(0, false, false, Loc);
        var undead = new CapturedEnemyEntry(1, true, false, Loc);
        var possessed = new CapturedEnemyEntry(2, false, true, Loc, allowRansom: false);

        Assert.Equal([Loc["LibNoneOption"], Fate(CapturedEnemyFate.Ransomed), Fate(CapturedEnemyFate.SoldToSlavers)], plain.FateLabels);
        Assert.Equal(Loc["LibNoneOption"], plain.SelectedFateLabel);
        Assert.Null(plain.SelectedFate);
        Assert.Contains(Fate(CapturedEnemyFate.KilledForZombie), undead.FateLabels);
        Assert.Equal([Loc["LibNoneOption"], Fate(CapturedEnemyFate.SoldToSlavers), Fate(CapturedEnemyFate.SacrificedForXp)], possessed.FateLabels);
        Assert.Equal(1, undead.Index);
        Assert.Equal(string.Empty, plain.GoldAmount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Ailleurs")]
    public void SelectedFate_UnknownLabelIgnored(string? label)
    {
        var entry = new CapturedEnemyEntry(0, false, false, Loc) { SelectedFateLabel = Fate(CapturedEnemyFate.SoldToSlavers) };
        var log = new PropertyChangedLog(entry);

        entry.SelectedFateLabel = label;

        Assert.Equal(CapturedEnemyFate.SoldToSlavers, entry.SelectedFate);
        Assert.False(log.Raised(nameof(CapturedEnemyEntry.SelectedFate)));
    }

    [Fact]
    public void SelectedFate_ChangeAnnouncedAndErrorCleared()
    {
        var entry = new CapturedEnemyEntry(0, false, false, Loc) { FateError = "x" };
        var log = new PropertyChangedLog(entry);

        entry.SelectedFateLabel = Fate(CapturedEnemyFate.Ransomed);

        Assert.Equal(CapturedEnemyFate.Ransomed, entry.SelectedFate);
        Assert.True(entry.ShowGoldAmount);
        Assert.Null(entry.FateError);
        Assert.True(log.Raised(nameof(CapturedEnemyEntry.SelectedFate)));
        Assert.True(log.Raised(nameof(CapturedEnemyEntry.ShowGoldAmount)));
    }

    [Fact]
    public void SelectedFate_SameLabel_NothingAnnounced()
    {
        var entry = new CapturedEnemyEntry(0, false, false, Loc) { SelectedFateLabel = Fate(CapturedEnemyFate.Ransomed) };
        entry.FateError = "x";
        var log = new PropertyChangedLog(entry);

        entry.SelectedFateLabel = Fate(CapturedEnemyFate.Ransomed);

        Assert.Equal("x", entry.FateError);
        Assert.False(log.Raised(nameof(CapturedEnemyEntry.SelectedFate)));
    }

    [Fact]
    public void GoldAmount_KeptBetweenGoldFates_ClearedOtherwise()
    {
        var entry = new CapturedEnemyEntry(0, true, false, Loc) { SelectedFateLabel = Fate(CapturedEnemyFate.Ransomed), GoldAmount = "20" };

        entry.SelectedFateLabel = Fate(CapturedEnemyFate.SoldToSlavers);
        var kept = entry.GoldAmount;
        entry.SelectedFateLabel = Fate(CapturedEnemyFate.KilledForZombie);

        Assert.Equal("20", kept);
        Assert.False(entry.ShowGoldAmount);
        Assert.Equal(string.Empty, entry.GoldAmount);
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("15", true)]
    [InlineData("-1", false)]
    [InlineData("", false)]
    [InlineData("abc", false)]
    public void GoldAmount_Validity(string amount, bool valid)
    {
        var entry = new CapturedEnemyEntry(0, false, false, Loc) { FateError = "x" };

        entry.GoldAmount = amount;

        Assert.Equal(valid, entry.HasValidGoldAmount);
        Assert.Equal(valid ? null : "x", entry.FateError);
    }

    // --- Captif connecté vu de son capteur ---------------------------------------------------------------------------

    [Fact]
    public void CaptiveRow_DescribesTheCaptiveAndRefusedFatesWithoutRansom()
    {
        var row = new ConnectedCaptiveRow(Loc, Capture(CaptureStatus.AwaitingOffer), "Marc", false, true);

        Assert.Equal("c1", row.Id);
        Assert.Equal("Hans", row.Title);
        Assert.Equal(string.Format(Loc["ConnectedCaptiveDetail"], "Capitaine", "Marc", "Les Rats"), row.Detail);
        Assert.Equal("Marc", row.OwnerName);
        Assert.DoesNotContain(Fate(CapturedEnemyFate.Ransomed), row.RefusedFate.FateLabels);
        Assert.Contains(Fate(CapturedEnemyFate.SacrificedForXp), row.RefusedFate.FateLabels);
        Assert.Equal(string.Empty, row.RansomInput);
        Assert.Equal(string.Empty, row.StatusText);
        Assert.True(row.CanOffer);
    }

    [Theory]
    [InlineData(CaptureStatus.Offered)]
    [InlineData(CaptureStatus.Accepted)]
    [InlineData(CaptureStatus.Refused)]
    [InlineData(CaptureStatus.Manual)]
    public void CaptiveRow_StatusTextAndFlags(CaptureStatus status)
    {
        var row = new ConnectedCaptiveRow(Loc, Capture(CaptureStatus.AwaitingOffer), "Marc", false, false) { Error = "x" };

        row.Update(Capture(status, 30));

        var expected = status switch
        {
            CaptureStatus.Offered => string.Format(Loc["ConnectedCaptiveOffered"], 30, "Marc"),
            CaptureStatus.Accepted => string.Format(Loc["ConnectedCaptiveAccepted"], 30),
            CaptureStatus.Refused => string.Format(Loc["ConnectedCaptiveRefused"], "Marc"),
            _ => Loc["ConnectedCaptiveManual"],
        };
        Assert.Equal(expected, row.StatusText);
        Assert.Equal(30, row.Amount);
        Assert.Null(row.Error);
        Assert.False(row.CanOffer);
        Assert.Equal(status == CaptureStatus.Offered, row.IsOffered);
        Assert.Equal(status == CaptureStatus.Accepted, row.IsAccepted);
        Assert.Equal(status == CaptureStatus.Refused, row.IsRefused);
        Assert.Equal(status == CaptureStatus.Manual, row.IsManual);
    }

    [Fact]
    public void CaptiveRow_StillAwaitingAnOffer_ErrorKept()
    {
        var row = new ConnectedCaptiveRow(Loc, Capture(CaptureStatus.Offered, 10), "Marc", false, false);
        row.Update(Capture(CaptureStatus.AwaitingOffer));
        row.Error = "x";

        row.Update(Capture(CaptureStatus.AwaitingOffer));

        Assert.Equal("x", row.Error);
        Assert.Equal(string.Empty, row.StatusText);
    }

    // --- Captif connecté vu de son propriétaire ----------------------------------------------------------------------

    private static readonly CaptorOption Marc = new("p2", "Marc");
    private static readonly CaptorOption Lea = new("p3", "Léa");

    private static (ConnectedCaptureState State, WarriorOutcomeRow Row) State(params CaptorOption[] captors)
    {
        var row = new WarriorOutcomeRow(Loc, new Warrior { Id = 21, Name = "Hans", IsHero = true }, "Capitaine", true);
        return (new ConnectedCaptureState(Loc, row, captors), row);
    }

    [Fact]
    public void Captor_OnlyOneOpponent_AlreadyChosenAndWaiting()
    {
        var (state, _) = State(Marc);

        Assert.Same(Marc, state.SelectedCaptor);
        Assert.False(state.ShowCaptorChoice);
        Assert.True(state.IsWaiting);
        Assert.True(state.IsPending);
        Assert.Equal(string.Empty, state.StatusText);
        Assert.Equal(string.Empty, state.OfferText);
        Assert.Equal(string.Empty, state.TreasuryText);
    }

    [Fact]
    public void Captor_SeveralOpponents_ToChoose()
    {
        var (state, _) = State(Marc, Lea);

        state.Update(null, 100);

        Assert.Null(state.SelectedCaptor);
        Assert.True(state.ShowCaptorChoice);
        Assert.False(state.IsWaiting);
        Assert.Equal(Loc["ConnectedCaptureChooseCaptor"], state.StatusText);
    }

    /// <summary>Échange en cours dont le capteur n'est plus là : la liste s'affiche, même avec un seul adversaire, tant
    /// qu'il faut en choisir un.</summary>
    [Fact]
    public void Captor_KnownOneGone_ListShownUntilOneIsChosen()
    {
        var (_, row) = State(Lea);
        var state = new ConnectedCaptureState(Loc, row, [Lea], Capture(CaptureStatus.Offered, 30));
        state.Update(Capture(CaptureStatus.Offered, 30), 100);
        var log = new PropertyChangedLog(state);

        var before = (state.SelectedCaptor, state.ShowCaptorChoice);
        state.SelectedCaptor = Lea;

        Assert.Equal((null, true), before);
        Assert.False(state.ShowCaptorChoice);
        Assert.True(log.Raised(nameof(ConnectedCaptureState.ShowCaptorChoice)));
    }

    [Theory]
    [InlineData(CaptureStatus.Accepted)]
    [InlineData(CaptureStatus.Refused)]
    [InlineData(CaptureStatus.Manual)]
    public void Captor_KnownOneGone_NothingToChoose_NoList(CaptureStatus status)
    {
        var (_, row) = State(Lea);
        var state = new ConnectedCaptureState(Loc, row, [Lea], Capture(status, 30));

        state.Update(Capture(status, 30), 100);

        Assert.False(state.ShowCaptorChoice);
    }

    [Fact]
    public void Captor_ChosenNotYetDeclared_Waiting()
    {
        var (state, _) = State(Marc, Lea);
        state.SelectedCaptor = Lea;

        state.Update(null, 100);

        Assert.Null(state.Status);
        Assert.True(state.IsWaiting);
        Assert.Equal(string.Format(Loc["ConnectedCaptureWaiting"], "Léa"), state.StatusText);
    }

    [Fact]
    public void Status_AwaitingOffer()
    {
        var (state, _) = State(Marc);

        state.Update(Capture(CaptureStatus.AwaitingOffer), 100);

        Assert.True(state.IsWaiting);
        Assert.Equal(string.Format(Loc["ConnectedCaptureWaiting"], "Marc"), state.StatusText);
    }

    [Fact]
    public void Status_Offered_OfferAndTreasuryShown()
    {
        var (state, _) = State(Marc);

        state.Update(Capture(CaptureStatus.Offered, 30), 100);

        Assert.True(state.HasOffer);
        Assert.False(state.IsWaiting);
        Assert.True(state.IsPending);
        Assert.Equal(string.Empty, state.StatusText);
        Assert.Equal(string.Format(Loc["ConnectedCaptureOffer"], "Marc", 30), state.OfferText);
        Assert.Equal(string.Format(Loc["ConnectedCaptureTreasury"], 100, 70), state.TreasuryText);
    }

    [Theory]
    [InlineData(CaptureStatus.Accepted)]
    [InlineData(CaptureStatus.Refused)]
    [InlineData(CaptureStatus.Manual)]
    public void Status_SettledOrManual_NoLongerPending(CaptureStatus status)
    {
        var (state, _) = State(Marc);
        state.Update(Capture(CaptureStatus.Offered, 30), 100);

        state.Update(Capture(status, 30), 100);

        var expected = status switch
        {
            CaptureStatus.Accepted => string.Format(Loc["ConnectedCapturePaid"], 30),
            CaptureStatus.Refused => Loc["ConnectedCaptureRefused"],
            _ => Loc["ConnectedCaptureManual"],
        };
        Assert.Equal(expected, state.StatusText);
        Assert.False(state.IsPending);
        Assert.Equal(status == CaptureStatus.Manual, state.IsManual);
        Assert.Equal(status != CaptureStatus.Manual, state.IsSettled);
        Assert.Equal(string.Empty, state.OfferText);
        Assert.Equal(string.Empty, state.TreasuryText);
    }

    [Fact]
    public void GoManualLocally_StaysManualWithoutAnyCapture()
    {
        var (state, row) = State(Marc, Lea);
        var log = new PropertyChangedLog(row);

        state.GoManualLocally();
        state.Update(null, 100);

        Assert.True(state.IsManual);
        Assert.Equal(Loc["ConnectedCaptureManual"], state.StatusText);
        Assert.True(log.Raised(nameof(WarriorOutcomeRow.ShowConnectedCapture)));
    }

    [Fact]
    public void Update_RegisteredCaptureWinsOverLocalManual()
    {
        var (state, _) = State(Marc);
        state.GoManualLocally();

        state.Update(Capture(CaptureStatus.Accepted, 10), 100);

        Assert.Equal(CaptureStatus.Accepted, state.Status);
    }
}

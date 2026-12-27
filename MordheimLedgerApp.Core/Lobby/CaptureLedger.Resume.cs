using System.Text.Json;
using System.Text.Json.Serialization;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Contenu d'un registre des captifs gardé par l'appli.</summary>
internal sealed record StoredCaptures(string Me, long LastArrival, bool IsFinished, IReadOnlyList<Capture> Captures,
    IReadOnlyList<CancelledCapture> Cancelled, IReadOnlyDictionary<string, List<int>> Offers);

/// <summary>Échange retiré par son propriétaire, et le capteur à qui l'annoncer. WasManual : il était à la table, où il
/// reste chez le capteur.</summary>
internal sealed record CancelledCapture(string CaptureId, string CaptorPlayerId, bool WasManual);

/// <summary>Reprise d'une partie connectée après un relancement de l'appli : registre gardé puis relu, et renvoi de ce que
/// les autres joueurs ont pu ne jamais recevoir.</summary>
public sealed partial class CaptureLedger
{
    /// <summary>Annulations gardées : bien plus que n'en fait une Fin de partie.</summary>
    private const int MaxCancelled = 50;

    /// <summary>Montants gardés par captif : bien plus que n'en propose un capteur avant une réponse.</summary>
    private const int MaxOffers = 50;

    private static readonly JsonSerializerOptions StorageOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() =>
        JsonSerializer.Serialize(new StoredCaptures(Me, _lastArrival, _isFinished, [.. _captures.Values], [.. _cancelled], _offers), StorageOptions);

    /// <summary>Registre gardé par l'appli pour ce joueur ; vide s'il est absent, illisible, incomplet, incohérent, ou celui
    /// d'un autre joueur (donc d'une autre partie).</summary>
    public static CaptureLedger FromJson(string? json, string me)
    {
        var ledger = new CaptureLedger(me);
        if (Read(json) is not { } stored || stored.Me != me || !stored.Captures.All(c => IsConsistent(c, stored))
            || stored.Captures.DistinctBy(c => c.Id).Count() != stored.Captures.Count
            || stored.Cancelled.Any(c => c is null) || stored.Offers.Values.Any(amounts => amounts is null))
            return ledger;
        foreach (var capture in stored.Captures) ledger._captures[capture.Id] = capture;
        foreach (var (captureId, amounts) in stored.Offers) ledger._offers[captureId] = amounts;
        ledger._cancelled.AddRange(stored.Cancelled.TakeLast(MaxCancelled));
        ledger._lastArrival = stored.LastArrival;
        ledger._isFinished = stored.IsFinished;
        return ledger;
    }

    private static StoredCaptures? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<StoredCaptures>(json, StorageOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Échange que ce registre a pu écrire. capture peut être null : la lecture du JSON ne contrôle pas les
    /// éléments d'une liste.</summary>
    private static bool IsConsistent(Capture? capture, StoredCaptures stored)
    {
        if (capture is null || !Enum.IsDefined(capture.Status) || capture.Amount < 0) return false;
        if (capture.Arrival < 0 || capture.Arrival > stored.LastArrival) return false;
        // Montant connu dès qu'une rançon a été proposée.
        if (capture.Amount is null && capture.Status is CaptureStatus.Offered or CaptureStatus.Accepted or CaptureStatus.Refused) return false;
        var isOwner = capture.OwnerPlayerId == stored.Me;
        // Capteur : la rançon proposée fait partie de celles qu'il a gardées.
        if (!isOwner && capture.Amount is { } amount && stored.Offers.GetValueOrDefault(capture.Id)?.Contains(amount) != true) return false;
        return isOwner != (capture.CaptorPlayerId == stored.Me) && (!isOwner || capture.OwnerWarriorId is not null);
    }

    /// <summary>Messages que ce joueur a émis d'après ses annulations et l'état de ses échanges, à renvoyer après un
    /// relancement : ceux qui attendaient dans l'ancienne appli sont perdus. Sans effet chez un joueur à jour (Apply).</summary>
    public IReadOnlyList<LobbyOutgoing> Resync() => [.. _cancelled.Select(LastWordOn), .. _captures.Values.SelectMany(Sent)];

    private IEnumerable<LobbyOutgoing> Sent(Capture capture)
    {
        if (capture.OwnerPlayerId == Me) yield return Declaration(capture);
        switch (capture.Status)
        {
            // Conclu : le propriétaire a répondu, il a donc reçu l'offre.
            case CaptureStatus.Accepted or CaptureStatus.Refused when capture.OwnerPlayerId == Me && capture.Amount is { } answered:
                yield return AnswerTo(capture, capture.Status == CaptureStatus.Accepted, answered);
                break;
            case CaptureStatus.Offered when capture.CaptorPlayerId == Me && capture.Amount is { } amount:
                yield return OfferFor(capture, amount);
                break;
            case CaptureStatus.Manual:
                yield return ToTableMessage(capture);
                break;
        }
    }

    private static LobbyOutgoing Declaration(Capture capture) => new(capture.CaptorPlayerId, LobbyEventKinds.Capture,
        LobbyEventKinds.Serialize(new CapturePayload(capture.Id, capture.WarriorName, capture.RoleName, capture.WarbandName)));

    /// <summary>Dernier message dû au capteur sur un échange retiré : l'annulation, ou « à la table ».</summary>
    private static LobbyOutgoing LastWordOn(CancelledCapture cancelled) => new(cancelled.CaptorPlayerId,
        cancelled.WasManual ? LobbyEventKinds.CaptureManual : LobbyEventKinds.CaptureCancel,
        LobbyEventKinds.Serialize(new CaptureIdPayload(cancelled.CaptureId)));

    private static LobbyOutgoing OfferFor(Capture capture, int amount) => new(capture.OwnerPlayerId, LobbyEventKinds.RansomOffer,
        LobbyEventKinds.Serialize(new RansomOfferPayload(capture.Id, amount)));

    private static LobbyOutgoing AnswerTo(Capture capture, bool accepted, int amount) => new(capture.CaptorPlayerId, LobbyEventKinds.RansomAnswer,
        LobbyEventKinds.Serialize(new RansomAnswerPayload(capture.Id, accepted, amount)));

    private LobbyOutgoing ToTableMessage(Capture capture) => new(
        capture.OwnerPlayerId == Me ? capture.CaptorPlayerId : capture.OwnerPlayerId, LobbyEventKinds.CaptureManual,
        LobbyEventKinds.Serialize(new CaptureIdPayload(capture.Id)));
}

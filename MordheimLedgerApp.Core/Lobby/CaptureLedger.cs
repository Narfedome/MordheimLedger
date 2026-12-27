using System.Text.Json;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Sortes de messages entre joueurs de la Fin de partie connectée (v2, lot 4b).</summary>
public static class LobbyEventKinds
{
    /// <summary>Vainqueur choisi (GameResultPayload), à tous.</summary>
    public const string Result = "result";

    /// <summary>Le propriétaire signale son guerrier capturé (CapturePayload), au capteur.</summary>
    public const string Capture = "capture";

    /// <summary>Le propriétaire retire sa déclaration (jet changé), au capteur.</summary>
    public const string CaptureCancel = "capture-cancel";

    /// <summary>Le capteur propose une rançon (RansomOfferPayload), au propriétaire.</summary>
    public const string RansomOffer = "ransom-offer";

    /// <summary>Le propriétaire paie ou refuse (RansomAnswerPayload), au capteur.</summary>
    public const string RansomAnswer = "ransom-answer";

    /// <summary>L'un des deux repasse ce captif en saisie à la table (CaptureIdPayload).</summary>
    public const string CaptureManual = "capture-manual";

    /// <summary>Un champ absent ou null rend le message illisible, donc ignoré (Deserialize), au lieu d'arriver null dans
    /// un champ que le reste du code tient pour rempli.</summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static string Serialize<T>(T payload) => JsonSerializer.Serialize(payload, Options);

    /// <summary>Contenu d'un message reçu, null s'il est absent, illisible ou incomplet.</summary>
    public static T? Deserialize<T>(string? payload) where T : class
    {
        if (payload is null) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(payload, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Vainqueur de la partie, null pour un match nul. Celui qui l'a choisi : LobbyEvent.From (« Choisi par Marc »).</summary>
public sealed record GameResultPayload(string? WinnerPlayerId);

public sealed record CapturePayload(string CaptureId, string WarriorName, string RoleName, string WarbandName);

public sealed record RansomOfferPayload(string CaptureId, int Amount);

/// <summary>Amount : rançon à laquelle le propriétaire répond ; le capteur a pu en proposer une autre entre-temps.</summary>
public sealed record RansomAnswerPayload(string CaptureId, bool Accepted, int Amount);

public sealed record CaptureIdPayload(string CaptureId);

/// <summary>Message à envoyer après un changement d'état local.</summary>
public sealed record LobbyOutgoing(string To, string Kind, string Payload);

public enum CaptureStatus
{
    /// <summary>Déclaré par le propriétaire, le capteur n'a pas encore proposé de rançon.</summary>
    AwaitingOffer,

    /// <summary>Rançon proposée, le propriétaire n'a pas encore répondu.</summary>
    Offered,

    /// <summary>Rançon payée : le guerrier revient chez son propriétaire, l'or chez le capteur.</summary>
    Accepted,

    /// <summary>Rançon refusée : le capteur décide du sort (vente, Zombie, sacrifice) chez lui ; le guerrier est perdu.</summary>
    Refused,

    /// <summary>Échange abandonné (« Décider à la table », joueur parti) : chacun saisit comme avant la partie connectée.</summary>
    Manual,
}

/// <summary>Ce que ce joueur doit faire pour qu'un échange avance.</summary>
public enum ExchangeAwaiting
{
    /// <summary>Capteur : proposer une rançon pour un captif déclaré.</summary>
    RansomOffer,

    /// <summary>Propriétaire : payer ou refuser la rançon proposée.</summary>
    RansomAnswer,
}

/// <summary>Un échange qui attend ce joueur. Arrival : son rang d'arrivée (voir Capture.Arrival).</summary>
public sealed record AwaitingExchange(string CaptureId, ExchangeAwaiting Kind, long Arrival);

/// <summary>Un guerrier capturé, vu de l'un des deux appareils. OwnerWarriorId n'est connu que chez le propriétaire.
/// Arrival : numéro du dernier message reçu qui a créé l'échange ou changé son statut, 0 si aucun.</summary>
public sealed record Capture(string Id, string OwnerPlayerId, string CaptorPlayerId, string WarriorName, string RoleName,
    string WarbandName, CaptureStatus Status, int? Amount, int? OwnerWarriorId, long Arrival = 0);

/// <summary>Captifs de la Fin de partie connectée (v2, lot 4b - maquette « Fin de partie connectée », variante A) : le
/// propriétaire déclare son guerrier tombé sur 61 « Capturé » et désigne le capteur, le capteur propose une rançon, le
/// propriétaire paie ou refuse (sur un refus, le capteur décide du sort chez lui, comme aujourd'hui). Chacun des deux peut
/// à tout moment repasser le captif en saisie à la table ; un joueur qui quitte la partie, ou qui y reste après avoir
/// enregistré sa Fin de partie (Finish), y fait passer tous ses échanges.
/// Une instance par appareil, état pur : chaque action locale renvoie le message à envoyer, chaque message reçu met l'état
/// à jour (Apply). Le réseau et l'interface restent dans l'appli (LobbySession).</summary>
public sealed partial class CaptureLedger(string me)
{
    /// <summary>Bornes de ce qu'un autre joueur déclare : l'appli donne 32 caractères à un identifiant, et un nom plus long
    /// que 100 caractères ne tient sur aucun écran.</summary>
    private const int MaxIdLength = 64;
    private const int MaxNameLength = 100;

    private readonly Dictionary<string, Capture> _captures = new(StringComparer.Ordinal);

    /// <summary>Propriétaire : derniers échanges retirés, du plus ancien au plus récent, à annoncer de nouveau après un
    /// relancement (Resync).</summary>
    private readonly List<CancelledCapture> _cancelled = [];

    /// <summary>Capteur : montants qu'il a proposés pour chaque captif, du plus ancien au plus récent. Une réponse n'est
    /// acceptée que pour l'un d'eux.</summary>
    private readonly Dictionary<string, List<int>> _offers = new(StringComparer.Ordinal);
    private long _lastArrival;
    private bool _isFinished;

    public string Me { get; } = me;

    /// <summary>Mes guerriers capturés (je suis le propriétaire).</summary>
    public IReadOnlyList<Capture> Mine => _captures.Values.Where(c => c.OwnerPlayerId == Me).ToList();

    /// <summary>Mes prisonniers (je suis le capteur).</summary>
    public IReadOnlyList<Capture> Held => _captures.Values.Where(c => c.CaptorPlayerId == Me).ToList();

    public Capture? Find(string captureId) => _captures.GetValueOrDefault(captureId);

    public Capture? FindByWarrior(int warriorId) => Mine.FirstOrDefault(c => c.OwnerWarriorId == warriorId);

    /// <summary>Échanges qui attendent ce joueur : captifs à qui proposer une rançon, rançons auxquelles répondre,
    /// par ordre d'arrivée.</summary>
    public IReadOnlyList<AwaitingExchange> AwaitingMe() =>
        Held.Where(c => c.Status == CaptureStatus.AwaitingOffer)
            .Select(c => new AwaitingExchange(c.Id, ExchangeAwaiting.RansomOffer, c.Arrival))
            .Concat(Mine.Where(c => c.Status == CaptureStatus.Offered)
                .Select(c => new AwaitingExchange(c.Id, ExchangeAwaiting.RansomAnswer, c.Arrival)))
            .OrderBy(e => e.Arrival)
            .ToList();

    /// <summary>Propriétaire : guerrier tombé sur 61, capturé par captorPlayerId. Remplace une déclaration précédente du
    /// même guerrier (autre capteur choisi) en la retirant chez l'ancien capteur.</summary>
    public IReadOnlyList<LobbyOutgoing> Declare(int warriorId, string captorPlayerId, string warriorName, string roleName, string warbandName)
    {
        var outgoing = new List<LobbyOutgoing>();
        if (FindByWarrior(warriorId) is { } previous)
        {
            if (previous.CaptorPlayerId == captorPlayerId && previous.Status != CaptureStatus.Manual) return outgoing;
            outgoing.AddRange(Cancel(warriorId));
        }
        var capture = new Capture(Guid.NewGuid().ToString("N"), Me, captorPlayerId, warriorName, roleName, warbandName,
            CaptureStatus.AwaitingOffer, null, warriorId);
        _captures[capture.Id] = capture;
        outgoing.Add(Declaration(capture));
        return outgoing;
    }

    /// <summary>Propriétaire : le guerrier n'est plus capturé (jet changé) - la déclaration disparaît des deux côtés.</summary>
    public IReadOnlyList<LobbyOutgoing> Cancel(int warriorId)
    {
        if (FindByWarrior(warriorId) is not { } capture) return [];
        _captures.Remove(capture.Id);
        var cancelled = new CancelledCapture(capture.Id, capture.CaptorPlayerId, WasManual: capture.Status == CaptureStatus.Manual);
        if (_cancelled.Count == MaxCancelled) _cancelled.RemoveAt(0);
        _cancelled.Add(cancelled);
        // Déjà à la table : le capteur le sait, et son captif s'y règle.
        return cancelled.WasManual ? [] : [LastWordOn(cancelled)];
    }

    /// <summary>Capteur : rançon proposée (ou nouvelle proposition tant que le propriétaire n'a pas répondu).</summary>
    public IReadOnlyList<LobbyOutgoing> Offer(string captureId, int amount)
    {
        if (Find(captureId) is not { } capture || capture.CaptorPlayerId != Me
            || capture.Status is not (CaptureStatus.AwaitingOffer or CaptureStatus.Offered) || amount < 0)
            return [];
        _captures[captureId] = capture with { Status = CaptureStatus.Offered, Amount = amount };
        RememberOffer(captureId, amount);
        return [OfferFor(capture, amount)];
    }

    private void RememberOffer(string captureId, int amount)
    {
        if (!_offers.TryGetValue(captureId, out var amounts)) _offers[captureId] = amounts = [];
        amounts.Remove(amount);
        if (amounts.Count == MaxOffers) amounts.RemoveAt(0);
        amounts.Add(amount);
    }

    private bool HasOffered(string captureId, int amount) => _offers.TryGetValue(captureId, out var amounts) && amounts.Contains(amount);

    /// <summary>Propriétaire : rançon payée ou refusée.</summary>
    public IReadOnlyList<LobbyOutgoing> Answer(string captureId, bool accepted)
    {
        if (Find(captureId) is not { Status: CaptureStatus.Offered, Amount: { } amount } capture || capture.OwnerPlayerId != Me) return [];
        _captures[captureId] = capture with { Status = accepted ? CaptureStatus.Accepted : CaptureStatus.Refused };
        return [AnswerTo(capture, accepted, amount)];
    }

    /// <summary>L'un ou l'autre : « Décider à la table », tant que l'échange n'est pas conclu sur cet appareil.</summary>
    public IReadOnlyList<LobbyOutgoing> GoManual(string captureId)
    {
        if (Find(captureId) is not { } capture || !IsPending(capture)) return [];
        _captures[captureId] = capture with { Status = CaptureStatus.Manual };
        return [ToTableMessage(capture)];
    }

    /// <summary>Ce joueur a enregistré sa Fin de partie mais reste dans la partie (l'hôte, pour ses invités) : il ne peut plus
    /// rien en tirer. Ses échanges en cours passent à la table des deux côtés, comme les captifs qu'on lui déclarera
    /// ensuite (Apply).</summary>
    public IReadOnlyList<LobbyOutgoing> Finish()
    {
        _isFinished = true;
        return _captures.Values.Where(IsPending).ToList().SelectMany(c => GoManual(c.Id)).ToList();
    }

    /// <summary>Message reçu d'un autre joueur, peut-être déjà reçu (renvoyé après un relancement, voir Resync). « À la
    /// table » l'emporte sur une réponse qu'il croise, dans quelque ordre qu'ils arrivent : celui qui l'a décidé saisit déjà
    /// l'issue à la main. Vrai si l'état des captifs a changé.</summary>
    /// <param name="replies">Messages à envoyer en retour : captif déclaré à un joueur qui a fini, renvoyé à la table.</param>
    public bool Apply(LobbyEvent message, out IReadOnlyList<LobbyOutgoing> replies)
    {
        replies = [];
        switch (message.Kind)
        {
            case LobbyEventKinds.Capture when LobbyEventKinds.Deserialize<CapturePayload>(message.Payload) is { } p:
                if (p.CaptureId.Length is 0 or > MaxIdLength) return false;
                // Identifiant déjà connu : l'échange en cours reste tel quel (une nouvelle déclaration a toujours le sien).
                if (_captures.ContainsKey(p.CaptureId)) return false;
                _captures[p.CaptureId] = new Capture(p.CaptureId, message.From, Me, Shortened(p.WarriorName), Shortened(p.RoleName),
                    Shortened(p.WarbandName), CaptureStatus.AwaitingOffer, null, null, ++_lastArrival);
                if (_isFinished) replies = GoManual(p.CaptureId);
                return true;
            case LobbyEventKinds.CaptureCancel when LobbyEventKinds.Deserialize<CaptureIdPayload>(message.Payload) is { } p:
                if (!_captures.TryGetValue(p.CaptureId, out var cancelled) || cancelled.OwnerPlayerId != message.From) return false;
                _offers.Remove(p.CaptureId);
                return _captures.Remove(p.CaptureId);
            case LobbyEventKinds.RansomOffer when LobbyEventKinds.Deserialize<RansomOfferPayload>(message.Payload) is { Amount: >= 0 } p:
                return Update(p.CaptureId, c => c.CaptorPlayerId == message.From && c.Status is CaptureStatus.AwaitingOffer or CaptureStatus.Offered,
                    c => c with { Status = CaptureStatus.Offered, Amount = p.Amount });
            case LobbyEventKinds.RansomAnswer when LobbyEventKinds.Deserialize<RansomAnswerPayload>(message.Payload) is { } p:
                return Update(p.CaptureId, c => c.OwnerPlayerId == message.From && c.Status == CaptureStatus.Offered && HasOffered(c.Id, p.Amount),
                    c => c with { Status = p.Accepted ? CaptureStatus.Accepted : CaptureStatus.Refused, Amount = p.Amount });
            case LobbyEventKinds.CaptureManual when LobbyEventKinds.Deserialize<CaptureIdPayload>(message.Payload) is { } p:
                return Update(p.CaptureId, c => c.OwnerPlayerId == message.From || c.CaptorPlayerId == message.From,
                    c => c with { Status = CaptureStatus.Manual });
            default:
                return false;
        }
    }

    /// <summary>Joueurs de l'état reçu de l'hôte : les échanges en cours avec un absent (parti ou retiré, même pendant une
    /// coupure de ce joueur) passent à la table. Vrai si l'état des captifs a changé.</summary>
    public bool KeepOnlyPresent(IReadOnlyCollection<string> playerIds) =>
        ToTable(c => !playerIds.Contains(c.OwnerPlayerId) || !playerIds.Contains(c.CaptorPlayerId));

    /// <summary>La partie est finie pour ce joueur (fermée par l'hôte, ou retour refusé) : plus personne ne peut répondre, tous les échanges
    /// en cours passent à la table. Vrai si l'état des captifs a changé.</summary>
    public bool GameClosed() => ToTable(_ => true);

    private static string Shortened(string name)
    {
        if (name.Length <= MaxNameLength) return name;
        // Jamais au milieu d'un caractère codé sur deux unités (emoji).
        return name[..(char.IsHighSurrogate(name[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength)];
    }

    private static bool IsPending(Capture capture) => capture.Status is CaptureStatus.AwaitingOffer or CaptureStatus.Offered;

    private bool ToTable(Func<Capture, bool> concerned)
    {
        var changed = false;
        foreach (var capture in _captures.Values.ToList())
            if (concerned(capture) && IsPending(capture))
            {
                _captures[capture.Id] = capture with { Status = CaptureStatus.Manual };
                changed = true;
            }
        return changed;
    }

    private bool Update(string captureId, Func<Capture, bool> allowed, Func<Capture, Capture> change)
    {
        if (!_captures.TryGetValue(captureId, out var capture) || !allowed(capture)) return false;
        var changed = change(capture);
        if (changed == capture) return false;
        // Même statut (nouvelle proposition de rançon) : l'échange garde sa place dans la file.
        _captures[captureId] = changed.Status == capture.Status ? changed : changed with { Arrival = ++_lastArrival };
        return true;
    }
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Prisonniers ennemis (StepKind.Captives) et captifs de la partie connectée, des deux côtés : le Héros capturé
/// sous son jet 61 (propriétaire) et les guerriers adverses déclarés (capteur).</summary>
public sealed partial class InjuryStepsViewModel
{
    // --- Prisonniers ennemis (StepKind.Captives) ----------------------------------------------------------------------

    /// <summary>Ce que cette bande a capturé chez l'adversaire. Le sort dépend du type de NOTRE bande (Zombie pour les
    /// Morts-Vivants, sacrifice pour le Culte des Possédés), seule donnée connue (2026-08-27).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryCapturedEnemiesText))]
    private bool hasCapturedEnemies;

    partial void OnHasCapturedEnemiesChanged(bool value) => SyncCapturedEnemies();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryCapturedEnemiesText))]
    private int capturedEnemyCount = 1;

    partial void OnCapturedEnemyCountChanged(int value) => SyncCapturedEnemies();

    public ObservableCollection<CapturedEnemyEntry> CapturedEnemies { get; } = new();

    public string SummaryCapturedEnemiesText => HasCapturedEnemies
        ? string.Format(Loc["EndOfGameCapturedEnemiesSummary"], CapturedEnemyCount)
        : string.Empty;

    /// <summary>Ajoute ou retire des entrées en bout de liste sans recréer celles déjà là (la saisie des premiers
    /// prisonniers reste) ; vide tout si la case est décochée.</summary>
    private void SyncCapturedEnemies()
    {
        if (!HasCapturedEnemies)
            CapturedEnemies.Clear();
        while (HasCapturedEnemies && CapturedEnemies.Count < CapturedEnemyCount)
        {
            var entry = new CapturedEnemyEntry(CapturedEnemies.Count + 1, _catalog.IsUndeadWarband, _catalog.IsPossessedWarband, Loc);
            entry.PropertyChanged += (_, _) => Session.NotifyDecisionsChanged();
            CapturedEnemies.Add(entry);
        }
        while (CapturedEnemies.Count > CapturedEnemyCount)
            CapturedEnemies.RemoveAt(CapturedEnemies.Count - 1);
        Session.NotifyDecisionsChanged();
    }

    [RelayCommand]
    private void IncrementCapturedEnemyCount() => CapturedEnemyCount = Math.Min(6, CapturedEnemyCount + 1);

    [RelayCommand]
    private void DecrementCapturedEnemyCount() => CapturedEnemyCount = Math.Max(1, CapturedEnemyCount - 1);

    /// <summary>Vendu aux esclavagistes : 1D6x5 CO, modifiable ensuite pour un jet physique.</summary>
    [RelayCommand]
    private void AutoRollSoldToSlavers(CapturedEnemyEntry entry) => entry.GoldAmount = (Random.Shared.Next(1, 7) * 5).ToString();

    private bool ValidateCaptivesStep()
    {
        var valid = true;
        foreach (var entry in HasCapturedEnemies ? CapturedEnemies : [])
            valid &= ValidateFate(entry);
        valid &= ValidateConnectedCaptives();
        return valid;
    }

    private bool ValidateFate(CapturedEnemyEntry entry)
    {
        var valid = Require(entry.SelectedFate is null, () => entry.FateError = Loc["EndOfGameChoiceRequired"]);
        if (entry.ShowGoldAmount)
            valid &= Require(!entry.HasValidGoldAmount, () => entry.FateError = Loc["EndOfGameRollRequired"]);
        return valid;
    }

    // --- Captifs de la partie connectée ---------------------------------------------------------------------------------

    /// <summary>Partie connectée jouée avec cette bande (fixé au chargement).</summary>
    public bool IsConnectedGame { get; private set; }

    /// <summary>Guerriers adverses déclarés capturés par ce joueur (côté capteur).</summary>
    public ObservableCollection<ConnectedCaptiveRow> ConnectedCaptives { get; } = [];

    [ObservableProperty]
    private bool hasConnectedCaptives;

    private void InitializeConnectedGame()
    {
        IsConnectedGame = _connected.IsActive;
        if (!IsConnectedGame || _connected.LocalPlayerId is not { } me) return;

        var captors = _connected.Players.Where(p => p.Id != me).Select(p => new CaptorOption(p.Id, p.Name)).ToList();
        foreach (var row in _rows.Where(r => r.Warrior.IsHero))
        {
            row.ConnectedCapture = new ConnectedCaptureState(Loc, row, captors, _connected.FindCapture(row.Warrior.Id));
            row.ConnectedCapture.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ConnectedCaptureState.SelectedCaptor)) _ = SyncCaptureAsync(row);
            };
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(WarriorOutcomeRow.ShowCapturedChoice)) _ = SyncCaptureAsync(row);
            };
        }
        RefreshConnectedGame();
    }

    private void OnConnectedChanged(object? sender, EventArgs e) => RefreshConnectedGame();

    /// <summary>Reflète le registre des captifs. Propriétaire : payé = racheté, refusé = perdu (saisie habituelle).
    /// Capteur : un captif par guerrier adverse déclaré, en gardant les saisies en cours.</summary>
    private void RefreshConnectedGame()
    {
        if (!IsConnectedGame) return;

        foreach (var row in _rows)
            if (row.ConnectedCapture is { } state) ReflectCapture(row, state);

        var held = _connected.HeldCaptures;
        foreach (var gone in ConnectedCaptives.Where(c => held.All(h => h.Id != c.Id)).ToList())
            ConnectedCaptives.Remove(gone);
        foreach (var capture in held)
        {
            if (ConnectedCaptives.FirstOrDefault(c => c.Id == capture.Id) is { } existing) existing.Update(capture);
            else ConnectedCaptives.Add(NewConnectedCaptive(capture));
        }
        HasConnectedCaptives = ConnectedCaptives.Count > 0;
        Session.NotifyDecisionsChanged();
    }

    /// <summary>Propriétaire : la ligne du guerrier d'après son échange (payé = racheté, refusé = perdu).</summary>
    private void ReflectCapture(WarriorOutcomeRow row, ConnectedCaptureState state)
    {
        var capture = _connected.FindCapture(row.Warrior.Id);
        var wasPending = state.IsPending;
        state.Update(capture, Warband.Treasury);
        // Tranché, d'ici ou de la fenêtre d'échange : la ligne ne bloque plus Suivant.
        if (wasPending && !state.IsPending) row.CapturedChoiceError = null;
        if (capture?.Status == CaptureStatus.Accepted)
        {
            row.IsRansomed = true;
            row.RansomAmount = capture.Amount?.ToString() ?? "0";
        }
        else if (capture?.Status == CaptureStatus.Refused)
        {
            row.IsRansomed = false;
        }
    }

    private ConnectedCaptiveRow NewConnectedCaptive(Capture capture)
    {
        var row = new ConnectedCaptiveRow(Loc, capture, _connected.PlayerNameOf(capture.OwnerPlayerId), _catalog.IsUndeadWarband,
            _catalog.IsPossessedWarband);
        row.RefusedFate.PropertyChanged += (_, _) => Session.NotifyDecisionsChanged();
        return row;
    }

    /// <summary>Propriétaire : déclare le guerrier capturé à son capteur (61 confirmé et capteur choisi), ou retire la
    /// déclaration si le jet a changé. Appli relancée : l'échange déjà connu est repris quand le joueur ressaisit son 61, et
    /// n'est pas retiré par un jet à moitié tapé (« 6 »).</summary>
    private async Task SyncCaptureAsync(WarriorOutcomeRow row)
    {
        if (row.ConnectedCapture is not { } state) return;
        var existing = _connected.FindCapture(row.Warrior.Id);
        if (!row.ShowCapturedChoice)
        {
            if (existing is not null && (state.WasRolled || row.InjuryResultText.Length > 0))
                await _connected.CancelCaptureAsync(row.Warrior.Id);
            return;
        }
        state.WasRolled = true;
        // Échange déjà connu : le jet ressaisi avait effacé la rançon de la ligne.
        ReflectCapture(row, state);
        if (existing is null && state is { MustChooseCaptor: true, Captors: [var onlyOpponent] })
        {
            // Capteur d'un échange retiré depuis, parti entre-temps : celui qui reste. Le choisir relance cette méthode.
            state.SelectedCaptor = onlyOpponent;
            return;
        }
        if (state.SelectedCaptor is not { } captor || existing?.Status == CaptureStatus.Manual) return;
        await _connected.DeclareCaptureAsync(row.Warrior.Id, captor.PlayerId, row.Warrior.Name, row.ArchetypeName, Warband.Name);
    }

    [RelayCommand]
    private Task PayRansom(WarriorOutcomeRow row) => AnswerRansomAsync(row, accepted: true);

    [RelayCommand]
    private Task RefuseRansom(WarriorOutcomeRow row) => AnswerRansomAsync(row, accepted: false);

    private async Task AnswerRansomAsync(WarriorOutcomeRow row, bool accepted)
    {
        if (_connected.FindCapture(row.Warrior.Id) is not { Status: CaptureStatus.Offered } capture) return;
        await _connected.AnswerRansomAsync(capture.Id, accepted);
        row.CapturedChoiceError = null;
    }

    [RelayCommand]
    private async Task CaptureToTable(WarriorOutcomeRow row)
    {
        row.ConnectedCapture?.GoManualLocally();
        if (_connected.FindCapture(row.Warrior.Id) is { } capture) await _connected.CaptureToTableAsync(capture.Id);
        row.CapturedChoiceError = null;
    }

    /// <summary>Étape Blessures : un captif connecté doit avoir son capteur, et la rançon doit être tranchée (ou passée à
    /// la table) avant d'aller plus loin.</summary>
    private bool ValidateConnectedCapture(WarriorOutcomeRow row)
    {
        if (!row.ShowConnectedCapture || row.ConnectedCapture is not { } state) return true;
        if (!state.IsPending) return true;
        if (state.SelectedCaptor is null)
        {
            row.CapturedChoiceError = Loc["ConnectedCaptureChooseCaptor"];
            return false;
        }
        row.CapturedChoiceError = Loc["ConnectedCapturePendingError"];
        return false;
    }

    [RelayCommand]
    private async Task OfferRansom(ConnectedCaptiveRow row)
    {
        if (!int.TryParse(row.RansomInput, out var amount) || amount < 0)
        {
            row.Error = Loc["EndOfGameRollRequired"];
            return;
        }
        row.Error = null;
        await _connected.OfferRansomAsync(row.Id, amount);
    }

    [RelayCommand]
    private Task CaptiveToTable(ConnectedCaptiveRow row) => _connected.CaptureToTableAsync(row.Id);

    [RelayCommand]
    private void AutoRollConnectedSoldToSlavers(ConnectedCaptiveRow row) => AutoRollSoldToSlavers(row.RefusedFate);

    /// <summary>Chaque captif connecté est réglé : ni offre à faire, ni réponse attendue, ni sort à choisir ; sinon sa ligne dit ce qui
    /// manque. Relu à Terminer : un captif peut arriver ou changer d'état après l'étape.</summary>
    public bool ValidateConnectedCaptives()
    {
        var valid = true;
        foreach (var row in ConnectedCaptives)
        {
            if (row.CanOffer || row.IsOffered)
            {
                row.Error = Loc[row.CanOffer ? "ConnectedCaptiveOfferRequired" : "ConnectedCaptiveAwaitingAnswer"];
                valid = false;
            }
            else if (row.IsRefused)
            {
                valid &= ValidateFate(row.RefusedFate);
            }
        }
        return valid;
    }

    /// <summary>Le joueur quitte l'étape des Blessures de ce guerrier, ou les Prisonniers ennemis (null) : les échanges qu'il y a vus à
    /// la table n'ont plus à lui être rappelés.</summary>
    public void NoteTableExchangesSeen(WarriorOutcomeRow? warrior)
    {
        if (warrior is not null)
        {
            if (warrior.ConnectedCapture is { IsManual: true } state) state.WasSeenAtTable = true;
            return;
        }
        foreach (var row in ConnectedCaptives.Where(c => c.IsManual)) row.WasSeenAtTable = true;
    }

    /// <summary>Guerriers de cette bande dont l'échange est passé à la table après leur étape.</summary>
    public IReadOnlyList<WarriorOutcomeRow> OwnExchangesUnseenAtTable =>
        _rows.Where(r => r.ShowCapturedChoice && r.ConnectedCapture is { IsManual: true, WasSeenAtTable: false }).ToList();

    /// <summary>Prisonniers dont l'échange est passé à la table après l'étape Prisonniers ennemis.</summary>
    public IReadOnlyList<ConnectedCaptiveRow> CaptivesUnseenAtTable =>
        ConnectedCaptives.Where(c => c is { IsManual: true, WasSeenAtTable: false }).ToList();

    // --- Brouillon et enregistrement --------------------------------------------------------------------------------

    /// <summary>Issues des captifs, telles que Terminer les écrit : ceux de la partie connectée d'abord (rançon payée = or
    /// reçu, refusée = sort choisi ; à la table = saisi à la main), puis ceux saisis à la main.</summary>
    private IEnumerable<(CaptiveOutcome Outcome, string? Sentence)> CaptiveOutcomes()
    {
        foreach (var row in ConnectedCaptives)
        {
            if (row.IsAccepted && row.Amount is { } paid)
                yield return (new CaptiveOutcome(CaptiveFate.Ransomed, paid),
                    string.Format(Loc["HistoryConnectedCaptiveRansomedSentence"], row.Title, row.OwnerName, paid));
            else if (row.IsRefused && FateOutcome(row.RefusedFate) is { } refused)
                yield return refused;
        }
        foreach (var entry in HasCapturedEnemies ? CapturedEnemies : [])
            if (FateOutcome(entry, allowRansom: true) is { } outcome)
                yield return outcome;
    }

    private (CaptiveOutcome, string?)? FateOutcome(CapturedEnemyEntry entry, bool allowRansom = false)
    {
        var hasGold = int.TryParse(entry.GoldAmount, out var gold);
        return entry.SelectedFate switch
        {
            CapturedEnemyFate.Ransomed when allowRansom && hasGold =>
                (new CaptiveOutcome(CaptiveFate.Ransomed, gold), string.Format(Loc["HistoryCapturedEnemyRansomedSentence"], gold)),
            CapturedEnemyFate.SoldToSlavers when hasGold =>
                (new CaptiveOutcome(CaptiveFate.SoldToSlavers, gold), string.Format(Loc["HistoryCapturedEnemySoldSentence"], gold)),
            CapturedEnemyFate.KilledForZombie => (new CaptiveOutcome(CaptiveFate.KilledForZombie), Loc["HistoryCapturedEnemyKilledSentence"]),
            CapturedEnemyFate.SacrificedForXp => (new CaptiveOutcome(CaptiveFate.SacrificedForXp), null),
            _ => null,
        };
    }

    /// <summary>Captifs (or, Zombie, XP du chef) : PostBattleSequenceService (Core, testé) ; ici les phrases.</summary>
    private async Task ApplyCapturedEnemiesAsync(SaveContext context)
    {
        var captives = CaptiveOutcomes().ToList();
        if (captives.Count == 0 && !HasCapturedEnemies) return;
        foreach (var (_, sentence) in captives)
            if (sentence is not null) context.Sentences.Add(sentence);

        var leader = _roster.SurvivingLeader;
        var sacrifices = await _sequence.ApplyCaptivesAsync(Warband, captives.Select(c => c.Outcome).ToList(), _roster.Henchmen,
            _catalog.ZombieArchetype, leader);
        for (var i = 0; i < sacrifices; i++)
            context.Sentences.Add(string.Format(Loc["HistoryCapturedEnemySacrificedSentence"], leader!.Name));
    }
}

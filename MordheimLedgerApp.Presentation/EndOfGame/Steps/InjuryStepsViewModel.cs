using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Groupe Blessures de la Fin de partie : hors de combat (StepKind.OutOfAction), une carte Blessure par guerrier
/// hors de combat (StepKind.Injury), un combat de gladiateur par occurrence de Vendu aux Fosses (StepKind.PitFight), bilan
/// des blessures (StepKind.InjuryRecap) et prisonniers ennemis (StepKind.Captives), avec les captifs négociés d'un appareil
/// à l'autre en partie connectée (maquette « Fin de partie connectée », variante A).
///
/// Contribue au stade AfterInjuries : statut et effectif de chaque guerrier (ses lignes), blessures gagnées, pénalités et
/// équipement perdu (InjuryDraftProjection), or des rançons, des combats de gladiateur et des captifs, Zombie et XP d'un
/// sacrifice ; au stade Final, la maladie (Indisponibles qui décomptent, Héros du Puits). Écrit à Terminer la partie
/// blessures de WarriorOutcomes, les captifs (CapturedEnemies) et la maladie (SicknessLifecycle).</summary>
public sealed partial class InjuryStepsViewModel : StepsViewModel, IDisposable
{
    private readonly IInjuryService _injuries;
    private readonly IPostBattleSequenceService _sequence;
    private readonly IConnectedGame _connected;
    private readonly IDraftContributor _afterInjuries;
    private readonly IDraftContributor _sickness;
    private Warband? _warband;
    private IReadOnlyList<WarriorOutcomeRow> _rows = [];
    private InjuryCatalog _catalog = InjuryCatalog.Empty;
    private IInjuryRoster _roster = EmptyRoster.Instance;

    public InjuryStepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs, IInjuryService injuries,
        IPostBattleSequenceService sequence, IConnectedGame connected)
        : base(session, loc, dialogs)
    {
        _injuries = injuries;
        _sequence = sequence;
        _connected = connected;
        _afterInjuries = new DelegateDraftContributor(DraftStage.AfterInjuries, ContributeInjuries);
        _sickness = new DelegateDraftContributor(DraftStage.Final, ContributeSickness);
        // Écouté dès la construction (point de revue 5) : un message du lobby arrivé hors de l'étape concernée est
        // appliqué aux lignes, donc à la session, et visible au retour sur l'étape.
        _connected.Changed += OnConnectedChanged;
    }

    /// <summary>Pose la bande, les lignes des guerriers engagés, le catalogue et les guerriers que la page tient encore.
    /// Une seule fois, à l'ouverture ; en partie connectée, chaque Héros reçoit son état de captif.</summary>
    public void Load(Warband warband, IReadOnlyList<WarriorOutcomeRow> rows, InjuryCatalog catalog, IInjuryRoster roster)
    {
        _warband = warband;
        _rows = rows;
        _catalog = catalog;
        _roster = roster;
        foreach (var row in rows) row.DecisionsChanged += (_, _) => Session.NotifyDecisionsChanged();
        InitializeConnectedGame();
    }

    private Warband Warband => _warband ?? throw new InvalidOperationException("InjuryStepsViewModel.Load n'a pas été appelé.");

    /// <summary>Guerriers engagés dans cette bataille, une ligne chacun (étape Hors de combat).</summary>
    public IReadOnlyList<WarriorOutcomeRow> WarriorRows => _rows;

    /// <summary>Les lignes des guerriers d'abord (statut, effectif, XP), puis ce que le groupe y ajoute : à un même stade,
    /// l'ordre d'enregistrement compte (un Zombie rejoint un effectif déjà diminué de ses morts).</summary>
    public override IEnumerable<IDraftContributor> Contributors => _rows.SelectMany(r => r.Contributors).Append(_afterInjuries).Append(_sickness);

    public override bool CanGoNext(StepKind kind) => kind switch
    {
        StepKind.Captives => ValidateCaptivesStep(),
        _ => true,
    };

    /// <summary>Carte Blessure d'un guerrier : chaque jet visible doit être saisi.</summary>
    public bool CanGoNextOnInjury(WarriorOutcomeRow row) => ValidateInjuryStep(row);

    /// <summary>Combat de gladiateur (jet principal ou sous-jet) : rien à saisir en cas de victoire ; sinon, la relance.</summary>
    public bool CanGoNextOnPitFight(IPitFightOutcome? outcome) => ValidatePitFightStep(outcome);

    public void Dispose() => _connected.Changed -= OnConnectedChanged;

    // --- Hors de combat (StepKind.OutOfAction) ---------------------------------------------------------------------

    // Un Héros (toujours HeadCount 1) se coche/décoche, mais un groupe d'Hommes de main compte plusieurs figurines - le jet
    // de Blessure Grave se fait par figurine hors de combat, pas une fois pour tout le groupe (règle confirmée par
    // l'utilisateur, 2026-08-17). Stepper +/- borné à [0, HeadCount] ; le clic est la seule voie d'entrée.
    [RelayCommand]
    private void IncrementOutOfAction(WarriorOutcomeRow row) =>
        row.OutOfActionCount = Math.Min(row.Warrior.HeadCount, row.OutOfActionCount + 1);

    [RelayCommand]
    private void DecrementOutOfAction(WarriorOutcomeRow row) =>
        row.OutOfActionCount = Math.Max(0, row.OutOfActionCount - 1);

    // --- Blessure (StepKind.Injury) et combat de gladiateur (StepKind.PitFight) --------------------------------------

    private bool ValidateInjuryStep(WarriorOutcomeRow row)
    {
        var valid = true;
        var rollRequired = Loc["EndOfGameRollRequired"];

        if (row.Warrior.IsHero)
        {
            valid &= Require(string.IsNullOrWhiteSpace(row.InjuryResultText), () => row.RollError = rollRequired);

            if (row.ShowMultipleInjuriesSection)
            {
                valid &= Require(row.MultipleInjuryRolls.Count == 0, () => row.MultipleInjuryCountError = rollRequired);
                // Un sous-jet valide Rancune et sa branche exactement comme le jet principal (2026-09-04) ; Vendu aux Fosses
                // (65) est validé sur sa propre étape, une par occurrence.
                foreach (var sub in row.MultipleInjuryRolls)
                {
                    valid &= Require(string.IsNullOrWhiteSpace(sub.InjuryResultText), () => sub.RollError = rollRequired);
                    if (sub.ShowDeepWoundSubRoll)
                        valid &= Require(!sub.HasValidDeepWoundSubRoll, () => sub.DeepWoundRollError = rollRequired);
                    if (sub.ShowCapturedChoice && sub.IsRansomed)
                        valid &= Require(!sub.HasValidRansomAmount, () => sub.CapturedChoiceError = rollRequired);
                    if (sub.ShowHatredSection)
                        valid &= sub.HatredScope is null
                            ? Require(true, () => sub.HatredRollError = rollRequired)
                            : Require(!sub.HasHatredTarget, () => sub.HatredRollError = Loc["EndOfGameHatredTargetRequired"]);
                    if (sub.ShowInjuryBranchSubRoll)
                        valid &= Require(!sub.HasValidInjuryBranchSubRoll, () => sub.InjuryBranchRollError = rollRequired);
                }
            }

            if (row.ShowHatredSection)
                valid &= row.HatredScope is null
                    ? Require(true, () => row.HatredRollError = rollRequired)
                    : Require(!row.HasHatredTarget, () => row.HatredRollError = Loc["EndOfGameHatredTargetRequired"]);

            if (row.ShowInjuryBranchSubRoll)
                valid &= Require(!row.HasValidInjuryBranchSubRoll, () => row.InjuryBranchRollError = rollRequired);

            if (row.ShowDeepWoundSubRoll)
                valid &= Require(!row.HasValidDeepWoundSubRoll, () => row.DeepWoundRollError = rollRequired);

            if (row.ShowManualCapturedChoice && row.IsRansomed)
                valid &= Require(!row.HasValidRansomAmount, () => row.CapturedChoiceError = rollRequired);
            valid &= ValidateConnectedCapture(row);
        }
        else
        {
            foreach (var figure in row.FigureInjuryRolls)
                valid &= Require(string.IsNullOrWhiteSpace(figure.InjuryResultText), () => figure.RollError = rollRequired);
        }

        return valid;
    }

    private bool ValidatePitFightStep(IPitFightOutcome? outcome)
    {
        if (outcome is null || outcome.WonPitFight) return true;

        var valid = true;
        var rollRequired = Loc["EndOfGameRollRequired"];
        foreach (var reroll in outcome.SoldToPitsRerollRoll)
        {
            valid &= Require(string.IsNullOrWhiteSpace(reroll.InjuryResultText), () => reroll.RollError = rollRequired);
            if (reroll.ShowDeepWoundSubRoll)
                valid &= Require(!reroll.HasValidDeepWoundSubRoll, () => reroll.DeepWoundRollError = rollRequired);
            if (reroll.ShowCapturedChoice && reroll.IsRansomed)
                valid &= Require(!reroll.HasValidRansomAmount, () => reroll.CapturedChoiceError = rollRequired);
        }
        return valid;
    }

    /// <summary>Un combat de gladiateur par occurrence de Vendu aux Fosses (65), dans l'ordre des cartes Blessure : le jet
    /// principal (SubRoll null), puis chaque sous-jet « Blessures multiples » qui y tombe.</summary>
    public IEnumerable<(WarriorOutcomeRow Row, InjurySubRollEntry? SubRoll)> PitFights
    {
        get
        {
            foreach (var row in _rows.Where(r => r.IsOutOfAction))
            {
                if (row.ShowSoldToThePits) yield return (row, null);
                foreach (var sub in row.MultipleInjuryRolls.Where(s => s.ShowSoldToThePits))
                    yield return (row, sub);
            }
        }
    }

    // Lance les dés à la place du joueur (D66 pour un Héros, D6 pour un Homme de main) ; le champ reste modifiable pour un
    // jet physique, et la résolution se fait dès que le jet est complet (WarriorOutcomeRow.OnManualRollChanged).
    [RelayCommand]
    private void AutoRoll(WarriorOutcomeRow row) =>
        row.ManualRoll = (row.Warrior.IsHero ? SeriousInjuryTable.RollDice() : HenchmanInjuryTable.RollDice()).ToString();

    /// <summary>« Blessures multiples » (16/21) : 1D6 sous-jets sur la même table.</summary>
    [RelayCommand]
    private void AutoRollMultipleInjuryCount(WarriorOutcomeRow row) => row.MultipleInjuryCountRoll = Random.Shared.Next(1, 7).ToString();

    /// <summary>Sous-jet « Blessures multiples » d'un Héros (D66) ou jet d'une figurine d'Hommes de main (D6). Un résultat
    /// qui devrait en théorie être relancé est accepté tel quel (décision explicite).</summary>
    [RelayCommand]
    private void AutoRollSubInjury(InjurySubRollEntry entry) =>
        entry.ManualRoll = (entry.IsHero ? SeriousInjuryTable.RollDice() : HenchmanInjuryTable.RollDice()).ToString();

    /// <summary>Rancune (56) : 1D6 de portée de la Haine (HatredTargetTable).</summary>
    [RelayCommand]
    private void AutoRollHatred(WarriorOutcomeRow row) => row.HatredSubRoll = HatredTargetTable.RollDice().ToString();

    /// <summary>Branche de Blessure au bras / Jambe écrasée / Folie (23/25/24).</summary>
    [RelayCommand]
    private void AutoRollInjuryBranch(WarriorOutcomeRow row) => row.InjuryBranchSubRoll = SeriousInjuryEffectTable.RollSubDie().ToString();

    /// <summary>Blessure profonde (35) : 1D3 parties manquées.</summary>
    [RelayCommand]
    private void AutoRollDeepWound(WarriorOutcomeRow row) => row.DeepWoundSubRoll = SeriousInjuryEffectTable.RollD3().ToString();

    [RelayCommand]
    private void AutoRollSubDeepWound(InjurySubRollEntry entry) => entry.DeepWoundSubRoll = SeriousInjuryEffectTable.RollD3().ToString();

    [RelayCommand]
    private void AutoRollSubHatred(InjurySubRollEntry entry) => entry.HatredSubRoll = HatredTargetTable.RollDice().ToString();

    [RelayCommand]
    private void AutoRollSubInjuryBranch(InjurySubRollEntry entry) => entry.InjuryBranchSubRoll = SeriousInjuryEffectTable.RollSubDie().ToString();

    /// <summary>Rancune, portée « toutes les bandes de ce type » (6) : le seul cas qui désigne un type de bande du
    /// catalogue (les autres portées sont un texte libre).</summary>
    [RelayCommand]
    private async Task PickHatredWarbandArchetype(WarriorOutcomeRow row)
    {
        if (await PickWarbandArchetypeAsync() is { } archetype) row.SetHatredTarget(archetype);
    }

    [RelayCommand]
    private async Task PickSubHatredWarbandArchetype(InjurySubRollEntry entry)
    {
        if (await PickWarbandArchetypeAsync() is { } archetype) entry.SetHatredTarget(archetype);
    }

    private async Task<WarbandArchetype?> PickWarbandArchetypeAsync()
    {
        var archetypes = _catalog.WarbandArchetypes;
        var index = await Dialogs.ShowActionSheetAsync(Loc["EndOfGameHatredPickWarbandArchetype"], archetypes.Select(a => a.Name).ToList());
        return index >= 0 && index < archetypes.Count ? archetypes[index] : null;
    }

    /// <summary>La puce ne transmet que le type de bande : il est retiré du jet principal comme des sous-jets qui le
    /// portent.</summary>
    [RelayCommand]
    private void RemoveHatredArchetype(WarbandArchetype archetype)
    {
        foreach (var row in _rows.Where(r => r.HatredTargetWarbandArchetype == archetype))
            row.ClearHatredTargetWarbandArchetype();
        foreach (var sub in _rows.SelectMany(r => r.MultipleInjuryRolls).Where(s => s.HatredTargetWarbandArchetype == archetype))
            sub.ClearHatredTargetWarbandArchetype();
    }

    // --- Bilan des blessures (StepKind.InjuryRecap) -------------------------------------------------------------------

    /// <summary>Qui est mort, combien de figurines chaque groupe perd et ce qu'il en reste, qui perd son équipement
    /// (2026-11-02). Lecture seule, mêmes conditions que Terminer ; Précédent permet encore de corriger un jet.</summary>
    public IEnumerable<InjuryRecapLine> InjuryRecapLines
    {
        get
        {
            foreach (var row in _rows.Where(r => r.IsOutOfAction))
            {
                if (!row.Warrior.IsHero)
                {
                    var deaths = row.FigureDeathCount;
                    if (deaths == 0)
                        yield return new(row.Name, Loc["EndOfGameInjuryRecapNoLoss"], false);
                    else if (row.SurvivingHeadCount <= 0)
                        yield return new(row.Name, Loc["EndOfGameInjuryRecapWiped"], true);
                    else
                        yield return new(row.Name, string.Format(Loc["EndOfGameInjuryRecapFiguresLost"], deaths, row.SurvivingHeadCount), true);
                    continue;
                }

                if (row.IsDeadFromInjuries)
                {
                    yield return new(row.Name, Loc["EndOfGameDeadLabel"], true);
                    continue;
                }

                var injuries = new List<string>();
                if (!string.IsNullOrWhiteSpace(row.InjuryResultText)) injuries.Add(row.InjuryShortName);
                injuries.AddRange(row.MultipleInjuryRolls.Where(s => !string.IsNullOrWhiteSpace(s.InjuryResultText)).Select(s => s.InjuryShortName));
                injuries.AddRange(row.SoldToPitsRerollRoll.Concat(row.MultipleInjuryRolls.SelectMany(s => s.SoldToPitsRerollRoll))
                    .Where(s => !string.IsNullOrWhiteSpace(s.InjuryResultText)).Select(s => s.InjuryShortName));
                yield return new(row.Name, injuries.Count > 0 ? string.Join(", ", injuries) : Loc["EndOfGameInjuryRecapNoLoss"], false);

                if (row.LosesAllEquipment)
                    yield return new(row.Name, Loc["EndOfGameInjuryRecapEquipmentLost"], true);
            }
        }
    }

    /// <summary>La vue du bilan est mise en cache : relue à chaque arrivée sur l'étape.</summary>
    public void RefreshInjuryRecap() => OnPropertyChanged(nameof(InjuryRecapLines));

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
            row.ConnectedCapture = new ConnectedCaptureState(Loc, row, captors);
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

        foreach (var row in _rows.Where(r => r.ConnectedCapture is not null))
        {
            var capture = _connected.FindCapture(row.Warrior.Id);
            row.ConnectedCapture!.Update(capture, Warband.Treasury);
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

    private ConnectedCaptiveRow NewConnectedCaptive(Capture capture)
    {
        var row = new ConnectedCaptiveRow(Loc, capture, _connected.PlayerNameOf(capture.OwnerPlayerId), _catalog.IsUndeadWarband,
            _catalog.IsPossessedWarband);
        row.RefusedFate.PropertyChanged += (_, _) => Session.NotifyDecisionsChanged();
        return row;
    }

    /// <summary>Propriétaire : déclare le guerrier capturé à son capteur (61 confirmé et capteur choisi), ou retire la
    /// déclaration si le jet a changé.</summary>
    private async Task SyncCaptureAsync(WarriorOutcomeRow row)
    {
        if (row.ConnectedCapture is not { } state) return;
        var existing = _connected.FindCapture(row.Warrior.Id);
        if (!row.ShowCapturedChoice)
        {
            if (existing is not null) await _connected.CancelCaptureAsync(row.Warrior.Id);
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
        if (state.SelectedCaptor is null)
        {
            row.CapturedChoiceError = Loc["ConnectedCaptureChooseCaptor"];
            return false;
        }
        if (!state.IsPending) return true;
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

    private bool ValidateConnectedCaptives()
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

    // --- Brouillon --------------------------------------------------------------------------------------------------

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

    /// <summary>Stade AfterInjuries, après les lignes des guerriers : ce que leurs Blessures changent encore
    /// (InjuryDraftProjection), l'or des Blessures (rançons payées, combats de gladiateur) et des captifs, et ce que les
    /// captifs apportent à la bande, comme PostBattleSequenceService.ApplyCaptivesAsync : un Zombie rejoint le groupe de
    /// Zombies vivant dans le brouillon (un nouveau groupe n'y est pas), un sacrifice donne 1 XP au chef survivant.</summary>
    private void ContributeInjuries(WarbandDraft draft)
    {
        foreach (var row in _rows)
            draft.UpdateWarrior(row.Warrior.Id, w => InjuryDraftProjection.Apply(row, w, _catalog.Injuries));

        var captives = CaptiveOutcomes().Select(c => c.Outcome).ToList();
        var gold = _rows.Sum(r => r.TreasuryDelta)
            + captives.Where(c => c.Fate is CaptiveFate.Ransomed or CaptiveFate.SoldToSlavers).Sum(c => Math.Max(0, c.Gold));
        draft.TreasuryInput = draft.TreasuryInput with { TreasuryWithGains = draft.TreasuryInput.TreasuryWithGains + gold };

        var zombies = captives.Count(c => c.Fate == CaptiveFate.KilledForZombie);
        if (zombies > 0 && _catalog.ZombieArchetype is { } zombie)
        {
            // Vivant dans le brouillon : un groupe anéanti dans cette partie garde son dernier effectif, mais il est Mort.
            var zombieGroupIds = _roster.Henchmen.Where(w => !w.IsHero && w.WarriorArchetypeId == zombie.Id).Select(w => w.Id).ToHashSet();
            if (draft.Warriors.FirstOrDefault(w => zombieGroupIds.Contains(w.WarriorId) && w.Status != WarriorStatus.Dead && w.HeadCount > 0) is { } group)
                draft.UpdateWarrior(group.WarriorId, w => w with { HeadCount = w.HeadCount + zombies });
        }

        var sacrifices = captives.Count(c => c.Fate == CaptiveFate.SacrificedForXp);
        if (sacrifices > 0 && _roster.SurvivingLeader is { } leader)
            draft.UpdateWarrior(leader.Id, w => w with { Experience = w.Experience + sacrifices * PostBattleSequenceService.SacrificeExperience });
    }

    /// <summary>Stade Final, comme PostBattleSequenceService.ApplySicknessAsync : un Indisponible qui finit de décompter
    /// redevient Actif sans ses blessures temporaires ; le Héros qui a raté le Puits devient Indisponible.</summary>
    private void ContributeSickness(WarbandDraft draft)
    {
        foreach (var warrior in _roster.PreviouslySick.Where(w => w.SickGamesRemaining <= 1))
        {
            var temporary = warrior.Injuries.Where(i => i.IsTemporary).Select(i => i.Item.Id).ToHashSet();
            draft.UpdateWarrior(warrior.Id, w => w with
            {
                Status = WarriorStatus.Active,
                InjuryIds = w.InjuryIds.Where(id => !temporary.Contains(id)).ToList(),
            });
        }
        if (_roster.WellSickHero is { } sick)
            draft.UpdateWarrior(sick.Id, w => w with { Status = WarriorStatus.Sick });
    }

    // --- Enregistrement -----------------------------------------------------------------------------------------------

    /// <summary>Partie progression de l'écriture d'un guerrier (XP, progressions, promotion), posée par la page jusqu'à
    /// l'extraction de la Progression (tranche 6) : elle passe avant ses Blessures, dans la même boucle, pour garder
    /// l'ordre des phrases d'Historique. Renvoie vrai si le guerrier a changé.</summary>
    public Func<WarriorOutcomeRow, SaveContext, Task<bool>> ApplyProgressionAsync { get; set; } = (_, _) => Task.FromResult(false);

    public override IEnumerable<SaveStep> SaveSteps =>
    [
        new(SaveStepName.WarriorOutcomes, ApplyWarriorOutcomesAsync),
        new(SaveStepName.CapturedEnemies, ApplyCapturedEnemiesAsync),
        // Après WarriorOutcomes, qui resynchronise le statut des guerriers : la maladie l'écraserait sinon (2026-08-18).
        new(SaveStepName.SicknessLifecycle, _ => _sequence.ApplySicknessAsync(_roster.PreviouslySick, _roster.WellSickHero, _roster.DevouredHero)),
    ];

    /// <summary>Chaque guerrier engagé, dans l'ordre : sa progression, puis ses Blessures ; un groupe vide est supprimé,
    /// sinon le guerrier est sauvegardé s'il a changé (InjuryService.FinishWarriorAsync).</summary>
    private async Task ApplyWarriorOutcomesAsync(SaveContext context)
    {
        foreach (var row in _rows)
        {
            var changed = await ApplyProgressionAsync(row, context);
            changed |= await ApplyInjuriesAsync(row, context);
            await _injuries.FinishWarriorAsync(row.Warrior, changed);
        }
    }

    /// <summary>Écritures des Blessures d'un guerrier (InjuryService, Core, testé) : statut, jet principal, Rancune,
    /// Capturé, combat de gladiateur, sous-jets « Blessures multiples », morts par figurine. Le groupe garde l'ordre des
    /// jets et l'Historique. Renvoie vrai si le guerrier a changé.</summary>
    private async Task<bool> ApplyInjuriesAsync(WarriorOutcomeRow row, SaveContext context)
    {
        var warrior = row.Warrior;
        var sentences = context.Sentences;
        var changed = false;
        // Œil crevé (31) : le second force la retraite ; suivi au fil des jets de CE guerrier.
        var alreadyBlindedInOneEye = InjuryStatusRules.HasLostAnEye(warrior.Injuries);

        Task<Injury> ResolveAsync(int roll, string fallbackText, int? branchSubRoll = null) =>
            _injuries.ResolveInjuryAsync(roll, warrior.IsHero, fallbackText, context.Language, branchSubRoll);

        SeriousInjuryOutcome? WithDeepWound(SeriousInjuryOutcome? outcome, string deepWoundSubRoll) =>
            outcome?.Kind == SeriousInjuryEffectKind.MissGamesRollD3
                ? outcome with { Value = int.TryParse(deepWoundSubRoll, out var d3) ? d3 : SeriousInjuryEffectTable.RollD3() }
                : outcome;

        // Un jet D66 complet (catalogue, effet, branche, Rancune) : chaque sous-jet « Blessures multiples » et la relance
        // d'un combat de gladiateur perdu sur un sous-jet. Mort, Capturé et Fosses restent à l'appelant.
        async Task<bool> ApplyInjuryRollCoreAsync(InjurySubRollEntry entry)
        {
            if (string.IsNullOrWhiteSpace(entry.InjuryResultText)) return false;

            var hasRoll = int.TryParse(entry.ManualRoll, out var roll);
            int? branch = entry.ShowInjuryBranchSubRoll && int.TryParse(entry.InjuryBranchSubRoll, out var branchRoll) ? branchRoll : null;
            var outcome = WithDeepWound(entry.ShowInjuryBranchSubRoll
                ? entry.InjuryBranchOutcome
                : hasRoll && SeriousInjuryEffectTable.TryGetOutcome(roll, alreadyBlindedInOneEye, out var o) ? o : null, entry.DeepWoundSubRoll);

            var injury = await ResolveAsync(hasRoll ? roll : -1, entry.ResolvedInjuryText, branch);
            var entryChanged = await _injuries.RecordInjuryAsync(warrior, injury, outcome);
            // Relance d'un combat de gladiateur perdu : pas une nouvelle mise hors de combat, phrase dédiée.
            sentences.Add(string.Format(Loc[entry.IsPitFightReroll ? "HistorySoldToPitsRerollSentence" : "HistoryInjurySentence"],
                warrior.Name, entry.ResolvedInjuryText));

            if (outcome?.Kind == SeriousInjuryEffectKind.ForcedRetirement)
                sentences.Add(string.Format(Loc["HistoryForcedRetirementSentence"], warrior.Name));
            if (hasRoll && InjuryStatusRules.LosesAnEye(roll)) alreadyBlindedInOneEye = true;

            if (entry.HasHatredTarget) await AddHatredAsync(entry.HatredTargetWarbandArchetypeId, entry.HatredTargetFreeText, entry.HatredTargetDisplayName);
            return entryChanged;
        }

        async Task AddHatredAsync(int? archetypeId, string? freeText, string displayName)
        {
            await _injuries.AddHatredAsync(warrior, archetypeId, freeText);
            sentences.Add(string.Format(Loc["HistoryInjurySentence"], warrior.Name, string.Format(Loc["WarriorsHatredChipFormat"], displayName)));
        }

        async Task CaptureAsync(bool isRansomed, string ransomAmount)
        {
            if (isRansomed && int.TryParse(ransomAmount, out var ransom))
            {
                await _injuries.CaptureAsync(Warband, warrior, ransom);
                sentences.Add(string.Format(Loc["HistoryCapturedRansomedSentence"], warrior.Name, ransom));
            }
            else
            {
                await _injuries.CaptureAsync(Warband, warrior, null);
                sentences.Add(string.Format(Loc["HistoryCapturedLostSentence"], warrior.Name));
            }
        }

        // Combat de gladiateur perdu, relance saisie : mort, Capturé, sinon sans armure ni armes.
        async Task AfterPitFightRerollAsync(InjurySubRollEntry reroll)
        {
            if (reroll.IsDeath)
            {
                warrior.Status = WarriorStatus.Dead;
                sentences.Add(string.Format(Loc["HistoryDeathSentence"], warrior.Name));
            }
            else if (reroll.ShowCapturedChoice)
            {
                await CaptureAsync(reroll.IsRansomed, reroll.RansomAmount);
            }
            else
            {
                await _injuries.LosePitFightAsync(warrior);
                sentences.Add(string.Format(Loc["HistorySoldToPitsLostSentence"], warrior.Name));
            }
        }

        void WinPitFight()
        {
            _injuries.WinPitFight(Warband, warrior);
            sentences.Add(string.Format(Loc["HistorySoldToPitsWonSentence"], warrior.Name));
        }

        // Vendu aux Fosses (65) sur un sous-jet : même issue que sur le jet principal, avec une relance complète.
        async Task<bool> ApplyPitFightEntryAsync(InjurySubRollEntry entry)
        {
            if (entry.WonPitFight)
            {
                WinPitFight();
                return true;
            }
            if (entry.SoldToPitsRerollRoll.FirstOrDefault() is not { } reroll || string.IsNullOrWhiteSpace(reroll.InjuryResultText))
                return false;

            await ApplyInjuryRollCoreAsync(reroll);
            await AfterPitFightRerollAsync(reroll);
            return true;
        }

        if (row.Status != warrior.Status)
        {
            warrior.Status = row.Status;
            changed = true;
            if (warrior.Status == WarriorStatus.Dead)
                sentences.Add(string.Format(Loc["HistoryDeathSentence"], warrior.Name));
        }

        if (!string.IsNullOrWhiteSpace(row.InjuryResultText))
        {
            var hasMainRoll = int.TryParse(row.ManualRoll, out var mainRoll);
            int? branchSubRoll = row.ShowInjuryBranchSubRoll && int.TryParse(row.InjuryBranchSubRoll, out var branchRoll) ? branchRoll : null;

            // Palier 1 (SeriousInjuryEffectTable) : un résultat hors Palier 1 reste un texte de référence. Blessure profonde
            // (35) : le 1D3 saisi par le joueur.
            var outcome = WithDeepWound(row.ShowInjuryBranchSubRoll
                ? row.InjuryBranchOutcome
                : hasMainRoll && SeriousInjuryEffectTable.TryGetOutcome(mainRoll, alreadyBlindedInOneEye, out var mainOutcome) ? mainOutcome : null,
                row.DeepWoundSubRoll);

            var injury = await ResolveAsync(hasMainRoll ? mainRoll : -1, row.ResolvedInjuryText, branchSubRoll);
            changed |= await _injuries.RecordInjuryAsync(warrior, injury, outcome);
            sentences.Add(string.Format(Loc["HistoryInjurySentence"], warrior.Name, row.ResolvedInjuryText));
            if (outcome?.Kind == SeriousInjuryEffectKind.ForcedRetirement)
                sentences.Add(string.Format(Loc["HistoryForcedRetirementSentence"], warrior.Name));
            if (hasMainRoll && InjuryStatusRules.LosesAnEye(mainRoll)) alreadyBlindedInOneEye = true;
        }

        // Rancune (56) : une WarriorHatred (une bande du catalogue ou un texte libre), pas une blessure de plus.
        if (row.HasHatredTarget) await AddHatredAsync(row.HatredTargetWarbandArchetypeId, row.HatredTargetFreeText, row.HatredTargetDisplayName);

        // Capturé (61) : racheté, il revient avec son équipement ; sinon perdu pour de bon (le capteur n'est pas modélisé).
        if (row.ShowCapturedChoice)
        {
            await CaptureAsync(row.IsRansomed, row.RansomAmount);
            changed = true;
        }

        // Vendu aux Fosses (65), jet principal : la relance est le seul jet, sans sous-jet de branche.
        if (row.ShowSoldToThePits)
        {
            if (row.WonPitFight)
            {
                WinPitFight();
                changed = true;
            }
            else if (row.SoldToPitsRerollRoll.FirstOrDefault() is { } reroll && !string.IsNullOrWhiteSpace(reroll.InjuryResultText))
            {
                var hasRerollRoll = int.TryParse(reroll.ManualRoll, out var rerollRoll);
                var rerollOutcome = WithDeepWound(
                    hasRerollRoll && SeriousInjuryEffectTable.TryGetOutcome(rerollRoll, alreadyBlindedInOneEye, out var rerollO) ? rerollO : null,
                    reroll.DeepWoundSubRoll);

                var rerollInjury = await ResolveAsync(hasRerollRoll ? rerollRoll : -1, reroll.InjuryResultText);
                changed |= await _injuries.RecordInjuryAsync(warrior, rerollInjury, rerollOutcome);
                sentences.Add(string.Format(Loc["HistoryInjurySentence"], warrior.Name, reroll.InjuryResultText));
                if (hasRerollRoll && InjuryStatusRules.LosesAnEye(rerollRoll)) alreadyBlindedInOneEye = true;

                await AfterPitFightRerollAsync(reroll);
                changed = true;
            }
        }

        // « Blessures multiples » (16/21) : chaque sous-jet est résolu comme un jet complet (2026-09-04) ; un sous-jet qui
        // retombe sur 16/21 n'explose pas en sous-sous-jets.
        foreach (var sub in row.MultipleInjuryRolls)
        {
            if (string.IsNullOrWhiteSpace(sub.InjuryResultText)) continue;

            changed |= await ApplyInjuryRollCoreAsync(sub);
            if (sub.IsDeath)
            {
                warrior.Status = WarriorStatus.Dead;
                sentences.Add(string.Format(Loc["HistoryDeathSentence"], warrior.Name));
                changed = true;
            }
            else if (sub.ShowCapturedChoice)
            {
                await CaptureAsync(sub.IsRansomed, sub.RansomAmount);
                changed = true;
            }
            else if (sub.ShowSoldToThePits)
            {
                changed |= await ApplyPitFightEntryAsync(sub);
            }
        }

        // Un jet D6 par figurine hors de combat d'un groupe d'Hommes de main : les morts sortent de l'effectif, le groupe
        // n'est Mort que s'il est anéanti.
        if (row.FigureInjuryRolls.Count > 0)
        {
            var deaths = row.FigureInjuryRolls.Count(f => !string.IsNullOrWhiteSpace(f.InjuryResultText) && f.IsDeath);
            var wiped = InjuryService.RemoveDeadFigures(warrior, deaths);
            if (deaths > 0)
            {
                changed = true;
                sentences.Add(wiped
                    ? string.Format(Loc["HistoryHenchmanWipedSentence"], warrior.Name)
                    : string.Format(Loc["HistoryHenchmanDeathSentence"], warrior.Name, deaths, warrior.HeadCount));
            }
        }

        return changed;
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

    /// <summary>Avant Load : aucun guerrier.</summary>
    private sealed class EmptyRoster : IInjuryRoster
    {
        public static readonly EmptyRoster Instance = new();

        public Warrior? SurvivingLeader => null;

        public IEnumerable<Warrior> Henchmen => [];

        public IReadOnlyList<Warrior> PreviouslySick => [];

        public Warrior? WellSickHero => null;

        public Warrior? DevouredHero => null;
    }
}

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Groupe Résultat de la Fin de partie : vainqueur et scénario (StepKind.Result, vainqueur partagé en partie
/// connectée), récompenses du scénario (StepKind.ScenarioRewards), objets à usage unique (StepKind.SingleUse).
///
/// Contribue au brouillon : or et pierre magique du scénario, objets consommés pendant la partie au stade
/// AfterInjuries ; objets du scénario dans la réserve
/// au stade BeforeSales, après les trouvailles d'Exploration et avant les objets rares (la saisie d'« Une Poignée d'Or »,
/// qui lit la réserve d'AfterExploration, reste limitée au stock d'avant la bataille). Écrit à Terminer les récompenses
/// du scénario, les objets à usage unique et la fin de la partie.</summary>
public sealed partial class ResultStepsViewModel : StepsViewModel, IDisposable
{
    /// <summary>Clés des options de résultat, dans l'ordre de <see cref="ResultOptions"/>.</summary>
    private static readonly string[] ResultKeys = ["EndOfGameResultVictory", "EndOfGameResultDefeat", "EndOfGameResultDraw"];

    private readonly IWarbandService _warbands;
    private readonly IPostBattleSequenceService _sequence;
    private readonly ISingleUseService _singleUse;
    private readonly IConnectedGame _connected;
    private Warband? _warband;
    private ResultCatalog _catalog = ResultCatalog.Empty;
    private IResultRoster _roster = EmptyRoster.Instance;

    public ResultStepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs, IWarbandService warbands,
        IPostBattleSequenceService sequence, ISingleUseService singleUse, IConnectedGame connected)
        : base(session, loc, dialogs)
    {
        _warbands = warbands;
        _sequence = sequence;
        _singleUse = singleUse;
        _connected = connected;

        // Options fixes, posées ici plutôt qu'au chargement (régression du 2026-09-22, « on a perdu la valeur par défaut
        // du victoire défaite ») : elles existent avant la première liaison de la vue Résultat, toujours l'étape 0.
        foreach (var key in ResultKeys) ResultOptions.Add(Loc[key]);
        SelectedResult = ResultOptions[0];

        ScenarioRewardItems.CollectionChanged += OnScenarioRewardItemsChanged;
        _connected.Changed += OnConnectedChanged;
    }

    /// <summary>Pose la bande, le catalogue et les guerriers ; construit les objets à usage unique et, en partie connectée,
    /// les vainqueurs possibles. Une seule fois, à l'ouverture.</summary>
    public void Load(Warband warband, ResultCatalog catalog, IResultRoster roster)
    {
        _warband = warband;
        _catalog = catalog;
        _roster = roster;
        LoadSingleUses();
        LoadConnectedGame();
    }

    private Warband Warband => _warband ?? throw new InvalidOperationException("ResultStepsViewModel.Load n'a pas été appelé.");

    /// <summary>Ne plus suivre la partie connectée (Fin de partie remplacée par une nouvelle session).</summary>
    public void Dispose() => _connected.Changed -= OnConnectedChanged;

    public override IEnumerable<IDraftContributor> Contributors =>
    [
        new DelegateDraftContributor(DraftStage.AfterInjuries, draft =>
        {
            draft.TreasuryInput = draft.TreasuryInput with { TreasuryWithGains = draft.TreasuryInput.TreasuryWithGains + ScenarioGold };
            draft.Wyrdstone += ScenarioWyrdstoneShards;
        }),
        new DelegateDraftContributor(DraftStage.BeforeSales, draft =>
        {
            foreach (var pick in ScenarioRewardItems)
                draft.Reserve.Add(pick.Item, pick.MaterialRule, 1, ReserveLineOrigin.Scenario);
        }),
        new DelegateDraftContributor(DraftStage.AfterInjuries, ContributeConsumedItems),
        new DelegateDraftContributor(DraftStage.Final, ContributeConsequences),
    ];

    public override IEnumerable<SaveStep> SaveSteps =>
    [
        new(SaveStepName.ScenarioRewards, c => ApplyScenarioRewardsAsync(c.Sentences)),
        new(SaveStepName.SingleUse, c => ApplySingleUseAsync(c.Language, c.Sentences)),
        // La partie est terminée : redonne la main à « Lancer la partie » sur la fiche de bande (Warband.GameInProgress),
        // sans effet si elle n'avait jamais été lancée.
        new(SaveStepName.EndGame, _ =>
        {
            Warband.GameInProgress = false;
            return _warbands.SaveWarbandAsync(Warband);
        }),
    ];

    // --- Résultat (StepKind.Result) ------------------------------------------------------------------------------

    public ObservableCollection<string> ResultOptions { get; } = new();

    private string selectedResult = string.Empty;

    /// <summary>Le sélecteur est lié TwoWay : au réattachement d'une vue d'étape mise en cache, le Picker natif peut
    /// remonter un null transitoire qui effacerait le choix (2026-09-23). Toute valeur absente de ResultOptions est
    /// ignorée : seule une vraie sélection du joueur (ou le défaut posé au constructeur) change le résultat.</summary>
    public string SelectedResult
    {
        get => selectedResult;
        set
        {
            if (!ResultOptions.Contains(value)) return;
            if (!SetProperty(ref selectedResult, value)) return;
            OnPropertyChanged(nameof(IsVictory));
            RefreshResultAgreement();
        }
    }

    public bool IsVictory => SelectedResult == ResultOptions[0];

    /// <summary>Nom du scénario joué, saisie libre, repris dans la phrase d'Historique.</summary>
    [ObservableProperty]
    private string scenarioName = string.Empty;

    /// <summary>Phrase de résultat de l'Historique, avec le scénario s'il a été saisi, entièrement dans la langue
    /// courante (la langue a pu changer depuis l'ouverture).</summary>
    public string ResultHistorySentence()
    {
        var result = Loc[ResultKeys[ResultOptions.IndexOf(SelectedResult)]];
        return string.IsNullOrWhiteSpace(ScenarioName)
            ? string.Format(Loc["HistoryResultSentence"], result)
            : string.Format(Loc["HistoryResultWithScenarioSentence"], result, ScenarioName.Trim());
    }

    // --- Vainqueur de la partie connectée ----------------------------------------------------------------------------

    /// <summary>Partie connectée jouée avec cette bande (fixé au chargement).</summary>
    [ObservableProperty]
    private bool isConnectedGame;

    public ObservableCollection<WinnerOptionRow> WinnerOptions { get; } = [];

    [ObservableProperty]
    private string resultChosenByText = string.Empty;

    /// <summary>Message ambre : le résultat de cette bande contredit le vainqueur déclaré par un autre joueur (jamais
    /// bloquant, le joueur décide) - recette 2.0, deux joueurs pouvaient se déclarer vainqueurs.</summary>
    [ObservableProperty]
    private string resultDisagreementText = string.Empty;

    /// <summary>Joueur de cet appareil et noms des joueurs, pris au chargement : encore lisibles après la fin de la partie.</summary>
    private string _myPlayerId = string.Empty;
    private readonly Dictionary<string, string> _playerNames = new(StringComparer.Ordinal);

    /// <summary>Le joueur a choisi lui-même le vainqueur : un choix reçu ensuite ne l'écrase pas.</summary>
    private bool _resultTouched;

    private WinnerOptionRow? _selectedWinner;

    /// <summary>Vainqueur coché (RadioButtonGroup.SelectedValue, TwoWay) : un choix du joueur est proposé aux autres ; le
    /// null transitoire d'une vue réattachée est ignoré (même parade que SelectedResult).</summary>
    public WinnerOptionRow? SelectedWinner
    {
        get => _selectedWinner;
        set
        {
            if (value is null || value == _selectedWinner) return;
            SelectWinner(value);
        }
    }

    private void LoadConnectedGame()
    {
        IsConnectedGame = _connected.IsActive;
        if (!IsConnectedGame || _connected.LocalPlayerId is not { } me) return;
        _myPlayerId = me;
        foreach (var player in _connected.Players) _playerNames[player.Id] = player.Name;

        foreach (var player in _connected.Players)
            WinnerOptions.Add(new WinnerOptionRow(player.Id, player.Id == me
                ? string.Format(Loc["ConnectedWinnerYou"], player.WarbandName)
                : string.Format(Loc["ConnectedWinnerPlayer"], player.Name, player.WarbandName)));
        WinnerOptions.Add(new WinnerOptionRow(null, Loc["EndOfGameResultDraw"]));
        RestoreMyResult(me);
        ApplySharedResult();
        // La restauration peut tomber sur le résultat déjà affiché, qui ne change alors pas.
        RefreshResultAgreement();
    }

    /// <summary>Fin de partie rouverte, ou appli relancée puis partie reprise : le vainqueur que ce joueur avait déclaré.
    /// Sans lui, le résultat revenait à « Victoire » et les deux bandes gagnaient (recette du 2026-12-28).</summary>
    private void RestoreMyResult(string me)
    {
        if (!_connected.ResultChoices.TryGetValue(me, out var winner)) return;
        if (WinnerOptions.FirstOrDefault(o => o.PlayerId == winner) is not { } row) return;
        _resultTouched = true;
        SelectWinnerRow(row);
    }

    /// <summary>Un message de la partie connectée est arrivé, que l'étape Résultat soit affichée ou non : le vainqueur
    /// reçu est appliqué tout de suite, visible au retour sur l'étape.</summary>
    private void OnConnectedChanged(object? sender, EventArgs e)
    {
        if (!IsConnectedGame) return;
        ApplySharedResult();
        RefreshResultAgreement();
    }

    /// <summary>Recalculé à chaque choix reçu et à chaque changement du résultat de cette bande.</summary>
    private void RefreshResultAgreement()
    {
        if (!IsConnectedGame) return;
        var mine = (GameOutcome)Math.Max(0, ResultOptions.IndexOf(SelectedResult));
        ResultDisagreementText = string.Join(Environment.NewLine, GameResultAgreement.Contradictions(_myPlayerId, mine, _connected.ResultChoices)
            .Select(c => c.Winner is null ? string.Format(Loc["ConnectedResultDisagreeDraw"], NameOf(c.PlayerId))
                : c.Winner == _myPlayerId ? string.Format(Loc["ConnectedResultDisagreeYou"], NameOf(c.PlayerId))
                : c.Winner == c.PlayerId ? string.Format(Loc["ConnectedResultDisagreeSelf"], NameOf(c.PlayerId))
                : string.Format(Loc["ConnectedResultDisagreeOther"], NameOf(c.PlayerId), NameOf(c.Winner))));
    }

    private string NameOf(string playerId) => _playerNames.GetValueOrDefault(playerId, _connected.PlayerNameOf(playerId));

    [RelayCommand]
    private void SelectWinner(WinnerOptionRow row)
    {
        if (row == _selectedWinner && _resultTouched) return;
        _resultTouched = true;
        SelectWinnerRow(row);
        ResultChosenByText = string.Empty;
        _ = _connected.ProposeResultAsync(row.PlayerId);
    }

    /// <summary>Le premier vainqueur proposé pré-remplit le résultat tant que le joueur n'a pas choisi lui-même.</summary>
    private void ApplySharedResult()
    {
        if (_resultTouched || _connected.SharedResult is not { } result || _connected.LocalPlayerId is not { } me) return;
        if (WinnerOptions.FirstOrDefault(o => o.PlayerId == result.WinnerPlayerId) is not { } row) return;
        SelectWinnerRow(row);
        ResultChosenByText = result.ChosenBy == me
            ? string.Empty
            : string.Format(Loc["ConnectedResultChosenBy"], _connected.PlayerNameOf(result.ChosenBy), SelectedResult);
    }

    /// <summary>Vainqueur coché et résultat de cette bande déduit (victoire, défaite, nul) - le choix habituel reste
    /// modifiable en dessous.</summary>
    private void SelectWinnerRow(WinnerOptionRow row)
    {
        foreach (var option in WinnerOptions) option.IsSelected = option == row;
        _selectedWinner = row;
        OnPropertyChanged(nameof(SelectedWinner));
        var index = row.PlayerId is null ? 2 : row.PlayerId == _connected.LocalPlayerId ? 0 : 1;
        SelectedResult = ResultOptions[index];
    }

    // --- Récompenses du scénario (StepKind.ScenarioRewards) ------------------------------------------------------------
    // Pas une étape du livre : chaque scénario décide de ses récompenses, saisies librement ; Suivant sans rien saisir =
    // aucune récompense. Pas d'XP ici : toute l'XP de la partie se saisit à l'étape Expérience.

    /// <summary>Texte plutôt qu'int pour que le champ parte vide.</summary>
    [ObservableProperty]
    private string scenarioGoldText = string.Empty;

    partial void OnScenarioGoldTextChanged(string value) => Session.NotifyDecisionsChanged();

    public int ScenarioGold => int.TryParse(ScenarioGoldText, out var gold) ? gold : 0;

    [ObservableProperty]
    private string scenarioWyrdstoneText = string.Empty;

    partial void OnScenarioWyrdstoneTextChanged(string value) => Session.NotifyDecisionsChanged();

    public int ScenarioWyrdstoneShards => int.TryParse(ScenarioWyrdstoneText, out var shards) ? shards : 0;

    /// <summary>Objets gagnés, qui rejoignent la réserve comme une trouvaille d'Exploration : visibles au Recrutement,
    /// vendables à la Vente et réallouables à un Héros.</summary>
    public ObservableCollection<EquipmentPick> ScenarioRewardItems { get; } = new();

    private void OnScenarioRewardItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Session.NotifyDecisionsChanged();

    /// <summary>Tout le catalogue (« objet quel qu'il soit »), sans coût puisque gagné et non acheté. Matériau
    /// (Gromril/Ithilmar/Ornée) des armes de corps à corps par le dialog des matériaux, sans la bénédiction : la réserve
    /// ne la conserve pas.</summary>
    [RelayCommand]
    private async Task AddScenarioItem()
    {
        var items = await Dialogs.PickEquipmentAsync(Warband.WarbandArchetypeId, allowCreate: false, unrestricted: true);
        var choices = MaterialChoices.Build(items, _catalog.SpecialRules, alreadyHasFreeDagger: true, allowBlessing: false,
            Loc["WarriorsMaterialNormal"]);
        var confirmed = choices.Count > 0 ? await Dialogs.PickMaterialsAsync(choices) : null;
        var resolved = MaterialChoices.Resolve(items, confirmed);

        for (var i = 0; i < items.Count; i++)
            ScenarioRewardItems.Add(new EquipmentPick(items[i], resolved[i].Material));
    }

    [RelayCommand]
    private void RemoveScenarioItem(EquipmentPick pick) => ScenarioRewardItems.Remove(pick);

    public bool HasScenarioRewardsRecap => ScenarioGold != 0 || ScenarioWyrdstoneShards > 0 || ScenarioRewardItems.Count > 0;

    public IEnumerable<string> ScenarioRewardsRecapLines
    {
        get
        {
            if (ScenarioGold != 0) yield return string.Format(Loc["EndOfGameScenarioGoldRecapFormat"], ScenarioGold);
            if (ScenarioWyrdstoneShards > 0) yield return string.Format(Loc["EndOfGameScenarioWyrdstoneRecapFormat"], ScenarioWyrdstoneShards);
            foreach (var pick in ScenarioRewardItems) yield return pick.Name;
        }
    }

    /// <summary>Or et pierre magique par PostBattleSequenceService ; les objets entrent dans la réserve par le brouillon
    /// (écrite par ReserveSaveStep) - ici, seulement leur phrase d'Historique.</summary>
    private async Task ApplyScenarioRewardsAsync(List<string> sentences)
    {
        if (ScenarioGold != 0)
            sentences.Add(string.Format(Loc["HistoryScenarioGoldSentence"], ScenarioGold));
        if (ScenarioWyrdstoneShards > 0)
            sentences.Add(string.Format(Loc["HistoryScenarioWyrdstoneSentence"], ScenarioWyrdstoneShards));
        await _sequence.ApplyScenarioRewardsAsync(Warband, ScenarioGold, ScenarioWyrdstoneShards);

        foreach (var pick in ScenarioRewardItems)
            sentences.Add(string.Format(Loc["HistoryScenarioItemSentence"], pick.Name));
    }

    // --- Objets à usage unique (StepKind.SingleUse) ----------------------------------------------------------------
    // Rappelle ce qui a été pris avant la bataille (retiré de la fiche à Terminer), fait cocher les objets utilisés
    // pendant (Herbes curatives, Eau bénite…) et lancer les tables de conséquences (Ombre Cramoisie, Racine de
    // Mandragore, Champignons). Règles : Core.Rules.SingleUseRules ; écritures : Core.Services.SingleUseService.

    /// <summary>Une saisie de l'étape (case « utilisé », jet) change l'équipement et le profil du brouillon.</summary>
    private void NotifyDraftOn(INotifyPropertyChanged entry, string propertyName) =>
        entry.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == propertyName) Session.NotifyDecisionsChanged();
        };

    /// <summary>« Ombre Cramoisie · Klaus », « Bière de Bugman · la bande ».</summary>
    public List<string> TakenItemLines { get; private set; } = new();
    public bool HasTakenItems => TakenItemLines.Count > 0;

    public List<UsedInBattleEntry> UsedInBattleEntries { get; private set; } = new();
    public bool HasUsedInBattleEntries => UsedInBattleEntries.Count > 0;

    public ObservableCollection<AfterBattleRollEntry> AfterBattleRolls { get; } = new();
    public bool HasAfterBattleRolls => AfterBattleRolls.Count > 0;

    /// <summary>Objets perdus si leur porteur a été mis hors de combat (Habits de soie du chef) : l'étape s'ajoute dès qu'un
    /// tel porteur est coché hors de combat à l'étape précédente.</summary>
    public ObservableCollection<OutOfActionLossEntry> OutOfActionLosses { get; } = new();
    public bool HasOutOfActionLosses => OutOfActionLosses.Count > 0;

    /// <summary>Pertes à appliquer, lues par le brouillon, l'écriture et les phrases. Celle d'un porteur qui n'est plus hors de combat,
    /// ou mort depuis, est ignorée sans être effacée. Ne relit ni l'équipement ni la règle Chef du porteur, que les écritures
    /// précédentes (renvoi, succession) ont pu lui retirer.</summary>
    private IEnumerable<OutOfActionLossEntry> EffectiveLosses =>
        OutOfActionLosses.Where(e => e.IsLost && _roster.IsOutOfAction(e.Warrior) && !_roster.IsDead(e.Warrior));

    // Jets déjà saisis, gardés pour un guerrier qui sort de l'étape puis y revient.
    private readonly Dictionary<int, string> _afterBattleRolls = new();
    private readonly Dictionary<int, string> _outOfActionLossRolls = new();

    public bool HasSingleUseStep => _catalog.GameItemUses.Count > 0 || UsedInBattleEntries.Count > 0 || OutOfActionLossCandidates().Any();

    private Dictionary<int, EquipmentItem> EquipmentById() => _catalog.Equipment.ToDictionary(i => i.Id);

    private IEnumerable<(Warrior Warrior, WarriorEquipment Carried, EquipmentItem Item)> OutOfActionLossCandidates()
    {
        var catalog = EquipmentById();
        return _roster.ActiveWarriors
            .Where(w => _roster.IsOutOfAction(w) && !_roster.IsDead(w))
            .SelectMany(w => w.Equipment.Select(e => (Warrior: w, Carried: e)))
            .Where(x => catalog.TryGetValue(x.Carried.Item.Id, out var item) && SingleUseRules.IsAtRiskAfterOutOfAction(item, x.Warrior.IsLeader))
            .Select(x => (x.Warrior, x.Carried, catalog[x.Carried.Item.Id]));
    }

    private string ItemName(int itemId) => _catalog.Equipment.FirstOrDefault(i => i.Id == itemId)?.Name ?? "?";

    /// <summary>Règle gagnée d'une ligne de table : par id officiel, sinon id local (règle créée dans le Codex).</summary>
    private string? RuleName(AfterBattleOutcome outcome) =>
        outcome.SpecialRuleId is { } official && _catalog.SpecialRules.FirstOrDefault(r => r.OfficialId == official) is { } rule ? rule.Name
        : _catalog.SpecialRules.FirstOrDefault(r => r.Id == outcome.SpecialRuleLocalId)?.Name;

    private void LoadSingleUses()
    {
        var names = _roster.ActiveWarriors.ToDictionary(w => w.Id, w => w.Name);
        TakenItemLines = _catalog.GameItemUses
            .Select(u => $"{ItemName(u.EquipmentItemId)} · {(u.WarriorId is { } id && names.TryGetValue(id, out var name) ? name : Loc["SingleUseTheWarband"])}")
            .ToList();

        var catalog = EquipmentById();
        UsedInBattleEntries = _roster.ActiveWarriors
            .Where(w => w.Status == WarriorStatus.Active)
            .SelectMany(w => w.Equipment.Select(e => (Warrior: w, Carried: e)))
            .Where(x => catalog.TryGetValue(x.Carried.Item.Id, out var item) && SingleUseRules.IsAskedAfterBattle(item))
            .Select(x => new UsedInBattleEntry(x.Carried.Id, x.Carried.NameDisplay, x.Warrior.Name))
            .ToList();
        foreach (var entry in UsedInBattleEntries)
            NotifyDraftOn(entry, nameof(UsedInBattleEntry.IsUsed));
    }

    /// <summary>Un jet par objet pris par un guerrier encore vivant, avec une table de conséquences et pas utilisé pour rien,
    /// puis un jet par objet à risque d'un porteur mis hors de combat. Reconstruit à chaque entrée dans l'étape (un
    /// guerrier tué depuis disparaît) ; les jets déjà saisis sont gardés, même pour un guerrier absent qui reviendrait.</summary>
    public void BuildAfterBattleRolls()
    {
        var catalog = EquipmentById();
        var warriors = _roster.ActiveWarriors.Where(w => !_roster.IsDead(w)).ToDictionary(w => w.Id);
        foreach (var entry in AfterBattleRolls) _afterBattleRolls[entry.UseId] = entry.Roll;
        AfterBattleRolls.Clear();
        foreach (var use in _catalog.GameItemUses.Where(u => !u.WithoutEffect))
        {
            // Une condition par ligne : un mutant de « || » ou de « is not { } x » ne compile pas (variable non assignée).
            if (use.WarriorId is null) continue;
            if (!warriors.TryGetValue(use.WarriorId.Value, out var warrior)) continue;
            if (!catalog.TryGetValue(use.EquipmentItemId, out var item)) continue;
            if (item.SingleUse is null) continue;
            var dice = SingleUseRules.AfterBattleDice(item.SingleUse);
            if (dice is null) continue;
            var entry = new AfterBattleRollEntry(use.Id, warrior, item, dice.Value.Count, dice.Value.Sides, RuleName, Loc);
            if (_afterBattleRolls.TryGetValue(use.Id, out var roll)) entry.Roll = roll;
            NotifyDraftOn(entry, nameof(AfterBattleRollEntry.Roll));
            AfterBattleRolls.Add(entry);
        }
        OnPropertyChanged(nameof(HasAfterBattleRolls));

        foreach (var loss in OutOfActionLosses) _outOfActionLossRolls[loss.WarriorEquipmentId] = loss.Roll;
        OutOfActionLosses.Clear();
        foreach (var (warrior, carried, item) in OutOfActionLossCandidates())
        {
            var entry = new OutOfActionLossEntry(warrior, item, carried.Id, Loc);
            if (_outOfActionLossRolls.TryGetValue(carried.Id, out var roll)) entry.Roll = roll;
            NotifyDraftOn(entry, nameof(OutOfActionLossEntry.Roll));
            OutOfActionLosses.Add(entry);
        }
        OnPropertyChanged(nameof(HasOutOfActionLosses));
    }

    /// <summary>Conséquences tirées (Dépendance, Stupidité…) puis objets perdus hors de combat (Habits de soie) : les
    /// phrases d'Historique écrites à Terminer, reprises telles quelles par le Récap.</summary>
    public IEnumerable<string> AfterBattleConsequenceLines() =>
        AfterBattleRolls.Where(e => e.Outcome is not null).Select(e => $"{e.Warrior.Name} ({e.Item.Name}) : {e.ResultText}")
            .Concat(EffectiveLosses
                .Select(e => string.Format(Loc["HistoryOutOfActionLossSentence"], e.Item.Name, e.Warrior.Name)));

    [RelayCommand]
    private void AutoRollOutOfActionLoss(OutOfActionLossEntry entry) => entry.Roll = Random.Shared.Next(1, 7).ToString();

    [RelayCommand]
    private void AutoRollAfterBattle(AfterBattleRollEntry entry) =>
        entry.Roll = Enumerable.Range(0, entry.DiceCount).Sum(_ => Random.Shared.Next(1, entry.DiceSides + 1)).ToString();

    /// <summary>Comme SingleUseService : un exemplaire retiré de l'équipement porté par objet pris avant la bataille, utilisé
    /// pendant ou perdu hors de combat, avant que les étapes suivantes ne le rendent, le vendent ou le déplacent. Les objets
    /// pris dans la réserve en sont déjà sortis (instantané d'ouverture).</summary>
    private void ContributeConsumedItems(WarbandDraft draft)
    {
        var carriers = _roster.ActiveWarriors
            .SelectMany(w => w.Equipment.Where(e => e.Id > 0).Select(e => (Warrior: w, Carried: e)))
            .ToDictionary(x => x.Carried.Id);
        var consumed = _catalog.GameItemUses.Select(u => u.WarriorEquipmentId)
            .Concat(UsedInBattleEntries.Where(e => e.IsUsed).Select(e => (int?)e.WarriorEquipmentId))
            .Concat(EffectiveLosses.Select(e => (int?)e.WarriorEquipmentId));
        foreach (var id in consumed)
        {
            if (id is not { } carriedId) continue;
            if (!carriers.TryGetValue(carriedId, out var x)) continue;
            draft.ConsumedCopies[carriedId] = draft.ConsumedCopies.GetValueOrDefault(carriedId) + 1;
            draft.UpdateWarrior(x.Warrior.Id, w => w.WithoutOne(x.Carried.Item.Id, x.Carried.MaterialRule?.Id));
        }
    }

    /// <summary>Caractéristiques changées par les conséquences tirées, bornées comme à l'écriture ; dépendance et règle gagnée
    /// ne sont pas dans le brouillon.</summary>
    private void ContributeConsequences(WarbandDraft draft)
    {
        foreach (var roll in AfterBattleRolls)
        {
            if (roll.Outcome is { } outcome && SingleUseRules.PermanentChange(outcome) is var (field, delta))
                draft.UpdateWarrior(roll.Warrior.Id, w => w with { Profile = w.Profile.With(field, delta) });
        }
    }

    /// <summary>En dernier à Terminer : consomme les objets (lignes encore en place après la réserve et la réallocation) et
    /// applique les conséquences aux guerriers que le wizard tient en mémoire, plus réenregistrés ensuite.</summary>
    private async Task ApplySingleUseAsync(string language, List<string> sentences)
    {
        if (!HasSingleUseStep && !EffectiveLosses.Any()) return;
        var results = AfterBattleRolls.Where(e => e.Outcome is not null)
            .Select(e => new AfterBattleResult(e.Warrior.Id, e.Item.Id, e.Outcome!)).ToList();
        sentences.AddRange(AfterBattleConsequenceLines());

        await _singleUse.FinishGameAsync(Warband.Id,
            _roster.ActiveWarriors.ToList(),
            UsedInBattleEntries.Where(e => e.IsUsed).Select(e => new ConsumedItem(e.WarriorEquipmentId, null))
                .Concat(EffectiveLosses.Select(e => new ConsumedItem(e.WarriorEquipmentId, null))).ToList(),
            results, language);
    }

    /// <summary>Avant Load : aucun guerrier.</summary>
    private sealed class EmptyRoster : IResultRoster
    {
        public static readonly EmptyRoster Instance = new();

        public IReadOnlyList<Warrior> ActiveWarriors => [];

        public bool IsOutOfAction(Warrior warrior) => false;

        public bool IsDead(Warrior warrior) => false;
    }
}

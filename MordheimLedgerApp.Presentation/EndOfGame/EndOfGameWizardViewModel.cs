using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Assistant de Fin de partie : il ouvre la session et ses groupes d'étapes, mène le joueur d'une étape à l'autre
/// (<see cref="WizardSteps"/>) et enregistre tout à Terminer. Ce que décide chaque étape vit dans son groupe ; rien n'est écrit en
/// base avant Terminer.</summary>
public sealed partial class EndOfGameWizardViewModel : ObservableObject
{
    private readonly ILocalizer _loc;
    private readonly IEndOfGameDialogs _dialogs;
    private readonly IEndOfGameErrors _errors;
    private readonly Func<int, IConnectedGame> _connect;
    private readonly Func<int, string, Task<EndOfGameData?>> _load;
    private readonly IWarbandService _warbands;
    private readonly PostBattleServices _services;
    private Warband? _warband;

    /// <param name="connect">Partie connectée vue par la Fin de partie de cette bande (id).</param>
    /// <param name="load">Lecture de la bande (id) et du Codex dans une langue ; null si la bande n'existe plus.</param>
    public EndOfGameWizardViewModel(ILocalizer loc, IEndOfGameDialogs dialogs, IEndOfGameErrors errors, Func<int, IConnectedGame> connect,
        Func<int, string, Task<EndOfGameData?>> load, IWarbandService warbands, PostBattleServices services)
    {
        _loc = loc;
        _dialogs = dialogs;
        _errors = errors;
        _connect = connect;
        _load = load;
        _warbands = warbands;
        _services = services;
        // La page se lie avant la fin du chargement : elle trouve déjà des groupes, vides.
        StartSession(new WarbandSnapshot(0, 0, 0, []));
    }

    /// <summary>Ouvre la Fin de partie de cette bande, une seule fois.</summary>
    public Task InitializeAsync(int warbandId) => _dialogs.RunWithLoadingAsync(async () =>
    {
        // Hors du thread d'interface, que la lecture bloquerait ; les affectations y restent.
        var data = await Task.Run(() => _load(warbandId, _loc.Language));
        if (data is null) return;
        _warband = data.Warband;
        StartSession(data.Opening);
        LoadGroups(data);
        // La page est déjà liée : toutes ses liaisons se relisent une fois le chargement fini.
        OnPropertyChanged(nameof(WarriorRows));
        OnPropertyChanged(string.Empty);
    });

    /// <summary>Une ligne par guerrier engagé, chef d'abord.</summary>
    public IReadOnlyList<WarriorOutcomeRow> WarriorRows => _roster.WarriorRows;

    // --- Étape courante ---------------------------------------------------------------------------------------------

    private List<WizardStep> Steps => WizardSteps.Of(_groups, WarriorRows);

    // L'étape elle-même, pas son rang : un duel perdu ou la Fosse peut tuer un guerrier et retirer une étape déjà passée. Le rang connu ne
    // sert que si l'étape courante disparaît à son tour.
    private WizardStep _step = new(StepKind.Result);
    private int _lastStepIndex;

    // Terminer a ramené le joueur à l'étape courante : Suivant le rend au récapitulatif.
    private bool _returnsToRecap;

    /// <summary>Rang de l'étape courante parmi celles que la partie demande en ce moment.</summary>
    public int StepIndex => IndexIn(Steps);

    private WizardStep Current
    {
        get
        {
            var steps = Steps;
            return steps[IndexIn(steps)];
        }
    }

    private int IndexIn(List<WizardStep> steps)
    {
        var index = steps.IndexOf(_step);
        return index >= 0 ? index : Math.Min(_lastStepIndex, steps.Count - 1);
    }

    /// <summary>Choisit la vue de l'étape, construite à la demande par la page.</summary>
    public StepKind CurrentStepKind => Current.Kind;

    public WarriorOutcomeRow? CurrentInjuryWarrior => Current.Warrior;

    /// <summary>Combat de gladiateur de l'étape : le jet principal du guerrier, ou celui d'un sous-jet « Blessures multiples ». Le
    /// Gladiateur et le profil du guerrier se lisent sur <see cref="CurrentInjuryWarrior"/> dans les deux cas.</summary>
    public IPitFightOutcome? CurrentPitFightOutcome => Current.SubRoll is { } sub ? sub : CurrentInjuryWarrior;

    /// <summary>Le sous-jet que l'étape règle, pour son libellé « Blessure X/Y » ; null pour le jet principal.</summary>
    public InjurySubRollEntry? CurrentPitFightSubRoll => Current.SubRoll;

    public bool IsPitFightMainOccurrence => Current.SubRoll is null;

    public WarriorOutcomeRow? CurrentAdvanceWarrior => Current.Warrior;

    /// <summary>Jets des paliers franchis avec l'XP de la bataille, ou avec celle de l'Exploration au second passage.</summary>
    public ObservableCollection<AdvanceRollEntry>? CurrentAdvanceRolls =>
        Current is { Warrior: { } warrior } step ? step.IsExplorationAdvance ? warrior.ExplorationAdvanceRolls : warrior.AdvanceRolls : null;

    public WarriorNameSlot? CurrentRecruitHeroSlot => Current.RecruitHeroSlot;

    public string InjuryProgressLabel =>
        ProgressLabel("EndOfGameInjuryProgressLabel", CurrentInjuryWarrior, WarriorRows.Where(r => r.IsOutOfAction));

    public string AdvanceProgressLabel => ProgressLabel("EndOfGameAdvanceProgressLabel", CurrentAdvanceWarrior,
        Current.IsExplorationAdvance ? Advances.AllOutcomeRows.Where(r => r.HasExplorationMilestone) : WarriorRows.Where(r => r.HasMilestone));

    public string RecruitHeroProgressLabel =>
        ProgressLabel("EndOfGameRecruitHeroProgressLabel", CurrentRecruitHeroSlot, Recruitment.RecruitedHeroes);

    /// <summary>« Blessé 1/2 » : rang de l'élément courant parmi ceux qui ont une étape de cette sorte ; vide sans élément.</summary>
    private string ProgressLabel<T>(string key, T? current, IEnumerable<T> all) where T : class
    {
        if (current is null) return string.Empty;
        var list = all.ToList();
        var index = list.IndexOf(current);
        return index < 0 ? string.Empty : string.Format(_loc[key], index + 1, list.Count);
    }

    // --- En-tête et pied de la page ---------------------------------------------------------------------------------

    public string HeaderSubtitle => _warband?.Name ?? string.Empty;

    public bool CanGoBack => StepIndex > 0;

    public bool IsLastStep => CurrentStepKind == StepKind.Recap;

    public string PrimaryButtonText => IsLastStep ? _loc["BtnSave"] : _loc["LibNext"];

    public ICommand PrimaryButtonCommand => IsLastStep ? FinishCommand : NextCommand;

    // --- Changement d'étape -----------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task Next()
    {
        if (IsLastStep || !CanGoNext()) return;
        if (CurrentStepKind == StepKind.Captives) Injuries.NoteTableExchangesSeen(null);
        else if (CurrentStepKind == StepKind.Injury) Injuries.NoteTableExchangesSeen(CurrentInjuryWarrior);
        await Recruitment.WarnOfWeaponLimitsAsync(CurrentStepKind, CurrentRecruitHeroSlot);
        if (_returnsToRecap)
        {
            await _dialogs.RunStepChangeAsync(ReturnToRecap);
            return;
        }
        await _dialogs.RunStepChangeAsync(() => MoveBy(1));
        // Point de départ d'une annulation par Précédent.
        if (CurrentStepKind == StepKind.EquipmentReallocation) Trading.BeginReallocation();
    }

    [RelayCommand]
    private async Task Back()
    {
        if (!CanGoBack) return;
        if (_returnsToRecap)
        {
            _returnsToRecap = false;
            LeaveStepsAfter(StepIndex);
        }
        Trading.OnLeavingBack(CurrentStepKind);
        await _dialogs.RunStepChangeAsync(() => MoveBy(-1));
    }

    /// <summary>Ce que l'étape exige est saisi ; sinon son groupe affiche ce qui manque.</summary>
    private bool CanGoNext()
    {
        var kind = CurrentStepKind;
        return kind switch
        {
            StepKind.Injury => Injuries.CanGoNextOnInjury(CurrentInjuryWarrior!),
            StepKind.PitFight => Injuries.CanGoNextOnPitFight(CurrentPitFightOutcome),
            StepKind.Captives => Injuries.CanGoNext(kind),
            StepKind.Advance => Advances.CanGoNextOnAdvance(CurrentAdvanceRolls ?? []),
            StepKind.ExplorationRoll or StepKind.ExplorationResult => Exploration.CanGoNext(kind),
            StepKind.RareItems or StepKind.RareItemPurchase or StepKind.EquipmentTrading => Trading.CanGoNext(kind),
            StepKind.DramatisPersonae or StepKind.PairEngagement or StepKind.PairDuel or StepKind.HiredSwords => Mercenaries.CanGoNext(kind),
            StepKind.RecruitHeroDetail => Recruitment.CanGoNextOnHeroDetail(CurrentRecruitHeroSlot!),
            StepKind.AvailableVeterans or StepKind.RecruitVeteranTopUp or StepKind.RecruitHenchmenEquipment or StepKind.RecruitHenchmenNames =>
                Recruitment.CanGoNext(kind),
            _ => true,
        };
    }

    private void MoveBy(int offset) => MoveTo(steps => IndexIn(steps) + offset);

    /// <summary>Terminer refusé : ramène aux Prisonniers ennemis, saisie des étapes suivantes gardée.</summary>
    private void BringBackToCaptives()
    {
        MoveTo(steps => steps.FindIndex(s => s.Kind == StepKind.Captives));
        _returnsToRecap = true;
    }

    /// <summary>Le joueur veut noter l'issue d'un échange passé à la table après son étape : l'y ramène, la première s'il y en a
    /// plusieurs, saisie des étapes suivantes gardée.</summary>
    private void BringBackToTableExchange()
    {
        if (Injuries.OwnExchangesUnseenAtTable is not [var warrior, ..])
        {
            BringBackToCaptives();
            return;
        }
        MoveTo(steps => steps.FindIndex(s => s.Kind == StepKind.Injury && s.Warrior == warrior));
        _returnsToRecap = true;
    }

    /// <summary>Rappel des échanges passés à la table après leur étape. Vrai si le joueur enregistre quand même, ou s'il n'y en a
    /// pas.</summary>
    private async Task<bool> ConfirmTableExchangesAsync()
    {
        var names = Injuries.OwnExchangesUnseenAtTable.Select(r => r.Warrior.Name)
            .Concat(Injuries.CaptivesUnseenAtTable.Select(c => c.Title)).ToList();
        if (names.Count == 0) return true;
        return await _dialogs.ConfirmAsync(_loc["EndOfGameTableCaptivesTitle"],
            string.Format(_loc["EndOfGameTableCaptivesMessage"], string.Join(", ", names)),
            _loc["EndOfGameTableCaptivesSave"], _loc["EndOfGameTableCaptivesReview"], destructive: false);
    }

    /// <summary>Terminer refusé, il manque de l'or : ramène à la dernière étape que le solde bloque, d'où Précédent atteint les autres
    /// dépenses. Achat et vente, toujours là, l'est forcément.</summary>
    private void BringBackToLastSpendingStep()
    {
        MoveTo(steps =>
        {
            var index = steps.Count - 1;
            do _step = steps[--index];
            while (index > 0 && !(IsSpendingStep(CurrentStepKind) && !CanGoNext()));
            return index;
        });
        LeaveStepsAfter(StepIndex);
    }

    private static bool IsSpendingStep(StepKind kind) => kind is StepKind.EquipmentTrading or StepKind.RecruitHeroDetail or StepKind.RecruitVeteranTopUp
        or StepKind.RecruitHenchmenEquipment or StepKind.HiredSwords;

    /// <summary>Rend le joueur au récapitulatif sans repasser par les étapes déjà remplies, ou s'arrête à la première que ses corrections
    /// bloquent. Y repasser une à une laisserait changer ce que visent les ventes et les déplacements gardés.</summary>
    private void ReturnToRecap()
    {
        _returnsToRecap = false;
        MoveTo(AdvanceToBlockedStepOrRecap);
        if (!IsLastStep) LeaveStepsAfter(StepIndex);
    }

    private int AdvanceToBlockedStepOrRecap(List<WizardStep> steps)
    {
        var index = IndexIn(steps);
        do _step = steps[++index];
        while (!IsLastStep && CanGoNext());
        return index;
    }

    /// <summary>Quitte par Précédent les étapes au-delà de ce rang : ce que chacune annule alors ne vise jamais un objet disparu.</summary>
    private void LeaveStepsAfter(int index)
    {
        foreach (var step in Steps.Skip(index + 1).Reverse()) Trading.OnLeavingBack(step.Kind);
    }

    /// <summary>Passe à une étape et la prépare avant de l'annoncer : la page ne construit sa vue qu'une fois ses données
    /// prêtes.</summary>
    /// <param name="indexIn">Rang de l'étape parmi celles que la partie demande.</param>
    private void MoveTo(Func<List<WizardStep>, int> indexIn)
    {
        // D'abord les Héros promus : une promotion décidée sur l'étape quittée peut ajouter la Progression du promu juste après elle, et
        // les effets de l'étape se préparent aussi pour lui.
        SyncPromotedHeroRows();
        var steps = Steps;
        _lastStepIndex = indexIn(steps);
        _step = steps[_lastStepIndex];
        PrepareStep();
        // Les vues d'étape restent en mémoire : ce qui dépend de saisies faites ailleurs se relit à chaque passage.
        NotifyTreasuryChanged();
        Exploration.RefreshWyrdstoneSale();
        SyncPostInjuryDeaths();
        NotifyRosterChanged();
        if (CurrentStepKind == StepKind.InjuryRecap) Injuries.RefreshInjuryRecap();
        if (CurrentStepKind == StepKind.Recap) Recap.Refresh();
        NotifyStepChanged();
    }

    private void NotifyStepChanged()
    {
        OnPropertyChanged(nameof(StepIndex));
        OnPropertyChanged(nameof(CurrentStepKind));
        OnPropertyChanged(nameof(CurrentInjuryWarrior));
        OnPropertyChanged(nameof(CurrentPitFightOutcome));
        OnPropertyChanged(nameof(CurrentPitFightSubRoll));
        OnPropertyChanged(nameof(IsPitFightMainOccurrence));
        OnPropertyChanged(nameof(InjuryProgressLabel));
        OnPropertyChanged(nameof(CurrentAdvanceWarrior));
        OnPropertyChanged(nameof(CurrentAdvanceRolls));
        OnPropertyChanged(nameof(AdvanceProgressLabel));
        OnPropertyChanged(nameof(CurrentRecruitHeroSlot));
        OnPropertyChanged(nameof(RecruitHeroProgressLabel));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(IsLastStep));
        OnPropertyChanged(nameof(PrimaryButtonText));
        OnPropertyChanged(nameof(PrimaryButtonCommand));
    }

    /// <summary>Ce que l'étape propose à l'arrivée : effets de compétences et d'objets, jets des objets à usage unique, XP pré-remplie.
    /// Ses lignes gardent ce que le joueur a coché, utilisé ou saisi quand il y revient. Pendant que l'étape est
    /// ouverte, aucun champ où le joueur peut être en train de taper n'est reconstruit.</summary>
    private void PrepareStep()
    {
        switch (CurrentStepKind)
        {
            case StepKind.Injury:
                Injuries.PrepareInjuryStep(CurrentInjuryWarrior!);
                break;
            case StepKind.SingleUse:
                Result.BuildAfterBattleRolls();
                break;
            case StepKind.Experience:
                Advances.ApplyExperiencePrefill();
                break;
            case StepKind.ExplorationRoll:
                Exploration.PrepareRollStep();
                break;
            case StepKind.RareItems:
                Trading.PrepareRareItemsStep();
                break;
            case StepKind.RareItemPurchase or StepKind.EquipmentTrading or StepKind.RecruitHeroDetail or StepKind.RecruitHenchmenEquipment:
                Trading.PrepareHaggle();
                break;
            case StepKind.EquipmentReallocation:
                _ = _errors.RunAsync(Trading.PrepareReallocationAsync, nameof(Trading.PrepareReallocationAsync));
                break;
        }
    }

    // --- Sortie et enregistrement -----------------------------------------------------------------------------------

    /// <summary>✕ et retour Android : confirmés dès qu'une étape est passée, la saisie n'étant gardée nulle part.</summary>
    [RelayCommand]
    private async Task Exit()
    {
        if (CanGoBack && !await _dialogs.ConfirmAsync(_loc["EndOfGameExitConfirmTitle"], _loc["EndOfGameExitConfirmMessage"],
                _loc["DialogDiscardAction"], _loc["DialogKeepEditingAction"], destructive: true))
            return;
        await CloseAsync();
    }

    /// <summary>Enregistre toute la Fin de partie dans une seule transaction, puis revient à la fiche. Un captif de la partie connectée
    /// arrivé ou changé depuis son étape doit d'abord être réglé, et l'or qu'il a repris retrouvé :
    /// rien n'est enregistré, le joueur y est ramené. Après un échec, rien n'est écrit
    /// mais les guerriers en mémoire ont pu changer : l'assistant se ferme aussi, et la fiche relit la base.</summary>
    [RelayCommand]
    private async Task Finish()
    {
        if (_warband is null) return;
        // Avant les contrôles : l'état des échanges peut changer pendant la question.
        if (!await ConfirmTableExchangesAsync())
        {
            await _dialogs.RunStepChangeAsync(BringBackToTableExchange);
            return;
        }
        if (!Injuries.ValidateConnectedCaptives())
        {
            await _dialogs.RunStepChangeAsync(BringBackToCaptives);
            return;
        }
        // Une rançon retirée par l'autre joueur alors qu'elle est déjà dépensée.
        if (FinalDraft.Treasury < 0)
        {
            await _dialogs.RunStepChangeAsync(BringBackToLastSpendingStep);
            return;
        }
        var saved = false;
        try
        {
            await _dialogs.RunWithLoadingAsync(() => _warbands.RunInTransactionAsync(SaveAsync));
            saved = true;
            _connected.GameSaved();
        }
        catch (Exception ex)
        {
            _errors.Log("EndOfGame.Finish", ex);
            await _dialogs.ShowInfoAsync(_loc["ErrorTitle"], string.Format(_loc["EndOfGameSaveFailed"], ex.Message));
        }
        await CloseAsync();
        if (saved) await _dialogs.GameSavedAsync();
    }

    /// <summary>La bande telle que Terminer doit la laisser en base.</summary>
    internal WarbandDraft FinalDraft => _session.Draft(DraftStage.Final);

    private Task SaveAsync()
    {
        // Brouillon final, réductions de Marchandage et coût des recrues figés avant l'écriture, qui modifie les guerriers dont ils
        // dépendent.
        var context = new SaveContext
        {
            Language = _loc.Language,
            FinalDraft = FinalDraft,
            HaggleSavings = Trading.CurrentHaggleSavings(),
            Recruitment = Recruitment.CurrentDecisions(),
        };
        context.Sentences.Add(Result.ResultHistorySentence());

        // Chaque groupe donne ses étapes d'enregistrement ; l'ordre est celui de SaveStepName, qu'EndOfGameSave vérifie.
        SaveStep[] steps =
        [
            .. Result.SaveSteps, .. Injuries.SaveSteps, .. Exploration.SaveSteps, .. Trading.SaveSteps, .. Mercenaries.SaveSteps,
            .. Recruitment.SaveSteps, .. Recap.SaveSteps, ReserveSaveStep.Create(_services.Trading, _session.Opening),
        ];
        return new EndOfGameSave(steps.OrderBy(s => s.Name).ToList()).ApplyAsync(context);
    }

    private async Task CloseAsync()
    {
        await _dialogs.CloseAsync();
        LeaveConnectedGame();
    }
}

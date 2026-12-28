using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Data;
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
/// équipement perdu (InjuryDraftProjection), or des rançons, des combats de gladiateur et des captifs, XP d'un sacrifice ;
/// au stade AfterExploration, les captifs devenus Zombies ; au stade Final, la maladie (Indisponibles qui décomptent, Héros
/// du Puits). Écrit à Terminer la partie blessures de WarriorOutcomes, les captifs (CapturedEnemies) et la maladie
/// (SicknessLifecycle).</summary>
public sealed partial class InjuryStepsViewModel : StepsViewModel, IDisposable
{
    private readonly IInjuryService _injuries;
    private readonly InjuryWriter _writer;
    private readonly IPostBattleSequenceService _sequence;
    private readonly IConnectedGame _connected;
    private readonly IDraftContributor _afterInjuries;
    private readonly IDraftContributor _captiveZombies;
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
        _writer = new InjuryWriter(injuries, loc);
        _sequence = sequence;
        _connected = connected;
        _afterInjuries = new DelegateDraftContributor(DraftStage.AfterInjuries, ContributeInjuries);
        _captiveZombies = new DelegateDraftContributor(DraftStage.AfterExploration, ContributeCaptiveZombies);
        _sickness = new DelegateDraftContributor(DraftStage.Final, ContributeSickness);
        // Écouté dès la construction (point de revue 5) : un message du lobby arrivé hors de l'étape concernée est
        // appliqué aux lignes, donc à la session, et visible au retour sur l'étape.
        _connected.Changed += OnConnectedChanged;
    }

    /// <summary>Pose la bande, les lignes des guerriers engagés, le catalogue et le roster.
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
    /// l'ordre d'enregistrement compte. À enregistrer après l'Exploration : un captif tué peut rejoindre le groupe de Zombies
    /// qu'elle vient de reformer.</summary>
    public override IEnumerable<IDraftContributor> Contributors =>
        _rows.SelectMany(r => r.Contributors).Append(_afterInjuries).Append(_captiveZombies).Append(_sickness);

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
        var archetypes = await _catalog.WarbandArchetypesIn(Loc.Language);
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

    // --- Brouillon --------------------------------------------------------------------------------------------------

    /// <summary>Stade AfterInjuries, après les lignes des guerriers : ce que leurs Blessures changent encore
    /// (InjuryDraftProjection), l'or des Blessures (rançons payées, combats de gladiateur) et des captifs, et 1 XP au
    /// chef survivant par captif sacrifié, comme PostBattleSequenceService.ApplyCaptivesAsync.</summary>
    private void ContributeInjuries(WarbandDraft draft)
    {
        foreach (var row in _rows)
            draft.UpdateWarrior(row.Warrior.Id, w => InjuryDraftProjection.Apply(row, w, _catalog.Injuries));

        var captives = CaptiveOutcomes().Select(c => c.Outcome).ToList();
        var gold = _rows.Sum(r => r.TreasuryDelta)
            + captives.Where(c => c.Fate is CaptiveFate.Ransomed or CaptiveFate.SoldToSlavers).Sum(c => Math.Max(0, c.Gold));
        draft.TreasuryInput = draft.TreasuryInput with { TreasuryWithGains = draft.TreasuryInput.TreasuryWithGains + gold };

        var sacrifices = captives.Count(c => c.Fate == CaptiveFate.SacrificedForXp);
        if (sacrifices > 0 && _roster.SurvivingLeader is { } leader)
            draft.UpdateWarrior(leader.Id, w => w with { Experience = w.Experience + sacrifices * PostBattleSequenceService.SacrificeExperience });
    }

    /// <summary>Captifs tués pour en faire des Zombies : autant de places prises dans la bande.</summary>
    public int CaptiveZombieCount => _catalog.ZombieArchetype is null ? 0 : CaptiveOutcomes().Count(c => c.Outcome.Fate == CaptiveFate.KilledForZombie);

    public int? CaptiveZombieArchetypeId => _catalog.ZombieArchetype?.Id;

    /// <summary>Stade AfterExploration, comme PostBattleSequenceService.ApplyCaptivesAsync, qui passe après les récompenses de
    /// l'Exploration et les morts de la bataille : les captifs tués rejoignent le groupe de Zombies vivant,
    /// sinon ils en forment un.</summary>
    private void ContributeCaptiveZombies(WarbandDraft draft)
    {
        var zombies = CaptiveZombieCount;
        if (zombies == 0 || _catalog.ZombieArchetype is not { } zombie) return;

        // Vivant dans le brouillon : statut et effectif d'après les Blessures et l'Exploration de cette partie.
        var henchmen = _roster.Henchmen.ToDictionary(w => w.Id);
        if (draft.Warriors.FirstOrDefault(w => henchmen.TryGetValue(w.WarriorId, out var henchman)
                && CaptiveRules.IsLivingZombieGroup(henchman.IsHero, henchman.WarriorArchetypeId, w.Status, w.HeadCount, zombie.Id)) is { } group)
            draft.UpdateWarrior(group.WarriorId, w => w with { HeadCount = w.HeadCount + zombies });
        else
            draft.Warriors.Add(WarriorDraft.From(zombie.ToWarrior(zombie.Name)) with
            {
                WarriorId = CreatedWarriorDraftIds.CaptiveZombies,
                HeadCount = zombies,
            });
    }

    /// <summary>Le Héros qui a raté le Puits et qui sera Indisponible ; null s'il a été renvoyé ou tué en duel
    /// depuis, il ne revient pas dans la bande.</summary>
    private Warrior? WellSickHero => _roster.WellSickHero is { } hero
        && !_rows.Any(r => ReferenceEquals(r.Warrior, hero) && (r.IsDead || r.IsFullyDismissed)) ? hero : null;

    /// <summary>Stade Final, comme PostBattleSequenceService.ApplySicknessAsync : un Indisponible qui finit de décompter
    /// redevient Actif sans ses blessures temporaires ; le Héros qui a raté le Puits devient Indisponible.</summary>
    private void ContributeSickness(WarbandDraft draft)
    {
        foreach (var warrior in _roster.PreviouslySick.Where(w => SicknessRules.RecoversAfterGame(w.SickGamesRemaining)))
        {
            var temporary = warrior.Injuries.Where(i => i.IsTemporary).Select(i => i.Item.Id).ToHashSet();
            draft.UpdateWarrior(warrior.Id, w => w with
            {
                Status = WarriorStatus.Active,
                InjuryIds = w.InjuryIds.Where(id => !temporary.Contains(id)).ToList(),
            });
        }
        if (WellSickHero is { } sick)
            draft.UpdateWarrior(sick.Id, w => w with { Status = WarriorStatus.Sick });
    }

    // --- Enregistrement -----------------------------------------------------------------------------------------------

    /// <summary>Partie progression de l'écriture d'un guerrier (XP, progressions, promotion), celle du groupe Progression
    /// (AdvanceStepsViewModel.ApplyProgressionAsync), posée par l'assistant : elle passe avant ses Blessures, dans la même
    /// boucle, pour garder l'ordre des phrases d'Historique. Renvoie vrai si le guerrier a changé.</summary>
    public Func<WarriorOutcomeRow, SaveContext, Task<bool>> ApplyProgressionAsync { get; set; } = (_, _) => Task.FromResult(false);

    public override IEnumerable<SaveStep> SaveSteps =>
    [
        new(SaveStepName.WarriorOutcomes, ApplyWarriorOutcomesAsync),
        new(SaveStepName.CapturedEnemies, ApplyCapturedEnemiesAsync),
        // Après WarriorOutcomes, qui resynchronise le statut des guerriers : la maladie l'écraserait sinon (2026-08-18).
        new(SaveStepName.SicknessLifecycle, _ => _sequence.ApplySicknessAsync(_roster.PreviouslySick, WellSickHero, _roster.DevouredHero)),
    ];

    /// <summary>Chaque guerrier engagé, dans l'ordre : sa progression, puis ses Blessures (InjuryWriter) ; un groupe vide est supprimé,
    /// sinon le guerrier est sauvegardé s'il a changé (InjuryService.FinishWarriorAsync).</summary>
    private async Task ApplyWarriorOutcomesAsync(SaveContext context)
    {
        foreach (var row in _rows)
        {
            var changed = await ApplyProgressionAsync(row, context);
            changed |= await _writer.ApplyAsync(Warband, row, context);
            await _injuries.FinishWarriorAsync(row.Warrior, changed);
        }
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

        public EffectSubject SubjectFor(WarriorOutcomeRow row) => new(row.Warrior);
    }
}

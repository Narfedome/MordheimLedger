using System.ComponentModel;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Les groupes d'étapes de l'assistant, tous sur la même session, et ce que la décision de l'un fait relire aux autres.</summary>
public sealed partial class EndOfGameWizardViewModel
{
    private EndOfGameSession _session = null!;
    private EndOfGameGroups _groups = null!;
    private EndOfGameRoster _roster = null!;
    private IConnectedGame _connected = null!;

    public ResultStepsViewModel Result => _groups.Result;

    public InjuryStepsViewModel Injuries => _groups.Injuries;

    public AdvanceStepsViewModel Advances => _groups.Advances;

    public ExplorationStepsViewModel Exploration => _groups.Exploration;

    public TradingStepsViewModel Trading => _groups.Trading;

    public MercenaryStepsViewModel Mercenaries => _groups.Mercenaries;

    public RecruitmentStepsViewModel Recruitment => _groups.Recruitment;

    public RecapStepsViewModel Recap { get; private set; } = null!;

    /// <summary>Nouvelle session sur cet instantané, avec ses groupes. Leurs contributeurs au brouillon s'enregistrent dans l'ordre du
    /// livre ; ceux des Blessures et de la Progression, qui portent sur les lignes des guerriers, au chargement.</summary>
    private void StartSession(WarbandSnapshot opening)
    {
        if (_groups is not null) LeaveConnectedGame();
        _session = new EndOfGameSession(opening);
        _connected = _connect(opening.WarbandId);
        _connected.Ended += OnConnectedGameEnded;

        var advances = new AdvanceStepsViewModel(_session, _loc, _dialogs, _services.Advancement, _warbands);
        _groups = new EndOfGameGroups(
            new ResultStepsViewModel(_session, _loc, _dialogs, _warbands, _services.Sequence, _services.SingleUse, _connected),
            new InjuryStepsViewModel(_session, _loc, _dialogs, _services.Injuries, _services.Sequence, _connected)
            {
                ApplyProgressionAsync = advances.ApplyProgressionAsync,
            },
            advances,
            new ExplorationStepsViewModel(_session, _loc, _dialogs, _services.ExplorationRewards, _services.Sequence),
            new TradingStepsViewModel(_session, _loc, _dialogs, _services.Trading, _services.SpellLearning, _services.Roster),
            new MercenaryStepsViewModel(_session, _loc, _dialogs, _warbands, _services.Sequence, _connected),
            new RecruitmentStepsViewModel(_session, _loc, _dialogs, _services.Roster, _services.LeaderSuccession, _warbands));
        Mercenaries.IsPersonaRecruitedThisGame = Trading.IsPersonaRecruited;
        _roster = new EndOfGameRoster(_loc, _session, _groups);
        // En dernier : il relit les décisions de tous les autres groupes et ne contribue pas au brouillon.
        Recap = new RecapStepsViewModel(_session, _loc, _dialogs, _warbands, _groups);

        WatchGroups();
        IEnumerable<IDraftContributor> contributors =
        [
            .. Exploration.Contributors, .. Mercenaries.Contributors, .. Trading.Contributors,
            // Apports à la réserve, dans l'ordre des étapes.
            Exploration.ReserveItemsContributor, .. Result.Contributors, .. Trading.ReserveContributors, Recruitment.DismissalContributor,
            .. Trading.EquipmentContributors, .. Recruitment.Contributors,
        ];
        foreach (var contributor in contributors) _session.Register(contributor);
    }

    private void LoadGroups(EndOfGameData data)
    {
        var warband = data.Warband;
        _roster.Load(data);
        // Statut, effectif et XP de chaque guerrier, puis ce que ses Blessures y changent ; les Progressions ensuite : un promu part de
        // l'XP de son groupe après la bataille.
        Injuries.Load(warband, WarriorRows, data.Injuries, _roster);
        foreach (var contributor in Injuries.Contributors) _session.Register(contributor);
        Advances.Load(warband, WarriorRows, new AdvanceCatalog(_roster.Promotion, data.SkillIdsByOfficialId, _roster.RatingBeforeGame), _roster);
        foreach (var contributor in Advances.Contributors) _session.Register(contributor);

        Mercenaries.Load(warband, data.Mercenaries, _roster);
        Recruitment.Load(warband, WarriorRows, data.Recruitment, _roster, Trading.RecruitedWith);
        Result.Load(warband, data.Result, _roster);
        var findWarriorArchetype = data.Exploration.FindWarriorArchetypeAsync;
        Exploration.Load(warband, WarriorRows, data.Exploration with
        {
            FindWarriorArchetypeAsync = (officialId, language) => FindOrReportAsync(() => findWarriorArchetype(officialId, language)),
        }, _roster);
        Trading.Load(warband, WarriorRows, data.Trading, _roster, Recruitment);

        // Après le Recrutement : à chaque mort, il a déjà relu ses renforts quand l'assistant relit le reste.
        foreach (var row in WarriorRows) row.PropertyChanged += OnWarriorChanged;
    }

    /// <summary>Lecture d'un type de guerrier d'une autre bande, dont l'échec est signalé au joueur ; null alors, comme s'il n'existait
    /// pas.</summary>
    private async Task<WarriorArchetype?> FindOrReportAsync(Func<Task<WarriorArchetype?>> find)
    {
        WarriorArchetype? found = null;
        await _errors.RunAsync(async () => found = await find(), nameof(FindOrReportAsync));
        return found;
    }

    /// <summary>Partie connectée fermée pendant la Fin de partie : le joueur l'apprend ici, la fiche ne le dirait qu'une fois revenue à
    /// l'écran.</summary>
    private void OnConnectedGameEnded(object? sender, LobbyCloseReason reason)
    {
        if (!Result.IsConnectedGame) return;
        _connected.EndAnnounced();
        var message = _loc[LobbyTexts.CloseReasonKey(reason, gameStarted: true)];
        // Le message d'un joueur retiré dit déjà que ses échanges se règlent à la table.
        if (_connected.HasCaptures && reason != LobbyCloseReason.Removed) message += " " + _loc["ConnectedGameEndedCaptives"];
        _ = _errors.RunAsync(() => _dialogs.ShowInfoAsync(_loc["LobbyTitle"], message), nameof(OnConnectedGameEnded));
    }

    /// <summary>La partie connectée vit plus longtemps que l'assistant et que sa session vide d'avant le chargement : ils cessent de
    /// l'écouter.</summary>
    private void LeaveConnectedGame()
    {
        _connected.Ended -= OnConnectedGameEnded;
        Result.Dispose();
        Injuries.Dispose();
    }

    // --- Ce qu'une décision fait relire ailleurs --------------------------------------------------------------------

    private void WatchGroups()
    {
        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EndOfGameSession.Draft)) NotifyTreasuryChanged();
        };
        Result.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ResultStepsViewModel.ScenarioWyrdstoneText)) Exploration.RefreshWyrdstoneSale();
        };
        Exploration.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ExplorationStepsViewModel.PitDevouredHero) or nameof(ExplorationStepsViewModel.StatTestSickHero))
                SyncPostInjuryDeaths();
        };
        Mercenaries.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MercenaryStepsViewModel.WantsDuel) or nameof(MercenaryStepsViewModel.LostAnyDuel)) SyncPostInjuryDeaths();
        };
        Trading.PropertyChanged += (_, e) =>
        {
            // Une bande qui vient d'engager la paire ne se voit plus proposer de la corrompre.
            if (e.PropertyName == nameof(TradingStepsViewModel.RareItemPurchaseTotalCost)) Mercenaries.RefreshRoster();
        };
        Recruitment.PropertyChanged += (_, e) =>
        {
            // Une recrue de plus ou de moins est un porteur de Réallouer. Annoncée juste après RecruitedHeroRows : vaut pour les deux.
            if (e.PropertyName == nameof(RecruitmentStepsViewModel.RecruitedHenchmanRows)) Trading.RefreshReallocation();
        };
        // Un Héros promu fait sa recherche d'objet rare, comme les autres Héros.
        Advances.PromotedHeroRowAdded += row =>
        {
            Trading.AddSearch(row);
            row.PropertyChanged += OnPromotedHeroChanged;
        };
        Advances.PromotedHeroRowRemoved += row =>
        {
            row.PropertyChanged -= OnPromotedHeroChanged;
            // Dévoré puis jamais promu : sa figurine est de retour dans le groupe.
            if (row.IsDead) Recruitment.RefreshDepartures();
            Trading.RemoveSearch(row);
            // Un choix d'Exploration qui le désignait retombe sur « aucun ».
            Exploration.PromotedHeroesChanged(row);
        };
    }

    /// <summary>Lignes des Héros promus à jour ; les choix d'Exploration qui les désignent se relisent si l'une est apparue ou a
    /// disparu.</summary>
    private void SyncPromotedHeroRows()
    {
        if (Advances.SyncPromotedHeroRows()) Exploration.PromotedHeroesChanged(null);
    }

    /// <summary>Le brouillon a changé : le solde de chaque groupe se relit, et ce que l'étape ouverte construit d'après lui.</summary>
    private void NotifyTreasuryChanged()
    {
        Trading.RefreshTreasury();
        Mercenaries.RefreshTreasury();
        Exploration.RefreshTreasury();
        Recruitment.RefreshTreasury();
        switch (CurrentStepKind)
        {
            case StepKind.Experience:
                Advances.RefreshExperiencePrefill();
                break;
            case StepKind.LeaderSuccession:
                Recruitment.BuildLeaderCandidates();
                break;
            case StepKind.TomeOfMagic:
                _ = _errors.RunAsync(Trading.BuildTomeEntriesAsync, nameof(Trading.BuildTomeEntriesAsync));
                break;
        }
    }

    /// <summary>Reporte sur les lignes les morts et les absences décidées après l'étape Blessure, pour que toutes les étapes suivantes et
    /// Terminer les voient comme les autres : Héros dévoré dans la Fosse, malade du Puits, chef vaincu en duel (« Une Poignée d'Or »).
    /// Revenir en arrière et annuler la cause annule la mort. Héros promus compris : ils peuvent être envoyés à la Fosse et au
    /// Puits.</summary>
    private void SyncPostInjuryDeaths()
    {
        if (WarriorRows.Count == 0) return;
        var devoured = Exploration.PitDevouredHero;
        var sick = Exploration.StatTestSickHero;
        var duelLoser = Mercenaries.DuelLoser;
        foreach (var row in Advances.AllOutcomeRows)
        {
            row.IsKilledByExploration = ReferenceEquals(row, devoured);
            row.IsSickenedByExploration = ReferenceEquals(row, sick);
            row.IsKilledInDuel = ReferenceEquals(row.Warrior, duelLoser);
        }
    }

    /// <summary>Une mort, ou un retour en arrière qui l'annule, relit tout ce qui dépend des guerriers encore là. Le Recrutement, abonné
    /// avant l'assistant, a déjà relu ses renforts.</summary>
    private void OnWarriorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WarriorOutcomeRow.IsDead)) return;
        NotifyRosterChanged();
        NotifyTreasuryChanged();
    }

    /// <summary>Même chose pour un Héros promu, que le Recrutement ne suit pas lui-même.</summary>
    private void OnPromotedHeroChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WarriorOutcomeRow.IsDead)) Recruitment.RefreshDepartures();
        OnWarriorChanged(sender, e);
    }

    private void NotifyRosterChanged()
    {
        OnPropertyChanged(nameof(DuelLeaderRow));
        Mercenaries.RefreshRoster();
        Exploration.RefreshRoster();
        Trading.RefreshReallocation();
        Recruitment.RefreshRoster();
    }

    /// <summary>Ligne du chef qui affronte « Une Poignée d'Or » : la carte du duel montre tout son profil.</summary>
    public WarriorOutcomeRow? DuelLeaderRow => Mercenaries.DuelLeader is { } leader ? _roster.RowOf(leader) : null;
}

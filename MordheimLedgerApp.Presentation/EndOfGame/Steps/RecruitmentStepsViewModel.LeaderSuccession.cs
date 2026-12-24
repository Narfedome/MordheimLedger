using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Étape « Nouveau chef » (livre p. 117 + errata), juste avant le recrutement, quand la bande n'a plus de chef : mort
/// ou renvoyé pendant cette partie, ou déjà absent. Tous les Héros sont listés, promus de la partie compris ; celui que désigne le livre
/// (Commandement, puis XP, puis D6, ou le successeur imposé du Codex) est pré-coché, un autre choix n'est jamais bloqué (message
/// ambre). Sans successeur possible : avertissement et « Archiver la bande », fait à Terminer. Règles :
/// <see cref="LeaderSuccessionRules"/>.</summary>
public sealed partial class RecruitmentStepsViewModel
{
    private SuccessionProposal? _leaderProposal;

    /// <summary>Le Héros touché par le joueur ; null tant qu'il laisse la proposition pré-cochée.</summary>
    private Warrior? _chosenLeader;

    public ObservableCollection<LeaderCandidateRow> LeaderCandidates { get; } = new();

    private IEnumerable<WarriorArchetype> LeaderTypes => _catalog.WarriorArchetypes.Where(a => a.IsLeader);

    private WarriorArchetype? DesignatedSuccessorType => _catalog.WarriorArchetypes.FirstOrDefault(a => a.IsDesignatedSuccessor);

    private WarriorArchetype? ArchetypeOf(Warrior warrior) =>
        _catalog.WarriorArchetypes.FirstOrDefault(a => a.Id == warrior.WarriorArchetypeId);

    /// <summary>Le chef de la bande, vivant et pas renvoyé.</summary>
    private Warrior? RemainingLeader => _roster.SurvivingLeader is { } leader && !IsDismissed(leader) ? leader : null;

    private bool IsDismissed(Warrior warrior) => _rows.Any(r => ReferenceEquals(r.Warrior, warrior) && r.IsFullyDismissed);

    /// <summary>La bande a un type Chef, mais plus de chef vivant après cette partie : l'étape s'affiche.</summary>
    public bool NeedsLeaderSuccession => LeaderSuccessionRules.NeedsSuccession(
        warbandHasLeaderType: LeaderTypes.Any(),
        hasSurvivingLeader: RemainingLeader is not null,
        leaderDiedThisGame: _roster.LeaderDeadThisGame is not null,
        rosterHadLeader: _roster.ActiveWarriors.Any(w => w.IsLeader && !IsDismissed(w)));

    /// <summary>Le Héros qui prendra la tête à Terminer ; null sans succession, ou tant que personne n'est choisi.</summary>
    public Warrior? NewLeader => NeedsLeaderSuccession ? SelectedLeaderCandidate?.Warrior : null;

    // --- Candidats ----------------------------------------------------------------------------------------------------

    /// <summary>Candidats et proposition, à chaque arrivée sur l'étape et à chaque décision : une mort ou une promotion a pu les
    /// changer. Les D6 restent tant que leur Héros est candidat ; le choix du joueur est ignoré quand le sien ne l'est plus, et la coche
    /// suit alors la proposition, comme sans choix.</summary>
    public void BuildLeaderCandidates()
    {
        var previousRolls = LeaderCandidates.Where(c => c.HasTieRoll).ToDictionary(c => c.Warrior, c => c.TieRoll);
        LeaderCandidates.Clear();

        // Commandement et XP de la fin de cette partie, progressions et Blessures comprises.
        var draft = Session.Draft(DraftStage.AfterSales);
        foreach (var warrior in _roster.ActiveWarriors.Where(LeaderSuccessionRules.IsEligible))
        {
            // Sans ligne : malade, absent de la bataille.
            if (_rows.FirstOrDefault(r => ReferenceEquals(r.Warrior, warrior)) is { } row && (row.IsDead || row.IsFullyDismissed)) continue;
            var projected = draft.Warriors.FirstOrDefault(w => w.WarriorId == warrior.Id) ?? WarriorDraft.From(warrior);
            if (projected.Status is WarriorStatus.Dead or WarriorStatus.Retired) continue;
            LeaderCandidates.Add(new LeaderCandidateRow(warrior, _roster.RoleNameOf(warrior), isPromotedThisGame: false,
                ArchetypeOf(warrior)?.IsDesignatedSuccessor == true, Loc)
            {
                Leadership = projected.Profile.Leadership,
                Experience = projected.Experience,
            });
        }
        foreach (var promoted in _roster.PromotedHeroRows.Where(r => !r.IsDead))
        {
            var hero = promoted.Warrior;
            var projected = draft.Warriors.FirstOrDefault(w => w.WarriorId == _roster.PromotedDraftIdOf(promoted)) ?? WarriorDraft.From(hero);
            LeaderCandidates.Add(new LeaderCandidateRow(hero, promoted.ArchetypeName, isPromotedThisGame: true, isDesignatedSuccessor: false, Loc)
            {
                Leadership = projected.Profile.Leadership,
                Experience = projected.Experience,
            });
        }

        foreach (var candidate in LeaderCandidates)
            if (previousRolls.TryGetValue(candidate.Warrior, out var roll)) candidate.TieRoll = roll;

        RefreshLeaderProposal();
    }

    private void RefreshLeaderProposal()
    {
        // Rangs plutôt qu'Ids : un promu n'a pas encore d'Id en base.
        _leaderProposal = LeaderSuccessionRules.Propose(
            LeaderCandidates.Select((c, i) => new SuccessionCandidate(i, c.Leadership, c.Experience, c.IsDesignatedSuccessor)).ToList(),
            requiresDesignatedSuccessor: DesignatedSuccessorType is not null);

        var tieRolls = Enumerable.Range(0, LeaderCandidates.Count)
            .ToDictionary(i => i, i => int.TryParse(LeaderCandidates[i].TieRoll, out var roll) ? roll : (int?)null);
        var proposed = LeaderSuccessionRules.ProposedAfterTieRolls(_leaderProposal, tieRolls) is { } index ? LeaderCandidates[index] : null;
        foreach (var candidate in LeaderCandidates) candidate.IsProposed = ReferenceEquals(candidate, proposed);

        SelectLeader(LeaderCandidates.FirstOrDefault(c => ReferenceEquals(c.Warrior, _chosenLeader)) ?? proposed);
    }

    private void SelectLeader(LeaderCandidateRow? selected)
    {
        foreach (var candidate in LeaderCandidates) candidate.IsSelected = ReferenceEquals(candidate, selected);

        OnPropertyChanged(nameof(LeaderSuccessionIntro));
        OnPropertyChanged(nameof(ShowLeaderTie));
        OnPropertyChanged(nameof(LeaderTieText));
        OnPropertyChanged(nameof(LeaderOffProposalText));
        OnPropertyChanged(nameof(HasLeaderOffProposal));
        OnPropertyChanged(nameof(LeaderCollapseText));
        OnPropertyChanged(nameof(HasLeaderCollapse));
        OnPropertyChanged(nameof(LeaderGainsText));
        OnPropertyChanged(nameof(HasSelectedLeader));
        OnPropertyChanged(nameof(LeaderNoHireNote));
        RefreshLeaderRecruitment();
    }

    private LeaderCandidateRow? SelectedLeaderCandidate => LeaderCandidates.FirstOrDefault(c => c.IsSelected);

    public bool HasSelectedLeader => SelectedLeaderCandidate is not null;

    [RelayCommand]
    private void SelectLeaderCandidate(LeaderCandidateRow candidate)
    {
        _chosenLeader = candidate.Warrior;
        SelectLeader(candidate);
    }

    public string LeaderSuccessionIntro
    {
        get
        {
            var opening = _roster.LeaderDeadThisGame is { } dead
                ? string.Format(Loc["LeaderSuccessionDeadFormat"], dead.Name, ArchetypeOf(dead)?.Name ?? string.Empty)
                : Loc["LeaderSuccessionNoLeader"];
            // Sans candidat, la carte ambre explique la suite.
            if (LeaderCandidates.Count == 0) return opening;
            var rule = _leaderProposal?.Kind == SuccessionKind.DesignatedSuccessor ? "LeaderSuccessionDesignatedRule" : "LeaderSuccessionBookRule";
            return $"{opening} {Loc[rule]}";
        }
    }

    // --- Égalité ------------------------------------------------------------------------------------------------------

    public bool ShowLeaderTie => _leaderProposal?.Kind == SuccessionKind.Tie;

    public string LeaderTieText => _leaderProposal is { Kind: SuccessionKind.Tie } proposal
        ? string.Format(Loc["LeaderSuccessionTieFormat"], string.Join(", ", proposal.TiedWarriorIds.Select(i => LeaderCandidates[i].Name)))
        : string.Empty;

    /// <summary>Un D6 par Héros à égalité, relancés jusqu'à les départager ; le joueur s'en remet aux dés, un choix précédent tombe.</summary>
    [RelayCommand]
    private void RollLeaderTie()
    {
        if (_leaderProposal is not { Kind: SuccessionKind.Tie } proposal) return;

        Dictionary<int, int> rolls;
        do rolls = proposal.TiedWarriorIds.ToDictionary(i => i, _ => Random.Shared.Next(1, 7));
        while (LeaderSuccessionRules.ResolveTie(rolls) is null);
        foreach (var (index, roll) in rolls) LeaderCandidates[index].TieRoll = roll.ToString();
        _chosenLeader = null;
        RefreshLeaderProposal();
    }

    // --- Messages -----------------------------------------------------------------------------------------------------

    /// <summary>Ambre : le joueur a choisi un autre Héros que celui du livre.</summary>
    public string LeaderOffProposalText
    {
        get
        {
            if (SelectedLeaderCandidate is not { IsProposed: false } chosen || LeaderCandidates.FirstOrDefault(c => c.IsProposed) is not { } proposed)
                return string.Empty;
            return proposed.IsDesignatedSuccessor
                ? string.Format(Loc["LeaderSuccessionOffDesignatedFormat"], proposed.Name, chosen.Name)
                : string.Format(Loc["LeaderSuccessionOffProposalFormat"], proposed.Name, proposed.Leadership, proposed.Experience, chosen.Name);
        }
    }

    public bool HasLeaderOffProposal => LeaderOffProposalText.Length > 0;

    /// <summary>Ambre : aucun successeur possible, la bande s'effondre.</summary>
    public string LeaderCollapseText => _leaderProposal?.Kind switch
    {
        SuccessionKind.NoDesignatedSuccessor => string.Format(Loc["LeaderSuccessionCollapseFormat"], DesignatedSuccessorType?.Name),
        SuccessionKind.NoCandidate => Loc["LeaderSuccessionNoCandidate"],
        _ => string.Empty,
    };

    public bool HasLeaderCollapse => LeaderCollapseText.Length > 0;

    /// <summary>Ce que le chef gagne : la règle Chef, et la magie de la bande si son type le prévoit.</summary>
    public string LeaderGainsText
    {
        get
        {
            if (SelectedLeaderCandidate is not { } chosen) return string.Empty;
            return LearnsMagic(chosen.Warrior)
                ? string.Format(Loc["LeaderSuccessionGainsMagicFormat"], chosen.Name,
                    string.Join(", ", WarbandArchetype.MagicSchools.Select(s => s.Name).Prepend(Loc["LeaderRuleName"])))
                : string.Format(Loc["LeaderSuccessionGainsFormat"], chosen.Name, Loc["LeaderRuleName"]);
        }
    }

    public string LeaderNoHireNote => LeaderTypes.FirstOrDefault() is { } leaderType
        ? string.Format(Loc[leaderType.CanBeRehiredAfterDeath ? "LeaderSuccessionRehireNoteFormat" : "LeaderSuccessionNoHireNoteFormat"], leaderType.Name)
        : string.Empty;

    private bool LearnsMagic(Warrior successor) => LeaderSuccessionRules.SuccessorLearnsMagic(WarbandArchetype.SuccessorLearnsMagic,
        WarbandArchetype.MagicSchools.Count > 0, ArchetypeOf(successor)?.IsSpellcaster == true, successor.CastsAsSuccessor);

    // --- Archivage ----------------------------------------------------------------------------------------------------

    /// <summary>Choix du joueur, annulable.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ArchiveWarbandButtonText), nameof(ArchiveWarbandNote))]
    private bool archiveWarbandAtFinish;

    /// <summary>La bande sera archivée à Terminer ; choix ignoré si un chef ou un successeur est revenu.</summary>
    public bool ArchivesWarband => ArchiveWarbandAtFinish && NeedsLeaderSuccession && HasLeaderCollapse;

    public string ArchiveWarbandButtonText => Loc[ArchiveWarbandAtFinish ? "LeaderSuccessionKeepWarband" : "BtnArchiveWarband"];

    public string ArchiveWarbandNote => ArchiveWarbandAtFinish ? Loc["LeaderSuccessionArchiveNote"] : string.Empty;

    [RelayCommand]
    private void ToggleArchiveWarband() => ArchiveWarbandAtFinish = !ArchiveWarbandAtFinish;

    // --- Recrutement d'un chef (étape des Héros) ----------------------------------------------------------------------

    /// <summary>Ambre : le livre interdit de recruter un chef, sauf un type « Rachetable après sa mort » dès la partie qui suit sa
    /// mort.</summary>
    public string LeaderRecruitmentNoticeText
    {
        get
        {
            if (RecruitedHeroRows.FirstOrDefault(r => r.Archetype.IsLeader)?.Archetype is not { } leaderType) return string.Empty;
            return LeaderSuccessionRules.RecruitmentNotice(archetypeIsLeader: true, leaderType.CanBeRehiredAfterDeath, _roster.LeaderDeadThisGame is not null) switch
            {
                LeaderRecruitmentNotice.NewLeaderNotAllowed => string.Format(Loc["RecruitLeaderNotAllowedFormat"], leaderType.Name),
                LeaderRecruitmentNotice.RehireOnlyAfterNextGame => string.Format(Loc["RecruitLeaderRehireNextGameFormat"], leaderType.Name),
                _ => string.Empty,
            };
        }
    }

    public bool HasLeaderRecruitmentNotice => LeaderRecruitmentNoticeText.Length > 0;

    /// <summary>Info : le chef recruté prend la tête à celui qui la tient, chef d'avant la partie ou successeur choisi, comme à
    /// Terminer (<see cref="LeaderSuccessionRules.RehiredLeaderToKeep"/>), et même si le livre déconseille ce recrutement.</summary>
    public string LeaderRehireInfoText
    {
        get
        {
            var rehired = RecruitedHeroRows.LastOrDefault(r => r.Archetype.IsLeader);
            if (rehired is null || (RemainingLeader ?? NewLeader) is not { } acting) return string.Empty;
            return string.Format(Loc["RecruitLeaderReplacesActingFormat"], rehired.Archetype.Name, acting.Name);
        }
    }

    public bool HasLeaderRehireInfo => LeaderRehireInfoText.Length > 0;

    private void RefreshLeaderRecruitment()
    {
        OnPropertyChanged(nameof(LeaderRecruitmentNoticeText));
        OnPropertyChanged(nameof(HasLeaderRecruitmentNotice));
        OnPropertyChanged(nameof(LeaderRehireInfoText));
        OnPropertyChanged(nameof(HasLeaderRehireInfo));
    }
}

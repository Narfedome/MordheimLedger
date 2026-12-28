using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Groupe Progression de la Fin de partie : Expérience (StepKind.Experience, XP pré-remplie) et une carte
/// Progression par guerrier qui franchit un palier (StepKind.Advance), une seconde après l'Exploration pour les paliers
/// atteints grâce à son XP ; promotions d'Hommes de main (partial Promotion).
///
/// Contribue au stade AfterExperience les progressions de la bataille et les promus (un promu quitte son groupe), au stade
/// AfterExploration celles de l'XP d'Exploration. Écrit à Terminer la partie progression de WarriorOutcomes
/// (<see cref="ApplyProgressionAsync"/>, appelée par le groupe Blessures).</summary>
public sealed partial class AdvanceStepsViewModel : StepsViewModel
{
    private Warband? _warband;
    private IReadOnlyList<WarriorOutcomeRow> _rows = [];
    private AdvanceCatalog _catalog = AdvanceCatalog.Empty;
    private IAdvanceRoster? _roster;
    private readonly IDraftContributor _afterExperience;
    private readonly IDraftContributor _afterExploration;
    private readonly IDraftContributor _final;
    private readonly AdvanceWriter _writer;

    public AdvanceStepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs, IAdvancementService advancement,
        IWarbandService warbands)
        : base(session, loc, dialogs)
    {
        _writer = new AdvanceWriter(advancement, warbands, loc);
        _afterExperience = new DelegateDraftContributor(DraftStage.AfterExperience, draft => ContributeAdvances(draft, r => r.AdvanceRolls));
        _afterExploration = new DelegateDraftContributor(DraftStage.AfterExploration, ContributeExplorationAdvances);
        _final = new DelegateDraftContributor(DraftStage.Final, ContributePromotedHeroLosses);
    }

    public void Load(Warband warband, IReadOnlyList<WarriorOutcomeRow> rows, AdvanceCatalog catalog, IAdvanceRoster roster)
    {
        _warband = warband;
        _rows = rows;
        _catalog = catalog;
        _roster = roster;
    }

    private Warband Warband => _warband ?? throw new InvalidOperationException("AdvanceStepsViewModel.Load n'a pas été appelé.");

    /// <summary>Guerriers engagés dans cette bataille, une ligne chacun (étape Expérience).</summary>
    public IReadOnlyList<WarriorOutcomeRow> WarriorRows => _rows;

    // --- Expérience (StepKind.Experience) ----------------------------------------------------------------------------
    // XP pré-remplie (1.6) : l'appli propose la part de l'XP qu'elle connaît (survie, chef vainqueur, outsider, ennemis comptés pendant la partie -
    // Core.Rules.ExperiencePrefill) et dit d'où elle vient dans une ligne d'astuce ; le total reste une saisie libre, le
    // bonus du scénario est ajouté par les joueurs. L'outsider n'est pré-rempli que si
    // les valeurs adverses ont été saisies au début de partie (Warband.OpponentRatings).

    private IReadOnlyList<int> OpponentRatings => _warband?.OpponentRatings ?? (IReadOnlyList<int>)Array.Empty<int>();

    private int UnderdogBonus => UnderdogExperience.BonusFor(_catalog.RatingBeforeGame, OpponentRatings.ToList());

    /// <summary>Ligne sous l'intro de l'étape Expérience : outsider calculé, ou rappel qu'il n'a pas pu l'être.</summary>
    public string ExperienceUnderdogHint
    {
        get
        {
            if (OpponentRatings.Count == 0) return Loc["EndOfGameExperienceNoOpponentRating"];
            return UnderdogExperience.GapFor(_catalog.RatingBeforeGame, OpponentRatings.ToList()) is { } gap && UnderdogBonus > 0
                ? string.Format(Loc["EndOfGameExperienceUnderdogFormat"], gap, UnderdogBonus)
                : Loc["EndOfGameExperienceNotUnderdog"];
        }
    }

    /// <summary>Pose le pré-remplissage de chaque guerrier de l'étape Expérience. Appelé à chaque arrivée sur l'étape :
    /// un champ que le joueur a modifié n'est jamais écrasé (voir WarriorOutcomeRow.AppliedExperiencePrefillText), un champ laissé
    /// vide est proposé de nouveau.</summary>
    public void ApplyExperiencePrefill() =>
        ApplyExperiencePrefill(row => ExperiencePrefill.IsUntouched(row.ExperienceGainedText, row.AppliedExperiencePrefillText));

    /// <summary>Le même, pendant que l'étape est ouverte (résultat reçu en partie connectée) : un champ vide est peut-être celui que le
    /// joueur vient d'effacer pour y taper autre chose, seul un champ qui vaut encore la proposition la suit.</summary>
    public void RefreshExperiencePrefill() =>
        ApplyExperiencePrefill(row => row.ExperienceGainedText == (row.AppliedExperiencePrefillText ?? string.Empty));

    private void ApplyExperiencePrefill(Func<WarriorOutcomeRow, bool> isUntouched)
    {
        var underdog = UnderdogBonus;
        foreach (var row in _rows.Where(r => r.ShowsInExperienceStep))
        {
            var prefill = ExperiencePrefill.For(row.GainsExperience, survived: !row.IsDeadFromInjuries,
                wasLeaderDuringBattle: row.Warrior.IsLeader, victory: _roster?.IsVictory == true, underdogBonus: underdog,
                enemiesOutOfAction: EnemiesOutOfActionRules.CountFor(_warband?.GameInProgress == true, row.Warrior));

            var parts = new List<string>();
            if (prefill.Survival > 0) parts.Add(string.Format(Loc["EndOfGameXpPartSurvival"], prefill.Survival));
            if (prefill.WinningLeader > 0) parts.Add(string.Format(Loc["EndOfGameXpPartWinningLeader"], prefill.WinningLeader));
            if (prefill.Underdog > 0) parts.Add(string.Format(Loc["EndOfGameXpPartUnderdog"], prefill.Underdog));
            if (prefill.EnemiesOutOfAction > 0) parts.Add(string.Format(Loc["EndOfGameXpPartEnemies"], prefill.EnemiesOutOfAction));
            row.ExperiencePrefillTip = parts.Count == 0 ? string.Empty
                : string.Format(Loc["EndOfGameXpPrefillTipFormat"], string.Join(", ", parts));

            var text = prefill.Total > 0 ? prefill.Total.ToString() : string.Empty;
            if (!isUntouched(row)) continue;
            // La proposition d'abord : écrire le champ prévient la session, qui relit aussitôt cette ligne.
            row.AppliedExperiencePrefillText = text;
            row.ExperienceGainedText = text;
        }
        OnPropertyChanged(nameof(ExperienceUnderdogHint));
    }

    /// <summary>Steppeur de l'étape Expérience (2026-09-25) : ExperienceGainedText reste la source (vide = 0), seule la
    /// façon de la modifier change.</summary>
    [RelayCommand]
    private void IncrementExperienceGained(WarriorOutcomeRow row) => row.ExperienceGainedText = (row.ExperienceGained + 1).ToString();

    [RelayCommand]
    private void DecrementExperienceGained(WarriorOutcomeRow row)
    {
        if (row.ExperienceGained > 0) row.ExperienceGainedText = (row.ExperienceGained - 1).ToString();
    }

    // --- Progression (StepKind.Advance) ------------------------------------------------------------------------------

    /// <summary>Suivant sur une carte Progression : chaque jet de <paramref name="rolls"/> (AdvanceRolls ou
    /// ExplorationAdvanceRolls, le même guerrier pouvant passer deux fois par l'étape) est complet ; sinon son RollError
    /// dit précisément ce qui manque (AdvanceRollEntry.MissingRequirementMessage).</summary>
    public bool CanGoNextOnAdvance(IEnumerable<AdvanceRollEntry> rolls)
    {
        var valid = true;
        foreach (var advance in rolls)
            valid &= Require(advance.MissingRequirementMessage is not null, () => advance.RollError = advance.MissingRequirementMessage);
        return valid;
    }

    // Un jet 2D6 par palier franchi (WarriorOutcomeRow.SyncAdvanceRolls), purement descriptif : aucune caractéristique
    // n'est modifiée avant Terminer (sous-jets 1D6 des résultats 6/8/9 et choix CC/CT du 7 résolus par le joueur).
    [RelayCommand]
    private void AutoRollAdvance(AdvanceRollEntry entry)
    {
        var roll = entry.IsHero ? HeroAdvanceTable.RollDice() : HenchmanAdvanceTable.RollDice();
        entry.ManualRoll = roll.ToString();
    }

    /// <summary>Sous-jet 1D6 des résultats Héros 6/8/9 (seule la table Héros en a).</summary>
    [RelayCommand]
    private void AutoRollSubRoll(AdvanceRollEntry entry) => entry.ManualSubRoll = HeroAdvanceTable.RollSubDie().ToString();

    /// <summary>Résultat « Compétence » : une seule compétence (un jet n'en donne jamais plus), dans les listes du guerrier
    /// élargies par ce qu'il porte (SkillEligibility), plus les compétences précises ouvertes par un objet. Jamais deux
    /// fois la même : ni une déjà acquise, ni une déjà choisie sur un autre jet du même guerrier dans cette Fin de
    /// partie.</summary>
    [RelayCommand]
    private async Task PickAdvanceSkill(AdvanceRollEntry entry)
    {
        var (_, warrior, isSpellcaster) = FindAdvanceOwner(entry);
        var extraSkillIds = SkillEligibility.EffectiveExtraSkillOfficialIds(warrior)
            .Select(officialId => _catalog.SkillIdsByOfficialId.GetValueOrDefault(officialId))
            .Where(id => id != 0)
            .ToList();
        var excludedSkillIds = warrior.Skills.Select(s => s.Item.Id)
            .Concat(AllAdvanceEntries().Where(e => e != entry && FindAdvanceOwner(e).Warrior == warrior)
                .SelectMany(e => e.SelectedSkills.Select(s => s.Id)))
            .ToHashSet();
        var skills = await Dialogs.PickSkillAsync(Warband.WarbandArchetypeId, warrior.WarriorArchetypeId,
            SkillEligibility.EffectiveAllowedCategories(warrior), extraSkillIds, singleSelect: true,
            forWarrior: warrior, forWarriorIsSpellcaster: isSpellcaster, excludedSkillIds: excludedSkillIds);
        if (skills.Count == 0) return;

        entry.SelectedSpell = null;
        foreach (var skill in skills)
            entry.SelectedSkills.Add(skill);
    }

    /// <summary>Alternative à la compétence pour un Héros sorcier (AdvanceRollEntry.ShowSpellOption) : un sort tiré au 1D6
    /// dans les écoles du guerrier, jamais au choix. Un sort déjà connu est accepté : sa difficulté baissera de 1.</summary>
    [RelayCommand]
    private async Task PickAdvanceSpell(AdvanceRollEntry entry)
    {
        var (row, _, _) = FindAdvanceOwner(entry);
        var knownSpellIds = row.Warrior.Spells.Select(s => s.Item.Id).ToList();
        var rolled = await Dialogs.RollSpellAsync(row.MagicSchools, knownSpellIds, allowDuplicate: true);
        if (rolled is null) return;

        entry.SelectedSkills.Clear();
        entry.SelectedSpell = rolled;
    }

    /// <summary>Nouveau chef (1.6) : sort/prière au choix au lieu de lancer les dés, dans les écoles de la bande - le
    /// sélecteur du Codex (une liste), pas le tirage.</summary>
    [RelayCommand]
    private async Task PickSuccessorSpell(AdvanceRollEntry entry)
    {
        var (row, _, _) = FindAdvanceOwner(entry);
        var picked = await Dialogs.PickSpellsAsync(row.MagicSchools.Select(s => s.Id).ToList());
        if (picked.FirstOrDefault() is not { } spell) return;
        entry.ChooseSuccessorSpell(spell);
    }

    [RelayCommand]
    private void ClearSuccessorSpell(AdvanceRollEntry entry) => entry.ClearSuccessorSpell();

    /// <summary>Croix d'une puce de compétence : la puce ne transmet que la compétence, retirée de toutes les entrées
    /// (jets imbriqués d'une Promotion compris). Chaque compétence choisie est une instance propre au sélecteur : seule
    /// l'entrée qui la détient est touchée.</summary>
    [RelayCommand]
    private void RemoveAdvanceSkill(Skill skill)
    {
        foreach (var entry in AllAdvanceEntries())
            entry.SelectedSkills.Remove(skill);
    }

    [RelayCommand]
    private void RemoveAdvanceSpell(Spell spell)
    {
        foreach (var entry in AllAdvanceEntries().Where(e => e.SelectedSpell == spell))
            entry.SelectedSpell = null;
    }

    /// <summary>Guerrier à qui appartient un jet de Progression, jets imbriqués d'une Promotion compris : le jet Héros
    /// imbriqué appartient au Héros promu (PromotedWarriorPreview, avec ses deux listes de compétences), pas au groupe de la
    /// ligne (bug du 2026-11-11, Goule promue : l'appli plantait sur le choix de compétence du promu).</summary>
    private (WarriorOutcomeRow Row, Warrior Warrior, bool IsSpellcaster) FindAdvanceOwner(AdvanceRollEntry entry)
    {
        foreach (var row in AllOutcomeRows)
        {
            foreach (var top in row.AdvanceRolls.Concat(row.ExplorationAdvanceRolls))
            {
                if (top == entry || top.NestedHenchmanRoll == entry) return (row, row.Warrior, row.IsSpellcaster);
                // Pas de magie pour un Homme de main promu (voir AdvanceRollEntry.TryBuildPromotionNestedRolls).
                if (top.NestedHeroRoll == entry && top.PromotedWarriorPreview is { } promoted) return (row, promoted, false);
            }
        }
        throw new InvalidOperationException("Jet de Progression sans guerrier propriétaire.");
    }

    /// <summary>Tous les jets de Progression de la Fin de partie, jets imbriqués d'une Promotion compris.</summary>
    private IEnumerable<AdvanceRollEntry> AllAdvanceEntries()
    {
        foreach (var row in AllOutcomeRows)
        {
            foreach (var entry in row.AdvanceRolls.Concat(row.ExplorationAdvanceRolls))
            {
                yield return entry;
                if (entry.NestedHeroRoll is { } heroRoll) yield return heroRoll;
                if (entry.NestedHenchmanRoll is { } henchmanRoll) yield return henchmanRoll;
            }
        }
    }

    // --- Brouillon --------------------------------------------------------------------------------------------------

    /// <summary>Progressions de la bataille au stade AfterExperience, celles de l'Exploration au stade AfterExploration, un
    /// promu perdu à l'Exploration au stade Final, comme les autres guerriers. À
    /// enregistrer après les lignes des guerriers : un promu part de l'XP de son groupe après la bataille.</summary>
    public override IEnumerable<IDraftContributor> Contributors => [_afterExperience, _afterExploration, _final];

    /// <summary>Comme l'écriture (AdvanceWriter) : un guerrier mort ne progresse pas, un jet sans résultat est ignoré, une
    /// promotion constituée ajoute le promu et retire une figure de son groupe, qui fait le jet du reste du groupe.</summary>
    private void ContributeAdvances(WarbandDraft draft, Func<WarriorOutcomeRow, IEnumerable<AdvanceRollEntry>> advancesOf)
    {
        foreach (var row in _rows.Where(r => !r.IsDead))
        {
            foreach (var advance in advancesOf(row).Where(a => a.IsResolved))
            {
                if (advance.IsConstitutedPromotion)
                {
                    AddPromoted(draft, row, advance, advance.PromotedWarriorPreview, advance.NestedHeroRoll);
                    continue;
                }
                draft.UpdateWarrior(row.Warrior.Id, w => AdvanceDraftProjection.Apply(w, advance));
            }
        }
    }

    /// <summary>Comme AdvancementService.PromoteHenchmanAsync : le promu part de l'XP du groupe après la bataille, d'une
    /// copie de l'équipement que le groupe a encore (sans les objets consommés pendant la partie) et de son
    /// profil, sans compétence ni blessure, puis fait son
    /// jet ; le groupe perd une figure.</summary>
    private void AddPromoted(WarbandDraft draft, WarriorOutcomeRow group, AdvanceRollEntry advance, Warrior promoted, AdvanceRollEntry heroRoll)
    {
        if (Session.Opening.Warriors.FirstOrDefault(w => w.WarriorId == group.Warrior.Id) is not { } opening) return;
        var equipment = draft.Warriors.FirstOrDefault(w => w.WarriorId == group.Warrior.Id)?.Equipment ?? opening.Equipment;
        var hero = new WarriorDraft(PromotedDraftId(advance), promoted.Status, opening.Experience + group.ExperienceGained, 1, [], [], [],
            equipment, CharacteristicProfile.Of(promoted))
        {
            CreationKey = (promoted.WarriorArchetypeId, promoted.Name),
            IsWarbandHero = PromotionRules.IsWarbandHero(promoted),
            RatingTraits = WarriorRatingTraits.Of(promoted),
        };
        draft.Warriors.Add(AdvanceDraftProjection.Apply(hero, heroRoll));
        draft.UpdateWarrior(group.Warrior.Id, w =>
        {
            var remainder = w with { HeadCount = w.HeadCount - 1 };
            return advance.NestedHenchmanRoll is { } remainderRoll ? AdvanceDraftProjection.Apply(remainder, remainderRoll) : remainder;
        });
    }

    /// <summary>Le promu n'existe pas encore en base : id provisoire négatif, d'après l'ordre des promotions.</summary>
    private int PromotedDraftId(AdvanceRollEntry promotion) => -_catalog.Promotion.RankOf(promotion);

    /// <summary>Progressions gagnées par l'XP d'Exploration ; pour un promu, l'XP que l'Exploration lui donne et les paliers
    /// qu'elle lui fait franchir (écrits avec sa promotion).</summary>
    private void ContributeExplorationAdvances(WarbandDraft draft)
    {
        ContributeAdvances(draft, r => r.ExplorationAdvanceRolls);
        foreach (var (entry, hero) in PromotedHeroes)
        {
            if (PromotedHeroRowFor(entry, hero) is not { } promotedRow) continue;
            draft.UpdateWarrior(PromotedDraftId(entry), w =>
            {
                w = w with { Experience = w.Experience + promotedRow.DistributedExplorationExperience };
                if (!promotedRow.HasExplorationMilestone) return w;
                foreach (var advance in promotedRow.ExplorationAdvanceRolls.Where(a => a.IsResolved))
                    w = AdvanceDraftProjection.Apply(w, advance);
                return w;
            });
        }
    }

    /// <summary>Promu dévoré par la Fosse ou malade du Puits, comme PostBattleSequenceService.ApplySicknessAsync : il n'a pas d'Id en
    /// base, les contributions des guerriers engagés ne l'atteignent pas. Son XP reste, écrite avec sa promotion.</summary>
    private void ContributePromotedHeroLosses(WarbandDraft draft)
    {
        foreach (var (entry, hero) in PromotedHeroes)
        {
            if (PromotedHeroRowFor(entry, hero) is not { } row) continue;
            if (row.IsKilledByExploration)
                draft.UpdateWarrior(PromotedDraftId(entry), w => w with { Status = WarriorStatus.Dead });
            else if (row.IsSickenedByExploration)
                draft.UpdateWarrior(PromotedDraftId(entry), w => w with { Status = WarriorStatus.Sick });
        }
    }

    // --- Enregistrement -----------------------------------------------------------------------------------------------

    /// <summary>Aucune étape à lui : sa part de WarriorOutcomes passe par <see cref="ApplyProgressionAsync"/>.</summary>
    public override IEnumerable<SaveStep> SaveSteps => [];

    /// <summary>Partie progression de l'écriture d'un guerrier (WarriorOutcomes), appelée par le groupe Blessures juste
    /// avant ses Blessures. Renvoie vrai si le guerrier a changé.</summary>
    public Task<bool> ApplyProgressionAsync(WarriorOutcomeRow row, SaveContext context) => _writer.ApplyAsync(row, context, PromotedHeroRowFor);
}

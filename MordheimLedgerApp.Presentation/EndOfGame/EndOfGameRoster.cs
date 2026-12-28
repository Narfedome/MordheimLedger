using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Les guerriers de la Fin de partie, et qui est encore dans la bande : chaque groupe d'étapes les lit ici, par
/// l'interface qui dit ce dont il a besoin. Rien n'y est copié, sauf les Indisponibles d'avant la partie (<see cref="PreviouslySick"/>) :
/// une mort se lit sur la ligne du guerrier et un promu dans son groupe, donc un jet changé en revenant en arrière se voit partout.</summary>
public sealed class EndOfGameRoster(ILocalizer loc, EndOfGameSession session, EndOfGameGroups groups)
    : IResultRoster, IInjuryRoster, IAdvanceRoster, IExplorationRoster, ITradingRoster, IMercenaryRoster, IRecruitmentRoster
{
    private IReadOnlyList<RosterWarrior> _warriors = [];
    private IReadOnlyList<WarriorArchetype> _warriorArchetypes = [];
    private string? _warbandOfficialId;

    /// <summary>Une fois, à l'ouverture, avant le chargement des groupes : morts et partis écartés, chef d'abord, puis Héros
    /// (Francs-Tireurs et Dramatis Personae compris), puis groupes d'Hommes de main, chacun dans l'ordre de la base.</summary>
    public void Load(EndOfGameData data)
    {
        _warriors = data.Warriors.Where(w => w.Warrior.Status is not (WarriorStatus.Dead or WarriorStatus.Retired))
            .OrderBy(w => w.Warrior.IsLeader ? 0 : w.Warrior.IsHero ? 1 : 2)
            .ToList();
        _warriorArchetypes = data.Recruitment.WarriorArchetypes;
        _warbandOfficialId = data.Exploration.WarbandArchetypeOfficialId is { Length: > 0 } officialId ? officialId : null;

        PreviouslySick = ActiveWarriors.Where(w => w.Status == WarriorStatus.Sick).ToList();
        var engaged = _warriors.Where(w => w.Warrior.Status == WarriorStatus.Active).ToList();
        Promotion = new PromotionContext(() => session.Draft(DraftStage.AfterInjuries).Warriors.Count(w => w.CountsTowardHeroLimit),
            _warriorArchetypes.Where(a => a.IsHero).SelectMany(a => a.AllowedSkillCategories));
        session.PropertyChanged += (_, _) => Promotion.RefreshHeroPlaces();
        WarriorRows = engaged.Select(w => new WarriorOutcomeRow(loc, w.Warrior, w.RoleName, w.Warrior.GainsExperience, w.MagicSchools, Promotion,
            data.Injuries.Injuries, data.PitFighterProfile, data.PitFighterEquipment, w.SpecialRules)).ToList();
    }

    /// <summary>Une ligne par guerrier engagé dans cette bataille : un Indisponible n'en a pas.</summary>
    public IReadOnlyList<WarriorOutcomeRow> WarriorRows { get; private set; } = [];

    /// <summary>Partagé par toutes les promotions de la partie. Le plafond part des Héros de la bande après les Blessures,
    /// Indisponibles compris, sans Francs-Tireurs ni Dramatis Personae (<see cref="PromotionRules"/>).</summary>
    public PromotionContext Promotion { get; private set; } = new(() => 0, []);

    /// <summary>Valeur de la bande avant la partie, comme sur sa fiche : l'outsider se mesure à elle.</summary>
    public int RatingBeforeGame => WarbandRatingRules.Total(ActiveWarriors);

    public IReadOnlyList<Warrior> ActiveWarriors => _warriors.Select(w => w.Warrior).ToList();

    public IReadOnlyList<Warrior> EngagedWarriors => WarriorRows.Select(r => r.Warrior).ToList();

    /// <summary>Null pour un guerrier qui n'a pas joué la bataille.</summary>
    public WarriorOutcomeRow? RowOf(Warrior warrior) => WarriorRows.FirstOrDefault(r => ReferenceEquals(r.Warrior, warrior));

    public string RoleNameOf(Warrior warrior) => _warriors.First(w => ReferenceEquals(w.Warrior, warrior)).RoleName;

    // --- Hors de combat, morts --------------------------------------------------------------------------------------------

    public bool IsOutOfAction(Warrior warrior) => RowOf(warrior)?.IsOutOfAction == true;

    public bool IsDead(Warrior warrior) => RowOf(warrior)?.IsDead == true;

    public bool IsDeadBeforeDuel(Warrior warrior) => RowOf(warrior)?.IsDeadBeforeDuel == true;

    public Warrior? SurvivingLeader => ActiveWarriors.FirstOrDefault(w => w.IsLeader && !IsDead(w));

    public Warrior? LeaderDeadThisGame => ActiveWarriors.FirstOrDefault(w => w.IsLeader && IsDead(w));

    /// <summary>Sans les groupes anéantis dans la bataille : une recrue gratuite en forme un nouveau plutôt que d'hériter de l'XP et de
    /// l'équipement d'un groupe disparu.</summary>
    public IEnumerable<Warrior> Henchmen =>
        ActiveWarriors.Where(w => !w.IsHero && !w.IsHiredSword && !w.IsDramatisPersona && !IsDead(w));

    /// <summary>Figés à l'ouverture : à l'enregistrement, un blessé de cette partie est déjà Indisponible et ne doit pas la décompter.</summary>
    public IReadOnlyList<Warrior> PreviouslySick { get; private set; } = [];

    public IReadOnlyList<TradingWarrior> LivingWarriors => _warriors
        .Where(w => w.Warrior.Status != WarriorStatus.Dead && !IsDead(w.Warrior))
        .Select(w => new TradingWarrior(w.Warrior, w.RoleName, w.MagicSchools)).ToList();

    public EffectSubject SubjectFor(WarriorOutcomeRow row) => new(row.Warrior, row.IsSpellcaster, row.IsOutOfAction, row.IsDead, _warbandOfficialId,
        _warriorArchetypes.FirstOrDefault(a => a.Id == row.Warrior.WarriorArchetypeId)?.OfficialId);

    // --- Décisions d'un groupe lues par un autre ----------------------------------------------------------------------------

    public bool IsVictory => groups.Result.IsVictory;

    public int PromotionCount => groups.Advances.PromotionCount;

    public bool HasPromotedHeroes => groups.Advances.PromotedHeroes
        .Any(p => groups.Advances.PromotedHeroRowFor(p.Entry, p.Hero) is not { IsDead: true });

    public IEnumerable<WarriorOutcomeRow> PromotedHeroRows => groups.Advances.PromotedHeroRows;

    public int PromotedDraftIdOf(WarriorOutcomeRow promotedRow) => groups.Advances.PromotedDraftIdOf(promotedRow);

    public Warrior? WellSickHero => groups.Exploration.StatTestSickHero?.Warrior;

    public Warrior? DevouredHero => groups.Exploration.PitDevouredHero?.Warrior;

    public int JoinedHeadCount => groups.Exploration.ExplorationJoinedHeadCount + groups.Injuries.CaptiveZombieCount;

    public int JoinedCountFor(int warriorArchetypeId) => groups.Exploration.ExplorationJoinedCountForArchetype(warriorArchetypeId)
        + (groups.Injuries.CaptiveZombieArchetypeId == warriorArchetypeId ? groups.Injuries.CaptiveZombieCount : 0);

    public IReadOnlyList<HiredSword> EligibleHiredSwords => groups.Mercenaries.EligibleHiredSwords;

    public HiredSword? HiredSwordChosenForHire => groups.Mercenaries.SelectedNewHiredSword;

    public void FreeHiredSwordChanged(int? hiredSwordId) => groups.Mercenaries.FreeHiredSwordId = hiredSwordId;
}

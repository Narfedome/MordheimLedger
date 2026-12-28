using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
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

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Les guerriers de la Fin de partie, vus par les groupes d'étapes. La base rend la bande en désordre : des Gardes, Otto
/// (Héros), Grom (Ogre), Karl (chef), Klaus (Héros Indisponible), des Tireurs, puis un mort et un parti.</summary>
[Collection(AppTextCollection.Name)]
public partial class EndOfGameRosterTests
{
    private static readonly WarriorArchetype Captain = new()
    {
        Id = 10,
        Name = "Capitaine",
        OfficialId = "warrior.captain",
        IsHero = true,
        IsLeader = true,
        AllowedSkillCategories = [SkillCategory.Speed, SkillCategory.Combat],
    };
    private static readonly WarriorArchetype Bosun = new() { Id = 11, Name = "Bosco", IsHero = true, AllowedSkillCategories = [SkillCategory.Combat] };
    private static readonly WarriorArchetype Guard = new() { Id = 20, Name = "Garde", OfficialId = "warrior.guard", AllowedSkillCategories = [SkillCategory.Academic] };
    private static readonly HiredSword Ogre = new() { Id = 3, Name = "Ogre", HireCost = 80, Upkeep = 15 };
    private static readonly HiredSword Elf = new() { Id = 4, Name = "Rôdeur elfe", HireCost = 40, Upkeep = 20 };
    private static readonly HiredSword PitFighter = new() { Id = 5, Name = "Gladiateur" };
    private static readonly EquipmentItem Trident = new() { Id = 1, Name = "Trident" };
    private static readonly MagicSchool LesserMagic = new() { Id = 6, Name = "Magie mineure" };
    private static readonly SpecialRuleChip LeaderChip = new() { Item = new SpecialRule { Id = 7 }, Name = "Chef" };

    private readonly Warband _warband = new() { Id = 7, WarbandArchetypeId = 3, Treasury = 500 };
    private readonly Warrior _guards = new() { Id = 1, Name = "Gardes", HeadCount = 2, Experience = 1, WarriorArchetypeId = Guard.Id, Toughness = 3 };
    private readonly Warrior _otto = new() { Id = 2, Name = "Otto", IsHero = true, Experience = 5, WarriorArchetypeId = Bosun.Id, Toughness = 3 };
    private readonly Warrior _grom = new() { Id = 3, Name = "Grom", IsHero = true, HiredSwordId = Ogre.Id, HiredSwordBaseRating = 25 };
    private readonly Warrior _karl = new() { Id = 4, Name = "Karl", IsHero = true, IsLeader = true, Experience = 20, WarriorArchetypeId = Captain.Id };
    private readonly Warrior _klaus = new() { Id = 5, Name = "Klaus", IsHero = true, Status = WarriorStatus.Sick, WarriorArchetypeId = Bosun.Id };
    private readonly Warrior _marksmen = new() { Id = 6, Name = "Tireurs", HeadCount = 3, Experience = 4, WarriorArchetypeId = Guard.Id };
    private readonly Warrior _dead = new() { Id = 7, Name = "Mort", IsHero = true, Status = WarriorStatus.Dead };
    private readonly Warrior _retired = new() { Id = 8, Name = "Parti", IsHero = true, Status = WarriorStatus.Retired };

    /// <summary>Autres guerriers de la bande, après les huit d'office.</summary>
    private readonly List<Warrior> _others = new();
    private readonly List<ExplorationResult> _explorationResults = new();
    private InjuryCatalog _injuries = InjuryCatalog.Empty;
    private string _warbandOfficialId = "warband.reiklanders";
    private EndOfGameGroups _groups = null!;

    /// <summary>Tous les groupes sur la même session et sur ce roster, comme dans l'assistant.</summary>
    private EndOfGameRoster Open()
    {
        var dialogs = new FakeEndOfGameDialogs();
        var connected = new FakeConnectedGame();
        var warbands = CallRecorder<IWarbandService>.Create().Service;
        var sequence = CallRecorder<IPostBattleSequenceService>.Create().Service;
        var rosterChanges = CallRecorder<IRosterChangeService>.Create().Service;
        var loc = AppText.Instance;
        var opening = new WarbandSnapshot(_warband.Id, _warband.Treasury, 0, [])
        {
            Warriors = [.. new[] { _guards, _otto, _grom, _karl, _klaus, _marksmen, _dead, _retired }.Concat(_others).Select(WarriorDraft.From)],
        };
        var session = new EndOfGameSession(opening);
        _groups = new EndOfGameGroups(
            new ResultStepsViewModel(session, loc, dialogs, warbands, sequence, CallRecorder<ISingleUseService>.Create().Service, connected),
            new InjuryStepsViewModel(session, loc, dialogs, CallRecorder<IInjuryService>.Create().Service, sequence, connected),
            new AdvanceStepsViewModel(session, loc, dialogs, CallRecorder<IAdvancementService>.Create().Service, warbands),
            new ExplorationStepsViewModel(session, loc, dialogs, CallRecorder<IExplorationRewardService>.Create().Service, sequence),
            new TradingStepsViewModel(session, loc, dialogs, CallRecorder<IPostBattleTradingService>.Create().Service,
                CallRecorder<ISpellLearningService>.Create().Service, rosterChanges),
            new MercenaryStepsViewModel(session, loc, dialogs, warbands, sequence, connected),
            new RecruitmentStepsViewModel(session, loc, dialogs, rosterChanges, CallRecorder<ILeaderSuccessionService>.Create().Service, warbands));

        RosterWarrior[] warriors =
        [
            Saved(_guards, "Garde"), Saved(_otto, "Bosco"), Saved(_grom, "Ogre"),
            new RosterWarrior(_karl, "Capitaine", [LeaderChip], [LesserMagic], []),
            Saved(_klaus, "Bosco"), Saved(_marksmen, "Garde"), Saved(_dead, "Bosco"), Saved(_retired, "Bosco"),
            .. _others.Select(w => Saved(w, "Bosco")),
        ];
        var archetypes = new Dictionary<string, WarriorArchetype> { ["warrior.captain"] = Captain, ["warrior.guard"] = Guard };
        var data = new EndOfGameData(_warband, opening, warriors, new Dictionary<string, int>(), PitFighter, [Trident], ResultCatalog.Empty, _injuries,
            ExplorationCatalog.Empty with { Results = _explorationResults, WarriorArchetypesByOfficialId = archetypes, WarbandArchetypeOfficialId = _warbandOfficialId },
            MercenaryCatalog.Empty with { HiredSwords = [Ogre, Elf] },
            new RecruitmentCatalog(new WarbandArchetype { Id = 3, MaxWarriors = 15 }, [Captain, Bosun, Guard]), TradingCatalog.Empty);

        var roster = new EndOfGameRoster(loc, session, _groups);
        roster.Load(data);
        _groups.Injuries.Load(_warband, roster.WarriorRows, data.Injuries, roster);
        foreach (var contributor in _groups.Injuries.Contributors) session.Register(contributor);
        _groups.Advances.Load(_warband, roster.WarriorRows, new AdvanceCatalog(roster.Promotion, data.SkillIdsByOfficialId, roster.RatingBeforeGame), roster);
        foreach (var contributor in _groups.Advances.Contributors) session.Register(contributor);
        _groups.Mercenaries.Load(_warband, data.Mercenaries, roster);
        _groups.Recruitment.Load(_warband, roster.WarriorRows, data.Recruitment, roster, _groups.Trading.RecruitedWith);
        _groups.Result.Load(_warband, data.Result, roster);
        _groups.Exploration.Load(_warband, roster.WarriorRows, data.Exploration, roster);
        _groups.Trading.Load(_warband, roster.WarriorRows, data.Trading, roster, _groups.Recruitment);
        return roster;
    }

    private static RosterWarrior Saved(Warrior warrior, string roleName) => new(warrior, roleName, [], [], []);

    private static List<string> Names(IEnumerable<Warrior> warriors) => warriors.Select(w => w.Name).ToList();

    // --- Ordre et absents ------------------------------------------------------------------------------------------------

    /// <summary>Chef, puis Héros (Franc-Tireur compris), puis groupes ; entre eux, l'ordre de la base. Un Indisponible est de la bande,
    /// pas de la bataille ; un mort et un parti n'en sont plus.</summary>
    [Fact]
    public void Warriors_LeaderThenHeroesThenGroups()
    {
        var roster = Open();

        Assert.Equal(["Karl", "Otto", "Grom", "Klaus", "Gardes", "Tireurs"], Names(roster.ActiveWarriors));
        Assert.Equal(["Karl", "Otto", "Grom", "Gardes", "Tireurs"], roster.WarriorRows.Select(r => r.Name));
        Assert.Equal(["Karl", "Otto", "Grom", "Gardes", "Tireurs"], Names(roster.EngagedWarriors));
        Assert.Equal(["Klaus"], Names(roster.PreviouslySick));
        Assert.Equal("Bosco", roster.RoleNameOf(_klaus));
    }

    [Fact]
    public void AbsentWarrior_IsNeitherOutOfActionNorDead()
    {
        var roster = Open();

        Assert.Null(roster.RowOf(_klaus));
        Assert.Equal((false, false, false), (roster.IsOutOfAction(_klaus), roster.IsDead(_klaus), roster.IsDeadBeforeDuel(_klaus)));
    }

    [Fact]
    public void Row_CarriesWhatTheCodexSaysOfTheWarrior()
    {
        var row = Open().RowOf(_karl)!;

        Assert.Same(_karl, row.Warrior);
        Assert.Equal("Capitaine", row.ArchetypeName);
        Assert.True(row.GainsExperience);
        Assert.Equal([LesserMagic], row.MagicSchools);
        Assert.Equal([LeaderChip], row.SpecialRules);
        Assert.Same(PitFighter, row.PitFighterProfile);
        Assert.Equal([Trident], row.PitFighterEquipment);
    }

    /// <summary>Karl 5 + 20, Otto 5 + 5, Grom 25, Klaus 5, deux Gardes à 5 + 1, trois Tireurs à 5 + 4 ; ni le mort, ni le parti.</summary>
    [Fact]
    public void RatingBeforeGame_CountsTheAbsentWarrior() => Assert.Equal(104, Open().RatingBeforeGame);

    /// <summary>Un promu choisit parmi les listes de compétences des types de Héros de la bande.</summary>
    [Fact]
    public void Promotion_OffersTheSkillListsOfTheHeroes() =>
        Assert.Equal([SkillCategory.Combat, SkillCategory.Speed], Open().Promotion.HeroSkillCategories);

    // --- Limite de 6 Héros -----------------------------------------------------------------------------------------------

    /// <summary>Complète la bande jusqu'à ce nombre de Héros : Karl, Otto et Klaus en sont.</summary>
    private void HaveHeroes(int count)
    {
        for (var i = 3; i < count; i++)
            _others.Add(new Warrior { Id = 20 + i, Name = $"Héros {i + 1}", IsHero = true, WarriorArchetypeId = Bosun.Id });
    }

    /// <summary>Le groupe franchit un palier et tire « Ce gars est doué » (10).</summary>
    private static AdvanceRollEntry RollPromotion(EndOfGameRoster roster, Warrior group)
    {
        var row = roster.RowOf(group)!;
        row.ExperienceGainedText = "1";
        var entry = row.AdvanceRolls.Single();
        entry.ManualRoll = "10";
        return entry;
    }

    /// <summary>Cinq Héros, et Grom l'Ogre.</summary>
    [Fact]
    public void Promotion_HiredSwordTakesNoHeroPlace()
    {
        _klaus.Status = WarriorStatus.Active;
        HaveHeroes(5);

        Assert.True(RollPromotion(Open(), _guards).CanPromote);
    }

    [Fact]
    public void Promotion_DramatisPersonaTakesNoHeroPlace()
    {
        _klaus.Status = WarriorStatus.Active;
        _grom.IsHero = false;
        HaveHeroes(5);
        _others.Add(new Warrior { Id = 40, Name = "Bertha", IsHero = true, DramatisPersonaId = 2 });

        Assert.True(RollPromotion(Open(), _guards).CanPromote);
    }

    /// <summary>Cinq Héros engagés et Klaus, Indisponible.</summary>
    [Fact]
    public void Promotion_AbsentHeroKeepsHisPlace()
    {
        _grom.IsHero = false;
        HaveHeroes(6);

        Assert.False(RollPromotion(Open(), _guards).CanPromote);
    }

    [Fact]
    public void Promotion_SixLivingHeroes_IsRefused()
    {
        _klaus.Status = WarriorStatus.Active;
        _grom.IsHero = false;
        HaveHeroes(6);

        var promotion = RollPromotion(Open(), _guards);

        Assert.False(promotion.CanPromote);
        Assert.Equal(0, _groups.Advances.PromotionCount);
    }

    /// <summary>Le promu prend la dernière place.</summary>
    [Fact]
    public void Promotion_TwoWithFiveHeroes_SecondIsRefused()
    {
        _grom.IsHero = false;
        HaveHeroes(5);
        var roster = Open();

        var first = RollPromotion(roster, _guards);
        var second = RollPromotion(roster, _marksmen);

        Assert.Equal((true, false, 1), (first.CanPromote, second.CanPromote, roster.PromotionCount));
    }

    /// <summary>Nom et deux listes : le promu existe.</summary>
    private static void Constitute(AdvanceRollEntry promotion, string name)
    {
        promotion.PromotedWarriorName = name;
        promotion.SelectedPromotionCategoryLabel1 = promotion.SkillCategoryOptions[0];
        promotion.SelectedPromotionCategoryLabel2 = promotion.SkillCategoryOptions[1];
    }

    private static void Kill(WarriorOutcomeRow hero)
    {
        hero.IsOutOfAction = true;
        hero.ManualRoll = "11";
    }

    [Fact]
    public void Promotion_HeroDeadThisGame_FreesHisPlace()
    {
        HaveHeroes(6);
        var roster = Open();
        Kill(roster.RowOf(_otto)!);

        Assert.True(RollPromotion(roster, _guards).CanPromote);
    }

    /// <summary>Un second œil perdu force la retraite : il quitte la bande sans mourir.</summary>
    [Fact]
    public void Promotion_HeroRetiredByHisInjury_FreesHisPlace()
    {
        HaveHeroes(6);
        _otto.Injuries.Add(new WarriorInjury { Item = new Injury { Id = 9, Name = "Œil crevé", RollRange = "31" } });
        var roster = Open();
        roster.RowOf(_otto)!.IsOutOfAction = true;
        roster.RowOf(_otto)!.ManualRoll = "31";

        Assert.True(RollPromotion(roster, _guards).CanPromote);
    }

    /// <summary>Retour à l'étape Blessure après un jet refusé, puis encore après la promotion acceptée : celle-ci reste, mais la
    /// suivante est refusée.</summary>
    [Fact]
    public void Promotion_FollowsACorrectedInjury()
    {
        HaveHeroes(6);
        var roster = Open();
        var promotion = RollPromotion(roster, _guards);
        var log = new PropertyChangedLog(promotion);
        Assert.Equal((false, 0), (promotion.CanPromote, roster.PromotionCount));

        Kill(roster.RowOf(_otto)!);

        Assert.True(log.Raised(nameof(promotion.CanPromote)));
        Assert.Equal((true, 1), (promotion.CanPromote, roster.PromotionCount));

        roster.RowOf(_otto)!.ManualRoll = "41";

        Assert.Equal((true, 1), (promotion.CanPromote, roster.PromotionCount));
        Assert.False(RollPromotion(roster, _marksmen).CanPromote);
    }

    /// <summary>Jet refusé, puis disparu avec son palier (XP corrigée) : la place libérée ensuite n'est pas pour lui.</summary>
    [Fact]
    public void Promotion_OfARollThatIsGone_TakesNoPlace()
    {
        HaveHeroes(6);
        var roster = Open();
        RollPromotion(roster, _guards);
        roster.RowOf(_guards)!.ExperienceGainedText = "0";

        Kill(roster.RowOf(_otto)!);

        Assert.Equal(0, roster.PromotionCount);
        Assert.True(RollPromotion(roster, _marksmen).CanPromote);
    }

    private static void Survive(WarriorOutcomeRow group)
    {
        foreach (var figure in group.FigureInjuryRolls) figure.ManualRoll = "6";
    }

    /// <summary>Retour aux Blessures : les Gardes, qui ont donné un promu, meurent tous. Le promu ne compte plus nulle part.</summary>
    [Fact]
    public void Promotion_GroupWipedOutSince_FreesThePlace()
    {
        _grom.IsHero = false;
        HaveHeroes(5);
        var roster = Open();
        Constitute(RollPromotion(roster, _guards), "Hans");
        _groups.Advances.SyncPromotedHeroRows();
        var refused = RollPromotion(roster, _marksmen);
        var heroesOnTheField = _groups.Exploration.SurvivingHeroCount;
        Assert.False(refused.CanPromote);

        WipeOut(roster.RowOf(_guards)!);
        _groups.Advances.SyncPromotedHeroRows();

        Assert.Equal((true, 1), (refused.CanPromote, roster.PromotionCount));
        Assert.Equal(heroesOnTheField, _groups.Exploration.SurvivingHeroCount);
        Assert.False(roster.HasPromotedHeroes);
        Assert.Empty(roster.PromotedHeroRows);
    }

    /// <summary>Blessure corrigée : le promu revient tel qu'il était. Les Tireurs ont pris la 6e place entre-temps ; deux promotions
    /// acceptées le restent, et la suivante est refusée.</summary>
    [Fact]
    public void Promotion_GroupBackAlive_ReturnsBesideTheOneAcceptedSince()
    {
        _grom.IsHero = false;
        HaveHeroes(5);
        var crossbows = new Warrior { Id = 50, Name = "Arbalètes", HeadCount = 2, Experience = 1, WarriorArchetypeId = Guard.Id };
        _others.Add(crossbows);
        var roster = Open();
        var guards = RollPromotion(roster, _guards);
        Constitute(guards, "Hans");
        WipeOut(roster.RowOf(_guards)!);
        var marksmen = RollPromotion(roster, _marksmen);
        Constitute(marksmen, "Udo");
        _groups.Advances.SyncPromotedHeroRows();
        Assert.Equal(["Udo"], roster.PromotedHeroRows.Select(r => r.Name));

        Survive(roster.RowOf(_guards)!);
        _groups.Advances.SyncPromotedHeroRows();

        Assert.Equal((true, true, 2), (guards.CanPromote, marksmen.CanPromote, roster.PromotionCount));
        Assert.Equal([("Udo", -2), ("Hans", -1)], roster.PromotedHeroRows.Select(r => (r.Name, roster.PromotedDraftIdOf(r))));
        Assert.False(RollPromotion(roster, crossbows).CanPromote);
    }

    /// <summary>Un jet refusé avant la mort de son groupe ne prend pas la place qui se libère ensuite : il la redemande au retour du
    /// groupe.</summary>
    [Fact]
    public void Promotion_RefusedThenGroupWipedOut_AsksAgainWhenBackAlive()
    {
        HaveHeroes(6);
        var roster = Open();
        var guards = RollPromotion(roster, _guards);
        WipeOut(roster.RowOf(_guards)!);
        Kill(roster.RowOf(_otto)!);
        var marksmen = RollPromotion(roster, _marksmen);

        Survive(roster.RowOf(_guards)!);
        Assert.Equal((false, true, 1), (guards.CanPromote, marksmen.CanPromote, roster.PromotionCount));

        WipeOut(roster.RowOf(_guards)!);
        marksmen.ManualRoll = "5";
        Survive(roster.RowOf(_guards)!);
        Assert.Equal((true, 1), (guards.CanPromote, roster.PromotionCount));
    }

    // --- Morts de la partie ----------------------------------------------------------------------------------------------

    [Fact]
    public void Leader_AliveUntilHeDies()
    {
        var roster = Open();
        Assert.Same(_karl, roster.SurvivingLeader);
        Assert.Null(roster.LeaderDeadThisGame);

        roster.RowOf(_karl)!.IsKilledInDuel = true;

        Assert.Null(roster.SurvivingLeader);
        Assert.Same(_karl, roster.LeaderDeadThisGame);
        Assert.Equal((true, false), (roster.IsDead(_karl), roster.IsDeadBeforeDuel(_karl)));
    }

    /// <summary>Un chef qui n'a pas joué la bataille n'a pas pu y mourir.</summary>
    [Fact]
    public void Leader_AbsentFromTheBattle_Survives()
    {
        _karl.Status = WarriorStatus.Sick;

        Assert.Same(_karl, Open().SurvivingLeader);
    }

    [Fact]
    public void HeroDevouredInThePit_IsDeadBeforeTheDuel()
    {
        var roster = Open();

        roster.RowOf(_otto)!.IsKilledByExploration = true;

        Assert.Equal((true, true), (roster.IsDead(_otto), roster.IsDeadBeforeDuel(_otto)));
        Assert.Same(_karl, roster.SurvivingLeader);
        Assert.Null(roster.LeaderDeadThisGame);
    }

    [Fact]
    public void OutOfAction_IsReadOnTheRow()
    {
        var roster = Open();

        roster.RowOf(_otto)!.IsOutOfAction = true;

        Assert.Equal((true, false), (roster.IsOutOfAction(_otto), roster.IsOutOfAction(_karl)));
    }

    /// <summary>Un groupe anéanti n'accueille plus de recrue ; un Franc-Tireur n'est pas un groupe.</summary>
    [Fact]
    public void Henchmen_AreTheGroupsStillAlive()
    {
        _grom.IsHero = false;
        var roster = Open();
        Assert.Equal(["Gardes", "Tireurs"], Names(roster.Henchmen));

        WipeOut(roster.RowOf(_guards)!);

        Assert.Equal(["Tireurs"], Names(roster.Henchmen));
    }

    private static void WipeOut(WarriorOutcomeRow group)
    {
        group.OutOfActionCount = group.HeadCount;
        foreach (var figure in group.FigureInjuryRolls) figure.ManualRoll = "1";
    }

    /// <summary>L'Indisponible peut lire un Grimoire, pas le mort de la bataille.</summary>
    [Fact]
    public void LivingWarriors_WithTheirRoleAndSchools()
    {
        var roster = Open();
        WipeOut(roster.RowOf(_guards)!);

        Assert.Equal([("Karl", "Capitaine", 1), ("Otto", "Bosco", 0), ("Grom", "Ogre", 0), ("Klaus", "Bosco", 0), ("Tireurs", "Garde", 0)],
            roster.LivingWarriors.Select(w => (w.Warrior.Name, w.RoleName, w.MagicSchools.Count)));
    }

    // --- Promus ----------------------------------------------------------------------------------------------------------

    /// <summary>Un Garde promu compte dès que la promotion est acceptée ; sa ligne vient avec son nom et ses deux listes.</summary>
    [Fact]
    public void PromotedHero_HasItsRowAndItsDraftId()
    {
        var roster = Open();
        Assert.Equal((0, false), (roster.PromotionCount, roster.HasPromotedHeroes));

        var group = roster.RowOf(_guards)!;
        group.ExperienceGainedText = "1";
        var promotion = group.AdvanceRolls.Single();
        promotion.ManualRoll = "10";
        Constitute(promotion, "Hans");
        _groups.Advances.SyncPromotedHeroRows();

        Assert.Equal((1, true), (roster.PromotionCount, roster.HasPromotedHeroes));
        var promoted = roster.PromotedHeroRows.Single();
        Assert.Equal("Hans", promoted.Name);
        Assert.Equal(-1, roster.PromotedDraftIdOf(promoted));
        Assert.DoesNotContain(promoted, roster.WarriorRows);

        // Dévoré par la Fosse, il ne cherche plus d'objet rare.
        promoted.IsKilledByExploration = true;
        Assert.False(roster.HasPromotedHeroes);
        promoted.IsKilledByExploration = false;
        Assert.True(roster.HasPromotedHeroes);
    }

    // --- Sujets des effets -----------------------------------------------------------------------------------------------

    [Fact]
    public void Subject_KnowsItsWarbandAndItsType()
    {
        var roster = Open();
        var row = roster.RowOf(_karl)!;
        row.IsOutOfAction = true;

        Assert.Equal(new EffectSubject(_karl, IsSpellcaster: true, IsOutOfAction: true, IsDead: false, "warband.reiklanders", "warrior.captain"),
            roster.SubjectFor(row));
    }

    /// <summary>Une bande et un type personnalisés n'ont pas d'id officiel.</summary>
    [Fact]
    public void Subject_OfCustomEntries_HasNoOfficialId()
    {
        _warbandOfficialId = string.Empty;
        var roster = Open();

        Assert.Equal(new EffectSubject(_otto), roster.SubjectFor(roster.RowOf(_otto)!));
    }

    // --- Relais entre les groupes ----------------------------------------------------------------------------------------

    [Fact]
    public void Victory_FollowsTheResultStep()
    {
        var roster = Open();
        _groups.Result.SelectedResult = _groups.Result.ResultOptions[0];
        Assert.True(roster.IsVictory);

        _groups.Result.SelectedResult = _groups.Result.ResultOptions[1];

        Assert.False(roster.IsVictory);
    }

    /// <summary>L'Ogre est déjà engagé. L'Elfe choisi à l'étape Francs-Tireurs n'est pas offert ; offert, il n'y est plus proposé.</summary>
    [Fact]
    public void HiredSwords_ChosenOrOffered_AreSharedBetweenGroups()
    {
        var roster = Open();
        Assert.Equal(["Rôdeur elfe"], roster.EligibleHiredSwords.Select(h => h.Name));
        Assert.Null(roster.HiredSwordChosenForHire);

        _groups.Mercenaries.SelectedNewHiredSwordOption = _groups.Mercenaries.AvailableHiredSwordRecruitOptions.Single(o => o.HiredSword == Elf);
        Assert.Same(Elf, roster.HiredSwordChosenForHire);

        roster.FreeHiredSwordChanged(Elf.Id);
        Assert.Equal(Elf.Id, _groups.Mercenaries.FreeHiredSwordId);
    }

    private void DoubleThreeGives(ExplorationResult result, params ExplorationOutcome[] outcomes)
    {
        (result.DiceCount, result.Value, result.Name, result.Outcomes) = (2, 3, "Lieu", [.. outcomes]);
        _explorationResults.Add(result);
    }

    private void RollDoubleThree()
    {
        _groups.Exploration.PrepareRollStep();
        var dice = _groups.Exploration.ExplorationDice;
        for (var i = 0; i < dice.Count; i++) dice[i].ManualRoll = i < 2 ? "3" : (i == 2 ? "1" : "2");
    }

    [Fact]
    public void Well_FailedTest_MakesTheHeroSick()
    {
        DoubleThreeGives(new ExplorationResult { StatTestField = ExplorationStatField.Toughness },
            new ExplorationOutcome { StatTestPass = true, Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "1" },
            new ExplorationOutcome { StatTestPass = false, Kind = ExplorationOutcomeKind.None, CausesSickness = true });
        var roster = Open();
        RollDoubleThree();
        Assert.Null(roster.WellSickHero);

        _groups.Exploration.SelectedStatTestHeroOption = _groups.Exploration.StatTestHeroOptions.Single(o => o.Hero == roster.RowOf(_otto));
        _groups.Exploration.StatTestRoll = "6";

        Assert.Same(_otto, roster.WellSickHero);
        Assert.Null(roster.DevouredHero);
    }

    [Fact]
    public void Pit_SentHeroDevoured()
    {
        DoubleThreeGives(new ExplorationResult { RequiresSentHero = true },
            new ExplorationOutcome { SubRollMin = 1, SubRollMax = 1, Kind = ExplorationOutcomeKind.None, CausesDeath = true },
            new ExplorationOutcome { SubRollMin = 2, SubRollMax = 6, Kind = ExplorationOutcomeKind.Wyrdstone, GoldFormula = "D3" });
        var roster = Open();
        RollDoubleThree();

        _groups.Exploration.SelectedSentHeroOption = _groups.Exploration.SentHeroOptions.Single(o => o.Hero == roster.RowOf(_otto));
        _groups.Exploration.ExplorationSubRoll = "1";

        Assert.Same(_otto, roster.DevouredHero);
        Assert.Null(roster.WellSickHero);
    }

    /// <summary>Morts-Vivants : un captif tué devient un Zombie, qui prend une place dans la bande.</summary>
    [Fact]
    public void CaptiveKilledForZombie_CountsInTheWarband()
    {
        _injuries = InjuryCatalog.Empty with { ZombieArchetype = Guard, IsUndeadWarband = true };
        var roster = Open();
        _groups.Injuries.HasCapturedEnemies = true;
        Assert.Equal(0, roster.JoinedHeadCount);

        _groups.Injuries.CapturedEnemies[0].SelectedFateLabel = AppText.Instance["CapturedEnemyFateKilledForZombie"];

        Assert.Equal((1, 1, 0), (roster.JoinedHeadCount, roster.JoinedCountFor(Guard.Id), roster.JoinedCountFor(Bosun.Id)));
    }

    /// <summary>Les figurines gagnées à l'Exploration prennent une place dans la bande.</summary>
    [Fact]
    public void JoinedFigures_AreCountedByType()
    {
        DoubleThreeGives(new ExplorationResult(),
            new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsFreeHenchmanArchetypeOfficialId = "warrior.guard" });
        var roster = Open();
        Assert.Equal(0, roster.JoinedHeadCount);

        RollDoubleThree();
        _groups.Exploration.ExplorationItemQuantity = "2";

        Assert.Equal((2, 2, 0), (roster.JoinedHeadCount, roster.JoinedCountFor(Guard.Id), roster.JoinedCountFor(Bosun.Id)));
    }
}

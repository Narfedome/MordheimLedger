using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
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

/// <summary>L'assistant de Fin de partie, joué étape par étape comme le fait le joueur. Par défaut, la bande a Karl (chef), Otto
/// (Héros) et trois Gardes ; aucun ne franchit de palier avec son XP de la partie. L'enregistrement en base est dans
/// EndOfGameSaveTests.Wizard.</summary>
[Collection(AppTextCollection.Name)]
public partial class EndOfGameWizardViewModelTests : IDisposable
{
    private const int FistfulRuleId = 900;

    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée", Cost = 10, Category = EquipmentCategory.MeleeWeapon };
    private static readonly EquipmentItem Tome = new() { Id = 2, Name = "Grimoire", OfficialId = OfficialIds.TomeOfMagicItem, Cost = 200, Rarity = 12 };
    private static readonly EquipmentItem Shade = new() { Id = 3, Name = "Ombre cramoisie", Cost = 35, Rarity = 8 };
    private static readonly EquipmentItem Silk = new() { Id = 4, Name = "Habits de soie", LostAfterOutOfActionOn = 3, LostAfterOutOfActionLeaderOnly = true };
    private static readonly EquipmentItem Herbs = new() { Id = 6, Name = "Herbes curatives", SingleUse = new SingleUseProfile { Timing = SingleUseTiming.DuringBattle } };
    private static readonly EquipmentItem Mandrake = new()
    {
        Id = 5,
        Name = "Racine de mandragore",
        SingleUse = new SingleUseProfile
        {
            AfterBattleDiceCount = 2,
            AfterBattleDiceSides = 6,
            AfterBattle = [new AfterBattleOutcome { Min = 11, Max = 12, Kind = AfterBattleOutcomeKind.CharacteristicChange, Field = CharacteristicField.Toughness, Delta = -1 }],
        },
    };
    private static readonly WarriorArchetype Captain = new() { Id = 10, Name = "Capitaine", Cost = 60, IsHero = true, IsLeader = true, MaxCount = 1 };
    private static readonly WarriorArchetype Champion = new() { Id = 11, Name = "Champion", Cost = 35, IsHero = true, MaxCount = 3 };
    private static readonly WarriorArchetype Guard = new() { Id = 20, Name = "Garde", Cost = 25 };
    private static readonly HiredSword Ogre = new() { Id = 3, Name = "Ogre", HireCost = 80, Upkeep = 15 };
    private static readonly DramatisPersona Johann = new() { Id = 30, Name = "Johann", HireCost = 70, Upkeep = 30 };
    private static readonly DramatisPersona Aenur = new()
    {
        Id = 31,
        Name = "Aenur",
        SpecialRules = [new SpecialRule { Id = FistfulRuleId, Name = "Une Poignée d'Or" }],
    };

    private readonly Warband _warband = new() { Id = 7, Name = "Les Loups", WarbandArchetypeId = 3, Treasury = 500 };
    private readonly Warrior _karl = new()
    {
        Id = 1,
        Name = "Karl",
        IsHero = true,
        IsLeader = true,
        Experience = 20,
        Toughness = 3,
        Initiative = 4,
        WarriorArchetypeId = Captain.Id,
    };
    private readonly Warrior _otto = new() { Id = 2, Name = "Otto", IsHero = true, Experience = 8, Toughness = 3, Initiative = 3, WarriorArchetypeId = Champion.Id };
    private readonly Warrior _guards = new() { Id = 3, Name = "Gardes", HeadCount = 3, Experience = 2, WarriorArchetypeId = Guard.Id };
    private readonly List<Warrior> _warriors;
    private readonly List<GameItemUse> _uses = new();
    private readonly List<ExplorationResult> _explorationResults = new();
    private readonly List<HiredSword> _hiredSwords = new();
    private readonly List<DramatisPersona> _personae = new();
    private readonly FakeEndOfGameDialogs _dialogs = new();
    private readonly FakeEndOfGameErrors _errors = new();
    private readonly FakeConnectedGame _connected = new();
    private Func<string, string, Task<WarriorArchetype?>> _findArchetype = (_, _) => Task.FromResult<WarriorArchetype?>(null);

    private readonly string _previousLanguage = AppText.Instance.Language;

    public EndOfGameWizardViewModelTests()
    {
        _warriors = [_karl, _otto, _guards];
        AppText.Instance.Language = "fr";
    }

    public void Dispose() => AppText.Instance.Language = _previousLanguage;

    private readonly (IWarbandService Service, CallRecorder<IWarbandService> Recorder) _saves = CallRecorder<IWarbandService>.Create();

    private EndOfGameWizardViewModel Create() => new(AppText.Instance, _dialogs, _errors, _ => _connected,
        (id, _) => Task.FromResult(id == _warband.Id ? Data() : null), _saves.Service,
        new PostBattleServices(CallRecorder<IInjuryService>.Create().Service, CallRecorder<IAdvancementService>.Create().Service,
            CallRecorder<IRosterChangeService>.Create().Service, CallRecorder<IPostBattleSequenceService>.Create().Service,
            CallRecorder<IPostBattleTradingService>.Create().Service, CallRecorder<IExplorationRewardService>.Create().Service,
            CallRecorder<ILeaderSuccessionService>.Create().Service, CallRecorder<ISingleUseService>.Create().Service,
            CallRecorder<ISpellLearningService>.Create().Service));

    private async Task<EndOfGameWizardViewModel> OpenAsync()
    {
        var wizard = Create();
        await wizard.InitializeAsync(_warband.Id);
        return wizard;
    }

    private EndOfGameData Data() => new(_warband,
        new WarbandSnapshot(_warband.Id, _warband.Treasury, _warband.WyrdstoneShards, []) { Warriors = _warriors.Select(WarriorDraft.From).ToList() },
        _warriors.Select(w => new RosterWarrior(w, "Type", [], [], [])).ToList(), new Dictionary<string, int>(), null, [],
        new ResultCatalog([Sword, Tome, Shade, Silk, Mandrake, Herbs], [], _uses), InjuryCatalog.Empty,
        ExplorationCatalog.Empty with { Results = _explorationResults, FindWarriorArchetypeAsync = _findArchetype },
        MercenaryCatalog.Empty with { HiredSwords = _hiredSwords, DramatisPersonae = _personae, FistfulOfCrownsRuleId = FistfulRuleId },
        new RecruitmentCatalog(new WarbandArchetype { Id = 3, Name = "Mercenaires", MaxWarriors = 15 }, [Captain, Champion, Guard]),
        new TradingCatalog(3, [Sword, Tome, Shade], []));

    private static WarriorOutcomeRow RowOf(EndOfGameWizardViewModel wizard, Warrior warrior) => wizard.WarriorRows.Single(r => r.Warrior == warrior);

    // --- Le joueur ----------------------------------------------------------------------------------------------------

    /// <summary>Ce que le joueur saisit sur une étape avant Suivant.</summary>
    private sealed class Decisions : Dictionary<StepKind, Action<EndOfGameWizardViewModel>>;

    /// <summary>Saisies sans lesquelles Suivant bloque : des dés d'Exploration sans double (jusqu'à six), et le jet des Vétérans.</summary>
    private static readonly Decisions Required = new()
    {
        [StepKind.ExplorationRoll] = w =>
        {
            foreach (var (die, i) in w.Exploration.ExplorationDice.Select((d, i) => (d, i))) die.ManualRoll = $"{i + 1}";
        },
        [StepKind.AvailableVeterans] = w => w.Recruitment.VeteranExperienceRoll = "9",
    };

    /// <summary>Joue jusqu'à <paramref name="last"/>, atteinte mais pas encore remplie, et rend les étapes vues.</summary>
    private static async Task<List<StepKind>> PlayToAsync(EndOfGameWizardViewModel wizard, StepKind last, Decisions? decisions = null)
    {
        var seen = new List<StepKind> { wizard.CurrentStepKind };
        while (wizard.CurrentStepKind != last)
        {
            var kind = wizard.CurrentStepKind;
            if ((decisions?.GetValueOrDefault(kind) ?? Required.GetValueOrDefault(kind)) is { } decide) decide(wizard);
            var index = wizard.StepIndex;
            await wizard.NextCommand.ExecuteAsync(null);
            Assert.True(wizard.StepIndex == index + 1, $"Suivant n'avance pas de l'étape {kind} ({index} -> {wizard.StepIndex}).");
            seen.Add(wizard.CurrentStepKind);
        }
        return seen;
    }

    /// <summary>Résultat 7 de la table des Héros : +1 en CC, au choix du joueur.</summary>
    private static void ChooseWeaponSkill(AdvanceRollEntry advance)
    {
        advance.ManualRoll = "7";
        advance.SelectedChoiceLabel = advance.ChoiceOptions[0];
    }

    private static Action<EndOfGameWizardViewModel> RollDoubleThree => w =>
    {
        foreach (var die in w.Exploration.ExplorationDice) die.ManualRoll = "3";
    };

    /// <summary>Résultat déclenché par un double 3.</summary>
    private ExplorationResult DoubleThreeGives(params ExplorationOutcome[] outcomes)
    {
        var result = new ExplorationResult { DiceCount = 2, Value = 3, Name = "Masures", Outcomes = outcomes.ToList() };
        _explorationResults.Add(result);
        return result;
    }

    // --- Étapes ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Steps_ResultFirst_RecapLast()
    {
        var wizard = await OpenAsync();
        Assert.Equal((StepKind.Result, 0, false, false), (wizard.CurrentStepKind, wizard.StepIndex, wizard.CanGoBack, wizard.IsLastStep));
        Assert.Equal(("Suivant", wizard.NextCommand), (wizard.PrimaryButtonText, wizard.PrimaryButtonCommand));

        var seen = await PlayToAsync(wizard, StepKind.Recap);

        Assert.Equal((StepKind.Result, StepKind.Recap), (seen[0], seen[^1]));
        Assert.Equal((true, true), (wizard.CanGoBack, wizard.IsLastStep));
        Assert.Equal(("Enregistrer", wizard.FinishCommand), (wizard.PrimaryButtonText, wizard.PrimaryButtonCommand));
    }

    /// <summary>Rien à décider : ni blessé, ni palier, ni trouvaille, ni mercenaire, ni recrue, ni mort.</summary>
    [Fact]
    public async Task Steps_NothingHappened_OnlyTheOnesAlwaysThere()
    {
        _warriors.Remove(_guards);

        var seen = await PlayToAsync(await OpenAsync(), StepKind.Recap);

        // Trois dés d'Exploration, 1, 2 et 3 : deux pierres à vendre.
        Assert.Equal(
        [
            StepKind.Result, StepKind.ScenarioRewards, StepKind.OutOfAction, StepKind.Captives, StepKind.Experience, StepKind.ExplorationRoll,
            StepKind.WyrdstoneSale, StepKind.AvailableVeterans, StepKind.RareItems, StepKind.DismissWarriors, StepKind.EquipmentTrading,
            StepKind.RecruitHeroesCount, StepKind.RecruitHenchmenCount, StepKind.EquipmentReallocation, StepKind.Recap,
        ], seen);
    }

    /// <summary>Sans Héros, pas d'objets rares ; le groupe d'Hommes de main se renforce et s'équipe.</summary>
    [Fact]
    public async Task Steps_NoHero_NoSearch()
    {
        _warriors.RemoveAll(w => w.IsHero);

        var seen = await PlayToAsync(await OpenAsync(), StepKind.Recap);

        Assert.DoesNotContain(StepKind.RareItems, seen);
        Assert.Contains(StepKind.EquipmentReallocation, seen);
        Assert.Contains(StepKind.RecruitVeteranTopUp, seen);
    }

    /// <summary>Défaite, sans Héros ni pierre en stock : aucun dé d'Exploration, donc rien à vendre.</summary>
    [Fact]
    public async Task Steps_NoShard_NoWyrdstoneSale()
    {
        _warriors.RemoveAll(w => w.IsHero);
        var wizard = await OpenAsync();
        wizard.Result.SelectedResult = "Défaite";

        var seen = await PlayToAsync(wizard, StepKind.Recap);

        Assert.Empty(wizard.Exploration.ExplorationDice);
        Assert.DoesNotContain(StepKind.WyrdstoneSale, seen);
    }

    /// <summary>Une partie où tout arrive : Otto vendu aux Fosses, une Ombre cramoisie prise avant la bataille, un palier de Karl avant et
    /// après l'Exploration, un Grimoire acheté, Johann et un Ogre à payer, une corruption impayée qui tue Karl en duel, un Champion et un
    /// Garde recrutés.</summary>
    [Fact]
    public async Task Steps_EverythingHappened_InTheOrderOfTheBook()
    {
        _warriors.Add(new Warrior { Id = 11, Name = "Johann", IsHero = true, DramatisPersonaId = Johann.Id });
        _warriors.Add(new Warrior { Id = 12, Name = "Grom", HiredSwordId = Ogre.Id });
        _hiredSwords.Add(Ogre);
        _personae.AddRange([Johann, Aenur]);
        _uses.Add(new GameItemUse { WarriorId = _karl.Id, EquipmentItemId = Shade.Id });
        DoubleThreeGives(new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsLeaderExperience = 4 });

        var seen = await PlayToAsync(await OpenAsync(), StepKind.Recap, new Decisions
        {
            [StepKind.OutOfAction] = w => RowOf(w, _otto).IsOutOfAction = true,
            [StepKind.Injury] = w => w.CurrentInjuryWarrior!.ManualRoll = "65",
            [StepKind.PitFight] = w => w.CurrentPitFightOutcome!.WonPitFight = true,
            [StepKind.Experience] = w => RowOf(w, _karl).ExperienceGainedText = "4",
            [StepKind.Advance] = w => ChooseWeaponSkill(w.CurrentAdvanceRolls!.Single()),
            [StepKind.ExplorationRoll] = RollDoubleThree,
            [StepKind.AvailableVeterans] = w => w.Recruitment.VeteranExperienceRoll = "9",
            [StepKind.RareItems] = w =>
            {
                var search = w.Trading.RareItemSearchEntries.First(e => e.HeroName == "Karl");
                search.SelectedItem = Tome;
                search.Roll = "12";
            },
            [StepKind.DramatisPersonae] = w =>
            {
                var upkeep = w.Mercenaries.LivingDramatisPersonaUpkeepEntries.Single();
                upkeep.SelectedChoiceLabel = upkeep.ChoiceLabels[1];
            },
            [StepKind.PairEngagement] = w =>
            {
                var aenur = w.Mercenaries.ActiveFistfulOfCrownsEntries.Single();
                aenur.WantsToRecordCorruption = true;
                aenur.CorruptionAmount = "900";
            },
            [StepKind.RecruitHeroesCount] = w => w.Recruitment.IncrementRecruitCommand.Execute(w.Recruitment.HeroRecruitRows.Single(r => r.Name == "Champion")),
            [StepKind.RecruitHeroDetail] = w => w.CurrentRecruitHeroSlot!.Name = "Hans",
            [StepKind.RecruitHenchmenCount] = w => w.Recruitment.IncrementHenchmanGroupCommand.Execute(w.Recruitment.HenchmanRecruitRows.Single()),
            [StepKind.RecruitHenchmenNames] = w => w.Recruitment.HenchmanRecruitRows.Single().HenchmanGroupDrafts.Single().Name = "Recrues",
            [StepKind.HiredSwords] = w =>
            {
                var upkeep = w.Mercenaries.LivingHiredSwordUpkeepEntries.Single();
                upkeep.SelectedChoiceLabel = upkeep.ChoiceLabels[1];
            },
        });

        Assert.Equal(
        [
            StepKind.Result, StepKind.ScenarioRewards, StepKind.OutOfAction, StepKind.Injury, StepKind.PitFight, StepKind.InjuryRecap,
            StepKind.Captives, StepKind.SingleUse, StepKind.Experience, StepKind.Advance, StepKind.ExplorationRoll, StepKind.ExplorationResult,
            StepKind.Advance, StepKind.WyrdstoneSale, StepKind.AvailableVeterans, StepKind.RareItems, StepKind.RareItemPurchase, StepKind.TomeOfMagic,
            StepKind.DramatisPersonae, StepKind.PairEngagement, StepKind.PairDuel, StepKind.DismissWarriors, StepKind.EquipmentTrading,
            StepKind.LeaderSuccession, StepKind.RecruitHeroesCount, StepKind.RecruitHeroDetail, StepKind.RecruitVeteranTopUp,
            StepKind.RecruitHenchmenCount, StepKind.RecruitHenchmenEquipment, StepKind.RecruitHenchmenNames, StepKind.HiredSwords,
            StepKind.EquipmentReallocation, StepKind.Recap,
        ], seen);
    }

    // --- Suivant, Précédent ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Next_BlockedStep_DoesNotAdvance()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.ExplorationRoll);
        wizard.Exploration.ExplorationDice[0].ManualRoll = "1";

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal(StepKind.ExplorationRoll, wizard.CurrentStepKind);
        Assert.Equal((null, "Jet requis avant de continuer."), (wizard.Exploration.ExplorationDice[0].RollError, wizard.Exploration.ExplorationDice[1].RollError));
    }

    /// <summary>Une vente vise une ligne précise de la réserve ou d'un guerrier : elle ne survit pas à Précédent.</summary>
    [Fact]
    public async Task Back_FromEquipmentTrading_ClearsSales()
    {
        _karl.Equipment.Add(new WarriorEquipment { Id = 1, Item = Sword, Quantity = 1 });
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.EquipmentTrading);
        _dialogs.Sell = lines => lines.Single().SelectedQuantity = 1;
        await wizard.Trading.AddSaleEquipmentCommand.ExecuteAsync(null);
        Assert.Equal(505, wizard.Trading.RemainingTreasury);

        await wizard.BackCommand.ExecuteAsync(null);

        Assert.Equal(StepKind.DismissWarriors, wizard.CurrentStepKind);
        Assert.Empty(wizard.Trading.PendingSales);
        Assert.Equal(500, wizard.Trading.RemainingTreasury);
    }

    [Fact]
    public async Task Back_OnTheFirstStep_StaysThere()
    {
        var wizard = await OpenAsync();

        await wizard.BackCommand.ExecuteAsync(null);

        Assert.Equal((StepKind.Result, 0), (wizard.CurrentStepKind, wizard.StepIndex));
    }

    [Fact]
    public async Task Next_OnTheRecap_StaysThere()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Recap);
        var index = wizard.StepIndex;

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal((StepKind.Recap, index), (wizard.CurrentStepKind, wizard.StepIndex));
    }

    /// <summary>Les liaisons de la page suivent ces annonces : l'étape n'est annoncée qu'une fois prête à être lue.</summary>
    [Fact]
    public async Task Next_AnnouncesTheStep_OnceReady()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Experience);
        var diceSeen = new List<(string Announced, int Dice)>();
        wizard.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(wizard.StepIndex) or nameof(wizard.CurrentStepKind))
                diceSeen.Add((e.PropertyName, wizard.Exploration.ExplorationDice.Count));
        };

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal(StepKind.ExplorationRoll, wizard.CurrentStepKind);
        Assert.Contains(diceSeen, s => s.Announced == nameof(wizard.StepIndex));
        Assert.Contains(diceSeen, s => s.Announced == nameof(wizard.CurrentStepKind));
        // Deux Héros debout et une victoire : trois dés.
        Assert.All(diceSeen, s => Assert.Equal(3, s.Dice));
    }

    /// <summary>La page reste la même d'une étape à l'autre : sans annonce, le blessé, la progression ou les boutons de l'étape précédente
    /// resteraient affichés.</summary>
    [Fact]
    public async Task Next_AnnouncesEverythingThePageShows()
    {
        var wizard = await OpenAsync();
        var announced = new HashSet<string?>();
        wizard.PropertyChanged += (_, e) => announced.Add(e.PropertyName);

        await wizard.NextCommand.ExecuteAsync(null);

        string[] shown =
        [
            nameof(wizard.StepIndex), nameof(wizard.CurrentStepKind), nameof(wizard.CurrentInjuryWarrior), nameof(wizard.CurrentPitFightOutcome),
            nameof(wizard.CurrentPitFightSubRoll), nameof(wizard.IsPitFightMainOccurrence), nameof(wizard.InjuryProgressLabel),
            nameof(wizard.CurrentAdvanceWarrior), nameof(wizard.CurrentAdvanceRolls), nameof(wizard.AdvanceProgressLabel),
            nameof(wizard.CurrentRecruitHeroSlot), nameof(wizard.RecruitHeroProgressLabel), nameof(wizard.DuelLeaderRow),
            nameof(wizard.CanGoBack), nameof(wizard.IsLastStep), nameof(wizard.PrimaryButtonText), nameof(wizard.PrimaryButtonCommand),
        ];
        Assert.Empty(shown.Except(announced));
    }

    /// <summary>La vue du Récapitulatif est gardée en mémoire : elle se relit une fois l'étape atteinte.</summary>
    [Fact]
    public async Task Recap_RereadOnArrival()
    {
        var wizard = await OpenAsync();
        var rereadOn = new List<StepKind>();
        wizard.Recap.PropertyChanged += (_, _) => rereadOn.Add(wizard.CurrentStepKind);

        await PlayToAsync(wizard, StepKind.Recap);

        Assert.Contains(StepKind.Recap, rereadOn);
    }

    // --- Étapes déjà passées qui disparaissent --------------------------------------------------------------------------

    /// <summary>Habits de soie du chef hors de combat : l'étape des objets à usage unique existe, jusqu'à ce que le chef meure plus loin.
    /// L'étape ouverte à ce moment-là ne change pas, et la suivante n'est pas sautée.</summary>
    private Decisions LeaderInSilkOutOfAction()
    {
        _karl.Equipment.Add(new WarriorEquipment { Id = 1, Item = Silk, Quantity = 1 });
        return new Decisions
        {
            [StepKind.OutOfAction] = w => RowOf(w, _karl).IsOutOfAction = true,
            [StepKind.Injury] = w => w.CurrentInjuryWarrior!.ManualRoll = "41",
            [StepKind.ExplorationRoll] = Required[StepKind.ExplorationRoll],
            [StepKind.AvailableVeterans] = Required[StepKind.AvailableVeterans],
        };
    }

    [Fact]
    public async Task LeaderKilledInDuel_AfterHisSingleUseStep_KeepsTheCurrentStep()
    {
        _personae.Add(Aenur);
        var wizard = await OpenAsync();
        var seen = await PlayToAsync(wizard, StepKind.PairEngagement, LeaderInSilkOutOfAction());
        Assert.Contains(StepKind.SingleUse, seen);

        var aenur = wizard.Mercenaries.ActiveFistfulOfCrownsEntries.Single();
        aenur.WantsToRecordCorruption = true;
        aenur.CorruptionAmount = "900";
        Assert.True(RowOf(wizard, _karl).IsDead);

        Assert.Equal(StepKind.PairEngagement, wizard.CurrentStepKind);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(StepKind.PairDuel, wizard.CurrentStepKind);
        // Duel gagné : le chef revient, et son étape déjà passée avec lui.
        wizard.Mercenaries.DuelEntries.Single().WonDuel = true;
        Assert.False(RowOf(wizard, _karl).IsDead);
        Assert.Equal(StepKind.PairDuel, wizard.CurrentStepKind);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(StepKind.DismissWarriors, wizard.CurrentStepKind);
    }

    [Fact]
    public async Task LeaderDevouredByThePit_AfterHisSingleUseStep_KeepsTheCurrentStep()
    {
        DoubleThreeGives(
            new ExplorationOutcome { SubRollMin = 1, SubRollMax = 1, Kind = ExplorationOutcomeKind.None, CausesDeath = true },
            new ExplorationOutcome { SubRollMin = 2, SubRollMax = 6, Kind = ExplorationOutcomeKind.None }).RequiresSentHero = true;
        var decisions = LeaderInSilkOutOfAction();
        decisions[StepKind.ExplorationRoll] = RollDoubleThree;
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.ExplorationResult, decisions);

        wizard.Exploration.SelectedSentHeroOption = wizard.Exploration.SentHeroOptions.Single(o => o.Hero?.Warrior == _karl);
        wizard.Exploration.ExplorationSubRoll = "1";
        Assert.True(RowOf(wizard, _karl).IsDead);

        Assert.Equal(StepKind.ExplorationResult, wizard.CurrentStepKind);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(StepKind.WyrdstoneSale, wizard.CurrentStepKind);
        await wizard.BackCommand.ExecuteAsync(null);
        Assert.Equal(StepKind.ExplorationResult, wizard.CurrentStepKind);
    }

    // --- Dépense plus tardive qu'« Une Poignée d'Or » ---------------------------------------------------------------------

    /// <summary>À l'étape Francs-Tireurs, après une corruption d'Aenur payée en or.</summary>
    private async Task<EndOfGameWizardViewModel> PlayToHiredSwordsAfterCorruptionAsync(int amount)
    {
        _hiredSwords.Add(Ogre);
        _personae.Add(Aenur);
        var wizard = await OpenAsync();
        var seen = await PlayToAsync(wizard, StepKind.HiredSwords, new Decisions
        {
            [StepKind.ExplorationRoll] = Required[StepKind.ExplorationRoll],
            [StepKind.AvailableVeterans] = Required[StepKind.AvailableVeterans],
            [StepKind.PairEngagement] = w =>
            {
                var aenur = w.Mercenaries.ActiveFistfulOfCrownsEntries.Single();
                aenur.WantsToRecordCorruption = true;
                aenur.CorruptionAmount = $"{amount}";
            },
        });
        Assert.DoesNotContain(StepKind.PairDuel, seen);
        return wizard;
    }

    /// <summary>La corruption reste payée en or : ni duel, ni saisie, ni chef tué, et l'étape ouverte garde sa place.</summary>
    private void AssertCorruptionStillPaidInGold(EndOfGameWizardViewModel wizard, int step)
    {
        Assert.False(wizard.Mercenaries.WantsDuel);
        Assert.False(wizard.Mercenaries.ActiveFistfulOfCrownsEntries.Single().WantsEquipmentSeizure);
        Assert.False(RowOf(wizard, _karl).IsDead);
        Assert.Equal((StepKind.HiredSwords, step), (wizard.CurrentStepKind, wizard.StepIndex));
    }

    [Fact]
    public async Task HireBeyondTheGoldLeftByACorruption_IsRefused()
    {
        var wizard = await PlayToHiredSwordsAfterCorruptionAsync(450);
        var step = wizard.StepIndex;

        wizard.Mercenaries.SelectedNewHiredSwordOption = wizard.Mercenaries.AvailableHiredSwordRecruitOptions[1];
        wizard.Mercenaries.NewHiredSwordName = "Brok";
        AssertCorruptionStillPaidInGold(wizard, step);
        await wizard.NextCommand.ExecuteAsync(null);

        AssertCorruptionStillPaidInGold(wizard, step);
        Assert.Equal("Pas assez d'or dans le trésor de la bande.", wizard.Mercenaries.NewHiredSwordAffordError);
        wizard.Mercenaries.SelectedNewHiredSwordOption = wizard.Mercenaries.AvailableHiredSwordRecruitOptions[0];
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal((StepKind.EquipmentReallocation, step + 1), (wizard.CurrentStepKind, wizard.StepIndex));
    }

    [Fact]
    public async Task UpkeepBeyondTheGoldLeftByACorruption_IsRefused()
    {
        _warriors.Add(new Warrior { Id = 12, Name = "Grom", HiredSwordId = Ogre.Id });
        var wizard = await PlayToHiredSwordsAfterCorruptionAsync(490);
        var step = wizard.StepIndex;
        var grom = wizard.Mercenaries.LivingHiredSwordUpkeepEntries.Single();

        grom.SelectedChoiceLabel = "Payer";
        AssertCorruptionStillPaidInGold(wizard, step);
        await wizard.NextCommand.ExecuteAsync(null);

        AssertCorruptionStillPaidInGold(wizard, step);
        Assert.Equal("Pas assez d'or dans le trésor de la bande.", grom.ChoiceError);
        grom.SelectedChoiceLabel = grom.ChoiceLabels[2];
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal((StepKind.EquipmentReallocation, step + 1), (wizard.CurrentStepKind, wizard.StepIndex));
    }

    // --- Chargement -----------------------------------------------------------------------------------------------------

    /// <summary>La page est liée avant la fin du chargement : elle ne voit les guerriers que par cette annonce.</summary>
    [Fact]
    public async Task Initialize_AnnouncesTheWarriors()
    {
        var wizard = Create();
        int? lastSeen = null;
        wizard.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(wizard.WarriorRows)) lastSeen = wizard.WarriorRows.Count;
        };
        Assert.Empty(wizard.WarriorRows);

        await wizard.InitializeAsync(_warband.Id);

        Assert.Equal(3, lastSeen);
        Assert.Equal("Les Loups", wizard.HeaderSubtitle);
    }

    [Fact]
    public async Task Initialize_DeletedWarband_StaysEmpty()
    {
        var wizard = Create();

        await wizard.InitializeAsync(99);

        Assert.Empty(wizard.WarriorRows);
        Assert.Equal("", wizard.HeaderSubtitle);
    }

    // --- Étape courante -------------------------------------------------------------------------------------------------

    /// <summary>Deux blessés, dont Otto deux fois aux Fosses par ses Blessures multiples : chaque étape dit de qui et de quoi elle
    /// parle.</summary>
    [Fact]
    public async Task InjurySteps_NameTheirWarriorAndFight()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.OutOfAction);
        RowOf(wizard, _karl).IsOutOfAction = true;
        RowOf(wizard, _otto).IsOutOfAction = true;

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(("Karl", "Blessé 1/2"), (wizard.CurrentInjuryWarrior!.Name, wizard.InjuryProgressLabel));
        wizard.CurrentInjuryWarrior.ManualRoll = "41";

        await wizard.NextCommand.ExecuteAsync(null);
        var otto = wizard.CurrentInjuryWarrior!;
        Assert.Equal(("Otto", "Blessé 2/2"), (otto.Name, wizard.InjuryProgressLabel));
        otto.ManualRoll = "65";

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal((StepKind.PitFight, true), (wizard.CurrentStepKind, wizard.IsPitFightMainOccurrence));
        Assert.Same(otto, wizard.CurrentPitFightOutcome);
        Assert.Null(wizard.CurrentPitFightSubRoll);

        await wizard.BackCommand.ExecuteAsync(null);
        otto.ManualRoll = "16";
        otto.MultipleInjuryCountRoll = "2";
        otto.MultipleInjuryRolls[0].ManualRoll = "41";
        otto.MultipleInjuryRolls[1].ManualRoll = "65";
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal((StepKind.PitFight, false), (wizard.CurrentStepKind, wizard.IsPitFightMainOccurrence));
        Assert.Same(otto.MultipleInjuryRolls[1], wizard.CurrentPitFightOutcome);
        Assert.Same(otto.MultipleInjuryRolls[1], wizard.CurrentPitFightSubRoll);
    }

    /// <summary>Le second passage Progression de Karl, après l'Exploration, a ses propres jets et son propre compte.</summary>
    [Fact]
    public async Task AdvanceSteps_BattleThenExploration()
    {
        DoubleThreeGives(new ExplorationOutcome { Kind = ExplorationOutcomeKind.None, GrantsLeaderExperience = 4 });
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Experience);
        RowOf(wizard, _karl).ExperienceGainedText = "4";
        RowOf(wizard, _otto).ExperienceGainedText = "4";

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(("Karl", "Progression 1/2"), (wizard.CurrentAdvanceWarrior!.Name, wizard.AdvanceProgressLabel));
        Assert.Same(RowOf(wizard, _karl).AdvanceRolls, wizard.CurrentAdvanceRolls);
        ChooseWeaponSkill(wizard.CurrentAdvanceRolls!.Single());

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(("Otto", "Progression 2/2"), (wizard.CurrentAdvanceWarrior!.Name, wizard.AdvanceProgressLabel));
        foreach (var advance in wizard.CurrentAdvanceRolls!) ChooseWeaponSkill(advance);

        await wizard.NextCommand.ExecuteAsync(null);
        wizard.Exploration.ExplorationDice[0].ManualRoll = "3";
        wizard.Exploration.ExplorationDice[1].ManualRoll = "3";
        wizard.Exploration.ExplorationDice[2].ManualRoll = "1";
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(StepKind.ExplorationResult, wizard.CurrentStepKind);
        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal((StepKind.Advance, "Karl", "Progression 1/1"), (wizard.CurrentStepKind, wizard.CurrentAdvanceWarrior!.Name, wizard.AdvanceProgressLabel));
        Assert.Same(RowOf(wizard, _karl).ExplorationAdvanceRolls, wizard.CurrentAdvanceRolls);
    }

    [Fact]
    public async Task RecruitHeroSteps_OnePerHero()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.RecruitHeroesCount);
        Assert.Equal((null, ""), (wizard.CurrentRecruitHeroSlot, wizard.RecruitHeroProgressLabel));
        var champions = wizard.Recruitment.HeroRecruitRows.Single(r => r.Name == "Champion");
        wizard.Recruitment.IncrementRecruitCommand.Execute(champions);
        wizard.Recruitment.IncrementRecruitCommand.Execute(champions);

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal("Héros 1/2", wizard.RecruitHeroProgressLabel);
        wizard.CurrentRecruitHeroSlot!.Name = "Hans";
        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal((StepKind.RecruitHeroDetail, "Héros 2/2"), (wizard.CurrentStepKind, wizard.RecruitHeroProgressLabel));
        Assert.NotEqual("Hans", wizard.CurrentRecruitHeroSlot!.Name);
    }

    /// <summary>Trop d'armes : un message en quittant l'étape, jamais un blocage.</summary>
    [Fact]
    public async Task Next_RecruitOverWeaponLimit_WarnsThenAdvances()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.RecruitHeroesCount);
        wizard.Recruitment.IncrementRecruitCommand.Execute(wizard.Recruitment.HeroRecruitRows.Single(r => r.Name == "Champion"));
        await wizard.NextCommand.ExecuteAsync(null);
        wizard.CurrentRecruitHeroSlot!.Name = "Hans";
        for (var i = 0; i < 3; i++) wizard.CurrentRecruitHeroSlot.Equipment.Add(new EquipmentPick(Sword, null));

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal("Limite d'armes dépassée", _dialogs.InfoMessages.Single().Title);
        Assert.StartsWith("Hans dépasse", _dialogs.InfoMessages.Single().Message);
        Assert.Equal(StepKind.RecruitVeteranTopUp, wizard.CurrentStepKind);
    }

    /// <summary>Un déplacement vise un objet précis : il ne survit pas à Précédent.</summary>
    [Fact]
    public async Task Back_FromReallocation_PutsTheEquipmentBack()
    {
        _karl.Equipment.Add(new WarriorEquipment { Id = 1, Item = Sword, Quantity = 1 });
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.EquipmentReallocation);
        _dialogs.ActionSheetChoice = names => names.ToList().IndexOf("Otto");
        await wizard.Trading.MoveReallocationItemCommand.ExecuteAsync(wizard.Trading.ReallocationCarriers.Single(c => c.Name == "Karl").Items.Single());
        Assert.Empty(_karl.Equipment);

        await wizard.BackCommand.ExecuteAsync(null);

        Assert.Equal("Épée", _karl.Equipment.Single().Item.Name);
        Assert.Empty(_otto.Equipment);
    }

    /// <summary>La fiche d'un groupe, ouverte au récapitulatif, montre ce que Réallouer lui a donné.</summary>
    [Fact]
    public async Task GroupSheet_ShowsWhatReallocationGave()
    {
        _karl.Equipment.Add(new WarriorEquipment { Id = 1, Item = Sword, Quantity = 3 });
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.EquipmentReallocation);
        _dialogs.ActionSheetChoice = names => names.ToList().IndexOf("Gardes ×3");
        await wizard.Trading.MoveReallocationItemCommand.ExecuteAsync(wizard.Trading.ReallocationCarriers.Single(c => c.Name == "Karl").Items.Single());

        var guards = RowOf(wizard, _guards);
        await wizard.ShowWarriorRecapCommand.ExecuteAsync(guards);

        var sheet = Assert.IsType<(Warrior, string, IReadOnlyList<SpecialRuleChip>, IReadOnlyList<WarriorEquipment>)>(Assert.Single(_dialogs.ShownSheets));
        Assert.Equal([("Épée", 1)], sheet.Item4.Select(e => (e.Item.Name, e.Quantity)));
    }

    // --- D'une étape à l'autre ------------------------------------------------------------------------------------------

    /// <summary>Un Homme de main promu à l'étape Progression compte aussitôt comme Héros : un dé d'Exploration et une recherche d'objet
    /// rare. Revenir changer le jet les retire.</summary>
    [Fact]
    public async Task Promotion_CountsAsAHeroOnTheNextSteps_UntilUndone()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Experience);
        RowOf(wizard, _guards).ExperienceGainedText = "3";
        await wizard.NextCommand.ExecuteAsync(null);
        var promotion = wizard.CurrentAdvanceRolls!.Single();
        promotion.ManualRoll = "10";
        promotion.PromotedWarriorName = "Hans";
        promotion.SelectedPromotionCategoryLabel1 = promotion.SkillCategoryOptions[0];
        promotion.SelectedPromotionCategoryLabel2 = promotion.SkillCategoryOptions[1];
        ChooseWeaponSkill(promotion.NestedHeroRoll!);
        promotion.NestedHenchmanRoll!.ManualRoll = "2";

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal((StepKind.ExplorationRoll, 4), (wizard.CurrentStepKind, wizard.Exploration.ExplorationDice.Count));
        Assert.Equal(["Karl", "Otto", "Hans"], wizard.Trading.RareItemSearchEntries.Select(e => e.HeroName));

        await wizard.BackCommand.ExecuteAsync(null);
        promotion.ManualRoll = "2";
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal((StepKind.ExplorationRoll, 3), (wizard.CurrentStepKind, wizard.Exploration.ExplorationDice.Count));
        Assert.Equal(["Karl", "Otto"], wizard.Trading.RareItemSearchEntries.Select(e => e.HeroName));
    }

    /// <summary>Otto rate le test du Puits : Indisponible dès le résultat saisi, et plus si le jet change.</summary>
    [Fact]
    public async Task FailedWell_MakesTheHeroUnavailable_UntilUndone()
    {
        DoubleThreeGives(new ExplorationOutcome { StatTestPass = false, Kind = ExplorationOutcomeKind.None, CausesSickness = true }).StatTestField = ExplorationStatField.Toughness;
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.ExplorationRoll);
        wizard.Exploration.ExplorationDice[0].ManualRoll = "3";
        wizard.Exploration.ExplorationDice[1].ManualRoll = "3";
        wizard.Exploration.ExplorationDice[2].ManualRoll = "1";
        await wizard.NextCommand.ExecuteAsync(null);

        wizard.Exploration.SelectedStatTestHeroOption = wizard.Exploration.StatTestHeroOptions.Single(o => o.Hero?.Warrior == _otto);
        wizard.Exploration.StatTestRoll = "6";
        Assert.True(RowOf(wizard, _otto).IsSickenedByExploration);

        wizard.Exploration.StatTestRoll = "1";
        Assert.False(RowOf(wizard, _otto).IsSickenedByExploration);
    }

    /// <summary>Un achat du Commerce change le solde que montre le Recrutement.</summary>
    [Fact]
    public async Task Purchase_RefreshesTheTreasuryOfRecruitment()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.EquipmentTrading);
        var recruitment = new PropertyChangedLog(wizard.Recruitment);
        _dialogs.PickedEquipment = () => [Sword];

        await wizard.Trading.AddReserveEquipmentCommand.ExecuteAsync(null);

        Assert.Equal(490, wizard.Trading.RemainingTreasury);
        Assert.True(recruitment.Raised(nameof(wizard.Recruitment.RecruitmentTreasuryDisplay)));
    }

    /// <summary>Les pierres du scénario et les recrues changent ce que montrent la Vente de pierre magique et Réallouer.</summary>
    [Fact]
    public async Task ScenarioShardsAndRecruits_RefreshTheStepsThatShowThem()
    {
        var wizard = await OpenAsync();
        var exploration = new PropertyChangedLog(wizard.Exploration);
        var trading = new PropertyChangedLog(wizard.Trading);

        wizard.Result.ScenarioWyrdstoneText = "2";
        wizard.Recruitment.IncrementRecruitCommand.Execute(wizard.Recruitment.HeroRecruitRows.Single(r => r.Name == "Champion"));

        Assert.Equal(2, wizard.Exploration.MaxShardsToSell);
        Assert.True(exploration.Raised(nameof(wizard.Exploration.MaxShardsToSell)));
        Assert.Equal(["Réserve", "Karl", "Otto", "Champion", "Gardes"], wizard.Trading.ReallocationCarriers.Select(c => c.Name));
        Assert.True(trading.Raised(nameof(wizard.Trading.ReallocationCarriers)));
    }

    /// <summary>Le personnage que la bande vient d'engager ne se voit plus proposer d'être corrompu : son étape disparaît.</summary>
    [Fact]
    public async Task PersonaRecruitedThisGame_NoCorruptionOffered()
    {
        _personae.Add(Aenur);
        var decisions = new Decisions
        {
            [StepKind.ExplorationRoll] = Required[StepKind.ExplorationRoll],
            [StepKind.AvailableVeterans] = Required[StepKind.AvailableVeterans],
        };
        Assert.Contains(StepKind.PairEngagement, await PlayToAsync(await OpenAsync(), StepKind.Recap, decisions));

        decisions[StepKind.RareItems] = w =>
        {
            var search = w.Trading.RareItemSearchEntries[0];
            search.SetSearchModeCommand.Execute(true);
            search.SelectedCharacter = Aenur;
            search.CharacterRoll = "1";
        };
        Assert.DoesNotContain(StepKind.PairEngagement, await PlayToAsync(await OpenAsync(), StepKind.Recap, decisions));
    }

    /// <summary>Le type de guerrier d'une autre bande ne se lit pas : l'échec est noté, le résultat reste utilisable.</summary>
    [Fact]
    public async Task ExplorationArchetypeUnreadable_ReportedToThePlayer()
    {
        _findArchetype = (_, _) => throw new InvalidOperationException("base illisible");
        DoubleThreeGives(
            new ExplorationOutcome { Kind = ExplorationOutcomeKind.None },
            new ExplorationOutcome
            {
                Kind = ExplorationOutcomeKind.None,
                RestrictedToWarbandArchetypeOfficialIds = ["warband.undead"],
                GrantsFreeHenchmanArchetypeOfficialId = "warrior.undead.zombie",
            }).RollsIndependently = true;
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.ExplorationRoll);
        wizard.Exploration.ExplorationDice[0].ManualRoll = "3";
        wizard.Exploration.ExplorationDice[1].ManualRoll = "3";
        wizard.Exploration.ExplorationDice[2].ManualRoll = "1";

        await wizard.NextCommand.ExecuteAsync(null);
        wizard.Exploration.SelectedWarbandBranch = wizard.Exploration.WarbandBranchOptions.Single(o => o.Outcome.GrantsFreeHenchmanArchetypeOfficialId is not null);

        Assert.Equal("base illisible", _errors.Logged.Single().Message);
        Assert.Null(wizard.Exploration.ResolvedFreeHenchman);
    }

    /// <summary>Changer de langue en cours de partie : l'étape suivante et les boutons suivent.</summary>
    [Fact]
    public async Task LanguageChangedDuringTheGame_TextsFollow()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.OutOfAction);
        RowOf(wizard, _otto).IsOutOfAction = true;
        AppText.Instance.Language = "en";

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal(("Injured 1/1", "Next"), (wizard.InjuryProgressLabel, wizard.PrimaryButtonText));
        await PlayToAsync(wizard, StepKind.Recap, new Decisions
        {
            [StepKind.Injury] = w => w.CurrentInjuryWarrior!.ManualRoll = "41",
            [StepKind.ExplorationRoll] = Required[StepKind.ExplorationRoll],
            [StepKind.AvailableVeterans] = Required[StepKind.AvailableVeterans],
        });
        Assert.Equal("Save", wizard.PrimaryButtonText);
    }

    // --- Partie connectée -----------------------------------------------------------------------------------------------

    private void StartConnectedGame()
    {
        _connected.IsActive = true;
        _connected.LocalPlayerId = "me";
        _connected.Players = [new ConnectedPlayer("me", "Cyril", "Les Loups"), new ConnectedPlayer("marc", "Marc", "Les Rats")];
    }

    private static Capture CapturedSkaven(CaptureStatus status, int? amount) =>
        new("c1", "marc", "me", "Skritt", "Vermine", "Les Rats", status, amount, null);

    /// <summary>La rançon de Marc arrive alors que le joueur a dépassé l'étape des prisonniers : l'or entre aussitôt, l'étape ouverte ne
    /// change pas.</summary>
    [Fact]
    public async Task ConnectedMessage_ReceivedAwayFromItsStep_CountsAtOnce()
    {
        StartConnectedGame();
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Experience);

        _connected.Captures.Add(CapturedSkaven(CaptureStatus.Accepted, 50));
        _connected.RaiseChanged();

        Assert.Equal((StepKind.Experience, 550), (wizard.CurrentStepKind, wizard.Trading.RemainingTreasury));
        await wizard.BackCommand.ExecuteAsync(null);
        Assert.Equal((StepKind.Captives, "Skritt"), (wizard.CurrentStepKind, wizard.Injuries.ConnectedCaptives.Single().Title));
    }

    [Fact]
    public async Task ConnectedGameEnded_TellsWhy()
    {
        StartConnectedGame();
        await OpenAsync();

        _connected.RaiseEnded(LobbyCloseReason.HostClosed);

        Assert.Equal(("Partie connectée", "L'hôte a fermé la partie."), _dialogs.InfoMessages.Single());
    }

    [Fact]
    public async Task ConnectedGameEnded_WithCaptures_SaysTheyGoToTheTable()
    {
        StartConnectedGame();
        _connected.Captures.Add(CapturedSkaven(CaptureStatus.Manual, null));
        await OpenAsync();

        _connected.RaiseEnded(LobbyCloseReason.HostClosed);

        Assert.Equal("L'hôte a fermé la partie. Les échanges de captifs encore en cours se décident désormais à la table.",
            _dialogs.InfoMessages.Single().Message);
    }

    /// <summary>Le message du joueur retiré dit déjà que ses échanges se règlent à la table.</summary>
    [Fact]
    public async Task ConnectedGameEnded_RemovedWithCaptures_TableSaidOnce()
    {
        StartConnectedGame();
        _connected.Captures.Add(CapturedSkaven(CaptureStatus.Manual, null));
        await OpenAsync();

        _connected.RaiseEnded(LobbyCloseReason.Removed);

        Assert.Equal("L'hôte vous a retiré de la partie. Vos échanges se règlent à la table.", _dialogs.InfoMessages.Single().Message);
    }

    /// <summary>La partie connectée d'une autre bande ne regarde pas cette Fin de partie.</summary>
    [Fact]
    public async Task ConnectedGameEnded_NotThisWarband_NoMessage()
    {
        await OpenAsync();

        _connected.RaiseEnded(LobbyCloseReason.HostClosed);

        Assert.Empty(_dialogs.InfoMessages);
    }

    /// <summary>La partie connectée survit à l'assistant : fermé, il ne l'écoute plus.</summary>
    [Fact]
    public async Task ClosedWizard_NoLongerListensToTheConnectedGame()
    {
        StartConnectedGame();
        var wizard = await OpenAsync();
        Assert.True(_connected.ChangedSubscribers > 0);
        // Un seul message par fermeture : la session vide d'avant le chargement n'écoute plus.
        Assert.Equal(1, _connected.EndedSubscribers);

        await wizard.ExitCommand.ExecuteAsync(null);

        Assert.Equal((0, 0), (_connected.ChangedSubscribers, _connected.EndedSubscribers));
    }

    // --- Bande entièrement Indisponible --------------------------------------------------------------------------------

    /// <summary>Personne n'a pu jouer la bataille : la Fin de partie se joue quand même, elle décompte les absences.</summary>
    [Fact]
    public async Task EveryoneUnavailable_PlaysThroughToTheEnd()
    {
        foreach (var warrior in _warriors) (warrior.Status, warrior.SickGamesRemaining) = (WarriorStatus.Sick, 1);
        var wizard = await OpenAsync();
        Assert.Empty(wizard.WarriorRows);

        await PlayToAsync(wizard, StepKind.Recap);
        await wizard.FinishCommand.ExecuteAsync(null);

        Assert.All(wizard.FinalDraft.Warriors, w => Assert.Equal(WarriorStatus.Active, w.Status));
        Assert.Equal(["Fermeture", "Partie enregistrée"], _dialogs.Screens);
        Assert.Empty(_errors.Logged);
    }

    // --- Or manquant à Terminer ----------------------------------------------------------------------------------------

    /// <summary>Marc retire un captif dont la rançon est déjà dépensée : Terminer n'enregistre pas une trésorerie négative, il ramène
    /// à la dernière étape que le solde bloque, d'où Précédent atteint l'achat à défaire.</summary>
    [Fact]
    public async Task Finish_RansomWithdrawnAfterBeingSpent_BackToTheSpendingSteps()
    {
        StartConnectedGame();
        CaptiveBecomes(CaptureStatus.Accepted, 100);
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Recap, new Decisions
        {
            [StepKind.EquipmentTrading] = w =>
            {
                _dialogs.PickedEquipment = () => [Tome, Tome, Tome];
                w.Trading.AddReserveEquipmentCommand.Execute(null);
            },
        });
        _connected.Captures.Clear();
        _connected.RaiseChanged();
        Assert.Equal(-100, wizard.Trading.RemainingTreasury);

        await wizard.FinishCommand.ExecuteAsync(null);

        Assert.Equal((StepKind.RecruitVeteranTopUp, true), (wizard.CurrentStepKind, wizard.Recruitment.IsTreasuryBlocked));
        Assert.Empty(_dialogs.Screens);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(StepKind.RecruitVeteranTopUp, wizard.CurrentStepKind);

        while (wizard.CurrentStepKind != StepKind.EquipmentTrading) await wizard.BackCommand.ExecuteAsync(null);
        wizard.Trading.RemoveReserveEquipmentCommand.Execute(wizard.Trading.PurchasedReserveItems[0]);
        await PlayToAsync(wizard, StepKind.Recap);
        await wizard.FinishCommand.ExecuteAsync(null);

        Assert.Equal(100, wizard.FinalDraft.Treasury);
        Assert.Equal(["Fermeture", "Partie enregistrée"], _dialogs.Screens);
    }

    // --- Captif arrivé après son étape ----------------------------------------------------------------------------------

    private void CaptiveBecomes(CaptureStatus status, int? amount = null)
    {
        _connected.Captures.Clear();
        _connected.Captures.Add(CapturedSkaven(status, amount));
        _connected.RaiseChanged();
    }

    /// <summary>Le joueur donne l'épée de Karl à Otto à l'étape Réallouer, atteint le récapitulatif et appuie sur Terminer alors que
    /// Marc vient de déclarer Skritt capturé.</summary>
    private async Task<EndOfGameWizardViewModel> FinishWithAnUnsettledCaptiveAsync(Decisions? decisions = null)
    {
        StartConnectedGame();
        _karl.Equipment.Add(new WarriorEquipment { Id = 1, Item = Sword, Quantity = 1 });
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.EquipmentReallocation, decisions);
        _dialogs.ActionSheetChoice = names => names.ToList().IndexOf("Otto");
        await wizard.Trading.MoveReallocationItemCommand.ExecuteAsync(wizard.Trading.ReallocationCarriers.Single(c => c.Name == "Karl").Items.Single());
        await PlayToAsync(wizard, StepKind.Recap);
        CaptiveBecomes(CaptureStatus.AwaitingOffer);
        await wizard.FinishCommand.ExecuteAsync(null);
        return wizard;
    }

    private static int SwordsOf(EndOfGameWizardViewModel wizard, Warrior warrior) =>
        wizard.FinalDraft.Warriors.Single(w => w.WarriorId == warrior.Id).Equipment.Count(line => line.ItemId == Sword.Id);

    /// <summary>Offre à faire, réponse attendue ou sort à choisir : Terminer n'enregistre rien et ramène aux Prisonniers ennemis.</summary>
    [Theory]
    [InlineData(CaptureStatus.AwaitingOffer, "Proposez une rançon, ou décidez à la table.", null)]
    [InlineData(CaptureStatus.Offered, "En attente de la réponse à votre proposition.", null)]
    [InlineData(CaptureStatus.Refused, null, "Choix requis avant de continuer.")]
    public async Task Finish_ConnectedCaptiveUnsettled_BackToTheCaptivesStep(CaptureStatus status, string? error, string? fateError)
    {
        StartConnectedGame();
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Recap);
        CaptiveBecomes(status, 50);

        await wizard.FinishCommand.ExecuteAsync(null);

        Assert.Equal((StepKind.Captives, false), (wizard.CurrentStepKind, wizard.IsLastStep));
        var row = wizard.Injuries.ConnectedCaptives.Single();
        Assert.Equal((error, fateError), (row.Error, row.RefusedFate.FateError));
        Assert.Empty(_dialogs.Screens);
    }

    [Theory]
    [InlineData(CaptureStatus.Accepted, 550)]
    [InlineData(CaptureStatus.Manual, 500)]
    public async Task Finish_CaptiveSettledAfterwards_NextReturnsToTheRecap_EntriesKept(CaptureStatus settled, int treasury)
    {
        var wizard = await FinishWithAnUnsettledCaptiveAsync();
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(StepKind.Captives, wizard.CurrentStepKind);

        CaptiveBecomes(settled, 50);
        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal((StepKind.Recap, treasury), (wizard.CurrentStepKind, wizard.Trading.RemainingTreasury));
        Assert.Equal((0, 1), (SwordsOf(wizard, _karl), SwordsOf(wizard, _otto)));
        await wizard.FinishCommand.ExecuteAsync(null);
        Assert.Equal(["Fermeture", "Partie enregistrée"], _dialogs.Screens);
    }

    /// <summary>Échange passé à la table par l'autre joueur après l'étape : Terminer le rappelle une fois.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Finish_CaptiveMovedToTheTableAfterItsStep_IsRecalled(bool saves)
    {
        StartConnectedGame();
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Recap);
        CaptiveBecomes(CaptureStatus.Manual);
        _dialogs.Confirms = saves;

        await wizard.FinishCommand.ExecuteAsync(null);

        var asked = Assert.Single(_dialogs.Confirmations);
        Assert.Contains("Skritt", asked.Message);
        Assert.False(asked.Destructive);
        if (saves)
        {
            Assert.Equal(["Confirmation", "Fermeture", "Partie enregistrée"], _dialogs.Screens);
            return;
        }
        Assert.Equal((StepKind.Captives, "Confirmation"), (wizard.CurrentStepKind, _dialogs.Screens.Single()));

        // Issue notée, ou volontairement laissée vide : plus de question.
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(StepKind.Recap, wizard.CurrentStepKind);
        await wizard.FinishCommand.ExecuteAsync(null);
        Assert.Single(_dialogs.Confirmations);
        Assert.Contains("Partie enregistrée", _dialogs.Screens);
    }

    /// <summary>Remonter plus haut que les Prisonniers annule les déplacements, comme Précédent étape par étape.</summary>
    [Fact]
    public async Task Finish_BroughtBackThenBack_ReallocationUndone()
    {
        var wizard = await FinishWithAnUnsettledCaptiveAsync();

        await wizard.BackCommand.ExecuteAsync(null);

        Assert.Equal(StepKind.OutOfAction, wizard.CurrentStepKind);
        Assert.Equal((1, 0), (SwordsOf(wizard, _karl), SwordsOf(wizard, _otto)));

        // Et la suite se rejoue étape par étape.
        CaptiveBecomes(CaptureStatus.Manual);
        await PlayToAsync(wizard, StepKind.Experience);
    }

    /// <summary>L'or d'un prisonnier retiré manque aux achats : Suivant s'arrête à l'étape qui bloque, sans les déplacements faits après
    /// elle.</summary>
    [Fact]
    public async Task Finish_BroughtBackThenGoldMissing_NextStopsAtTheBlockedStep()
    {
        var wizard = await FinishWithAnUnsettledCaptiveAsync(new Decisions
        {
            [StepKind.Captives] = w =>
            {
                w.Injuries.HasCapturedEnemies = true;
                w.Injuries.CapturedEnemies[0].SelectedFateLabel = AppText.Instance["CapturedEnemyFateRansomed"];
                w.Injuries.CapturedEnemies[0].GoldAmount = "100";
            },
            [StepKind.EquipmentTrading] = w =>
            {
                _dialogs.PickedEquipment = () => [Tome, Tome, Tome];
                w.Trading.AddReserveEquipmentCommand.Execute(null);
            },
        });

        wizard.Injuries.HasCapturedEnemies = false;
        CaptiveBecomes(CaptureStatus.Manual);
        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal((StepKind.EquipmentTrading, -100), (wizard.CurrentStepKind, wizard.Trading.RemainingTreasury));
        Assert.Equal((1, 0), (SwordsOf(wizard, _karl), SwordsOf(wizard, _otto)));
    }

    // --- Sortie et enregistrement ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Exit_NothingEntered_ClosesWithoutAsking()
    {
        var wizard = await OpenAsync();

        await wizard.ExitCommand.ExecuteAsync(null);

        Assert.Equal(["Fermeture"], _dialogs.Screens);
    }

    [Theory]
    [InlineData(true, new[] { "Confirmation", "Fermeture" })]
    [InlineData(false, new[] { "Confirmation" })]
    public async Task Exit_PastTheFirstStep_AsksFirst(bool confirms, string[] screens)
    {
        _dialogs.Confirms = confirms;
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.ScenarioRewards);

        await wizard.ExitCommand.ExecuteAsync(null);

        Assert.Equal(screens, _dialogs.Screens);
        Assert.Equal(("Abandonner cette Fin de Partie ?", "Rien n'est encore enregistré. Quitter maintenant annule toute la saisie de ce wizard.",
            "Abandonner", "Continuer", true), _dialogs.Confirmations.Single());
    }

    /// <summary>Fin de partie enregistrée, partie connectée reprise ou non : le lobby n'a plus rien à reprendre pour cette bande.</summary>
    [Fact]
    public async Task Finish_Saved_TellsTheConnectedGame()
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Recap);
        Assert.Equal(0, _connected.SavedGames);

        await wizard.FinishCommand.ExecuteAsync(null);

        Assert.Equal(1, _connected.SavedGames);
    }

    /// <summary>Rien n'est enregistré (sortie, ou échec) : la partie connectée reste à reprendre.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NothingSaved_ConnectedGameNotTold(bool failsToSave)
    {
        var wizard = await OpenAsync();
        await PlayToAsync(wizard, StepKind.Recap);

        if (failsToSave)
        {
            _saves.Recorder.Throws(nameof(IWarbandService.RunInTransactionAsync), new InvalidOperationException("base illisible"));
            await wizard.FinishCommand.ExecuteAsync(null);
            Assert.Equal("base illisible", _errors.Logged.Single().Message);
        }
        else
        {
            await wizard.ExitCommand.ExecuteAsync(null);
        }

        Assert.Contains("Fermeture", _dialogs.Screens);
        Assert.Equal(0, _connected.SavedGames);
    }

    /// <summary>La bande n'existe plus : rien à enregistrer.</summary>
    [Fact]
    public async Task Finish_NoWarband_DoesNothing()
    {
        await Create().FinishCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Screens);
    }

    // --- Fiches ouvertes par les puces ----------------------------------------------------------------------------------

    [Fact]
    public async Task EquipmentChips_OpenWhatTheyShow()
    {
        var gromril = new SpecialRule { Id = 50, Name = "Gromril" };
        var blessing = new SpecialRule { Id = 51, Name = "Bénie" };
        var carried = new WarriorEquipment { Item = Sword, MaterialRule = gromril, BlessingRule = blessing, FoundValueOverride = 12 };
        var wizard = await OpenAsync();

        await wizard.ShowScenarioItemDetailCommand.ExecuteAsync(new EquipmentPick(Sword, gromril));
        await wizard.ShowPitFighterEquipmentDetailCommand.ExecuteAsync(Silk);
        await wizard.ShowDuelEquipmentDetailCommand.ExecuteAsync(new EquipmentQuantityChip { Item = Shade, Quantity = 1 });
        await wizard.ShowExplorationItemDetailCommand.ExecuteAsync(new WarbandEquipment { Item = Tome, MaterialRule = gromril, FoundValueOverride = 30 });
        await wizard.ShowBlessedWeaponDetailCommand.ExecuteAsync(carried);
        await wizard.ShowInjuryEquipmentDetailCommand.ExecuteAsync(carried);

        Assert.Equal([(Sword, gromril), (Silk, null), (Shade, null)], _dialogs.ShownPlainDetails);
        Assert.Equal([(Tome, gromril, 30, null), (Sword, gromril, null, blessing), (Sword, gromril, 12, blessing)], _dialogs.ShownFullDetails);
    }

    [Fact]
    public async Task OtherChips_OpenWhatTheyShow()
    {
        var rule = new SpecialRule { Id = 60, Name = "Chef" };
        var skill = new Skill { Id = 61, Name = "Esquive" };
        var spell = new Spell { Id = 62, Name = "Marteau" };
        var rats = new WarbandArchetype { Id = 63, Name = "Skavens" };
        var wizard = await OpenAsync();
        var karl = RowOf(wizard, _karl);

        await wizard.ShowWarriorRecapCommand.ExecuteAsync(karl);
        await wizard.ShowWarriorSpecialRuleDetailCommand.ExecuteAsync(new SpecialRuleChip { Item = rule, Name = "Chef" });
        await wizard.ShowFreeHenchmanDetailCommand.ExecuteAsync(Guard);
        await wizard.ShowFreeHiredSwordDetailCommand.ExecuteAsync(Ogre);
        await wizard.ShowHatredArchetypeDetailCommand.ExecuteAsync(rats);
        await wizard.ShowInjuryBranchSpecialRuleDetailCommand.ExecuteAsync(rule);
        await wizard.ShowInjurySkillDetailCommand.ExecuteAsync(new WarriorSkill { Item = skill });
        await wizard.ShowPitFighterSpecialRuleDetailCommand.ExecuteAsync(rule);
        await wizard.ShowSkillDetailCommand.ExecuteAsync(skill);
        await wizard.ShowSpellDetailCommand.ExecuteAsync(spell);
        await wizard.ShowDuelSkillDetailCommand.ExecuteAsync(skill);
        await wizard.ShowDuelSpecialRuleDetailCommand.ExecuteAsync(rule);

        Assert.Equal([(_karl, "Type", karl.SpecialRules, (IReadOnlyList<WarriorEquipment>)_karl.Equipment), rule, Guard, Ogre, rats, rule, skill, rule, skill, spell, skill, rule], _dialogs.ShownSheets);
    }
}

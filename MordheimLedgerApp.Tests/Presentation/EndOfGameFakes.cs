using MordheimLedgerApp.Core.Lobby;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Guerriers engagés donnés par le test ; morts posés à la main.</summary>
internal sealed class FakeMercenaryRoster(List<Warrior> engaged) : IMercenaryRoster
{
    public HashSet<Warrior> Dead { get; } = new();

    public IReadOnlyList<Warrior> EngagedWarriors => engaged;

    public bool IsDead(Warrior warrior) => Dead.Contains(warrior);

    public bool IsDeadBeforeDuel(Warrior warrior) => Dead.Contains(warrior);
}

/// <summary>Guerriers donnés par le test ; hors de combat et morts posés à la main.</summary>
internal sealed class FakeResultRoster : IResultRoster
{
    public List<Warrior> Warriors { get; } = new();

    public HashSet<Warrior> OutOfAction { get; } = new();

    public HashSet<Warrior> Dead { get; } = new();

    public IReadOnlyList<Warrior> ActiveWarriors => Warriors;

    public bool IsOutOfAction(Warrior warrior) => OutOfAction.Contains(warrior);

    public bool IsDead(Warrior warrior) => Dead.Contains(warrior);
}

/// <summary>Guerriers vus par le groupe Blessures, posés par le test.</summary>
internal sealed class FakeInjuryRoster : IInjuryRoster
{
    public Warrior? SurvivingLeader { get; set; }

    public IEnumerable<Warrior> Henchmen { get; set; } = [];

    public IReadOnlyList<Warrior> PreviouslySick { get; set; } = [];

    public Warrior? WellSickHero { get; set; }

    public Warrior? DevouredHero { get; set; }

    public EffectSubject SubjectFor(WarriorOutcomeRow row) => new(row.Warrior, IsOutOfAction: row.IsOutOfAction, IsDead: row.IsDead);
}

internal static class WarriorOutcomeRowSession
{
    /// <summary>Publie une ligne dans le brouillon comme le font l'assistant (contributeurs) et le groupe Blessures (saisies), pour un
    /// test qui ouvre un autre groupe seul.</summary>
    public static void RegisterIn(this WarriorOutcomeRow row, EndOfGameSession session)
    {
        foreach (var contributor in row.Contributors) session.Register(contributor);
        row.DecisionsChanged += (_, _) => session.NotifyDecisionsChanged();
    }
}

/// <summary>Résultat de la partie posé par le test.</summary>
internal sealed class FakeAdvanceRoster : IAdvanceRoster
{
    public bool IsVictory { get; set; }
}

/// <summary>Ce que lit le groupe Exploration, posé par le test.</summary>
internal sealed class FakeExplorationRoster : IExplorationRoster
{
    public bool IsVictory { get; set; }

    public int PromotionCount { get; set; }

    public List<WarriorOutcomeRow> PromotedHeroRows { get; } = new();

    IEnumerable<WarriorOutcomeRow> IExplorationRoster.PromotedHeroRows => PromotedHeroRows;

    public Warrior? SurvivingLeader { get; set; }

    public EffectSubject SubjectFor(WarriorOutcomeRow row) => new(row.Warrior, IsOutOfAction: row.IsOutOfAction, IsDead: row.IsDead);

    public List<HiredSword> EligibleHiredSwords { get; } = new();

    IReadOnlyList<HiredSword> IExplorationRoster.EligibleHiredSwords => EligibleHiredSwords;

    public HiredSword? HiredSwordChosenForHire { get; set; }

    /// <summary>Franc-Tireur offert transmis aux Mercenaires (null = aucun).</summary>
    public int? FreeHiredSwordId { get; private set; }

    public void FreeHiredSwordChanged(int? hiredSwordId) => FreeHiredSwordId = hiredSwordId;
}

/// <summary>Ce que lit le groupe Commerce, posé par le test.</summary>
internal sealed class FakeTradingRoster : ITradingRoster
{
    public bool HasPromotedHeroes { get; set; }

    public List<TradingWarrior> LivingWarriors { get; } = new();

    IReadOnlyList<TradingWarrior> ITradingRoster.LivingWarriors => LivingWarriors;

    public EffectSubject SubjectFor(WarriorOutcomeRow row) => new(row.Warrior, IsOutOfAction: row.IsOutOfAction, IsDead: row.IsDead);
}

/// <summary>Recrues du groupe Recrutement, posées par le test.</summary>
internal sealed class FakeTradingRecruits : ITradingRecruits
{
    public List<WarriorNameSlot> RecruitedHeroes { get; } = new();

    IReadOnlyList<WarriorNameSlot> ITradingRecruits.RecruitedHeroes => RecruitedHeroes;

    /// <summary>Équipement des recrues et son prix actuel ; 0 : servi par la réserve.</summary>
    public Dictionary<EquipmentPick, int> RecruitPurchases { get; } = new();

    IEnumerable<EquipmentPick> ITradingRecruits.RecruitPurchases => RecruitPurchases.Keys;

    public int RecruitPurchaseCost(EquipmentPick pick) => RecruitPurchases[pick];
}

/// <summary>Ce que lit le groupe Recrutement, posé par le test.</summary>
internal sealed class FakeRecruitmentRoster : IRecruitmentRoster
{
    public List<Warrior> ActiveWarriors { get; } = new();

    IReadOnlyList<Warrior> IRecruitmentRoster.ActiveWarriors => ActiveWarriors;

    /// <summary>Figurines gagnées à l'Exploration, par type.</summary>
    public Dictionary<int, int> Joined { get; } = new();

    public int JoinedHeadCount => Joined.Values.Sum();

    public int JoinedCountFor(int warriorArchetypeId) => Joined.GetValueOrDefault(warriorArchetypeId);

    public string RoleNameOf(Warrior warrior) => "Type";

    public Warrior? SurvivingLeader { get; set; }

    public Warrior? LeaderDeadThisGame { get; set; }

    public List<WarriorOutcomeRow> PromotedHeroRows { get; } = new();

    IEnumerable<WarriorOutcomeRow> IRecruitmentRoster.PromotedHeroRows => PromotedHeroRows;

    /// <summary>Id provisoire de chaque promu présent dans le brouillon.</summary>
    public Dictionary<WarriorOutcomeRow, int> PromotedDraftIds { get; } = new();

    public int PromotedDraftIdOf(WarriorOutcomeRow promotedRow) => PromotedDraftIds.GetValueOrDefault(promotedRow);
}

/// <summary>Partie connectée simulée : le test pose l'état, puis lève <see cref="Changed"/> comme le lobby.</summary>
internal sealed class FakeConnectedGame : IConnectedGame
{
    public bool IsActive { get; set; }

    public IReadOnlyList<ConnectedOpponent> Opponents { get; set; } = [];

    public string? LocalPlayerId { get; set; }

    public IReadOnlyList<ConnectedPlayer> Players { get; set; } = [];

    public string PlayerNameOf(string playerId) => Players.FirstOrDefault(p => p.Id == playerId)?.Name ?? "?";

    public GameResult? SharedResult { get; set; }

    /// <summary>Vainqueurs proposés (null = match nul).</summary>
    public List<string?> Proposed { get; } = new();

    public Task ProposeResultAsync(string? winnerPlayerId)
    {
        Proposed.Add(winnerPlayerId);
        return Task.CompletedTask;
    }

    /// <summary>Dernier vainqueur déclaré par chaque joueur, posé par le test comme le lobby.</summary>
    public Dictionary<string, string?> ResultChoices { get; } = new();

    IReadOnlyDictionary<string, string?> IConnectedGame.ResultChoices => ResultChoices;

    /// <summary>Échanges de captifs, posés par le test comme le registre du lobby.</summary>
    public List<Capture> Captures { get; } = new();

    public bool HasCaptures => Captures.Count > 0;

    /// <summary>Actions envoyées au lobby, dans l'ordre (« Declare 5 p2 », « Answer c1 True »…).</summary>
    public List<string> Sent { get; } = new();

    public Capture? FindCapture(int warriorId) =>
        Ledger is { } ledger ? ledger.FindByWarrior(warriorId) : Captures.FirstOrDefault(c => c.OwnerWarriorId == warriorId);

    public IReadOnlyList<Capture> HeldCaptures => Ledger?.Held ?? Captures.Where(c => c.CaptorPlayerId == LocalPlayerId).ToList();

    /// <summary>Vrai registre de ce joueur, pour un test qui suit l'échange de bout en bout ; sans lui, <see cref="Captures"/>.</summary>
    public CaptureLedger? Ledger { get; set; }

    /// <summary>Envoi réseau en cours : le registre a changé, l'action ne se termine qu'à la fin de cette tâche.</summary>
    public Task Sending { get; set; } = Task.CompletedTask;

    public IReadOnlyList<AwaitingExchange> AwaitingMe() => Ledger?.AwaitingMe() ?? [];

    public Capture? FindExchange(string captureId) =>
        Ledger is { } ledger ? ledger.Find(captureId) : Captures.FirstOrDefault(c => c.Id == captureId);

    public Task DeclareCaptureAsync(int warriorId, string captorPlayerId, string warriorName, string roleName, string warbandName)
    {
        Ledger?.Declare(warriorId, captorPlayerId, warriorName, roleName, warbandName);
        return Record($"Declare {warriorId} {captorPlayerId}");
    }

    public Task CancelCaptureAsync(int warriorId)
    {
        Ledger?.Cancel(warriorId);
        return Record($"Cancel {warriorId}");
    }

    public Task OfferRansomAsync(string captureId, int amount)
    {
        Ledger?.Offer(captureId, amount);
        return Record($"Offer {captureId} {amount}");
    }

    public Task AnswerRansomAsync(string captureId, bool accepted)
    {
        Ledger?.Answer(captureId, accepted);
        return Record($"Answer {captureId} {accepted}");
    }

    public Task CaptureToTableAsync(string captureId)
    {
        Ledger?.GoManual(captureId);
        return Record($"Table {captureId}");
    }

    private Task Record(string action)
    {
        Sent.Add(action);
        return Sending;
    }

    /// <summary>Fins de partie enregistrées annoncées au lobby.</summary>
    public int SavedGames { get; private set; }

    public void GameSaved() => SavedGames++;

    public int AnnouncedEnds { get; private set; }

    public void EndAnnounced() => AnnouncedEnds++;

    public event EventHandler? Changed;

    public int ChangedSubscribers => Changed?.GetInvocationList().Length ?? 0;

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public event EventHandler<LobbyCloseReason>? Ended;

    public int EndedSubscribers => Ended?.GetInvocationList().Length ?? 0;

    public void RaiseEnded(LobbyCloseReason reason) => Ended?.Invoke(this, reason);
}

/// <summary>Garde d'erreurs simulée : note ce que l'appli mettrait dans son journal.</summary>
internal sealed class FakeEndOfGameErrors : IEndOfGameErrors
{
    public List<(string Context, string Message)> Logged { get; } = new();

    public async Task RunAsync(Func<Task> work, string context)
    {
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            Log(context, ex);
        }
    }

    public void Log(string context, Exception exception) => Logged.Add((context, exception.Message));
}

/// <summary>Sélecteurs simulés : le test pose ce que le joueur choisit.</summary>
internal sealed class FakeEndOfGameDialogs : IEndOfGameDialogs
{
    public Func<IReadOnlyList<EquipmentItem>> PickedEquipment { get; set; } = () => [];

    /// <summary>Choix du dialog des matériaux : par défaut « Tout normal » (null).</summary>
    public Func<IReadOnlyList<MaterialChoice>, IReadOnlyList<MaterialChoice>?> PickedMaterials { get; set; } = _ => null;

    public List<(int WarbandArchetypeId, bool AllowCreate, bool Unrestricted)> EquipmentRequests { get; } = new();

    public int MaterialRequests { get; private set; }

    /// <summary>Messages d'information affichés, dans l'ordre.</summary>
    public List<(string Title, string Message)> InfoMessages { get; } = new();

    public Task ShowInfoAsync(string title, string message)
    {
        InfoMessages.Add((title, message));
        return Show("Message");
    }

    public Task RunWithLoadingAsync(Func<Task> work) => work();

    /// <summary>Ce que le joueur voit au-delà des étapes, dans l'ordre : « Message », « Confirmation », « Fermeture », « Partie
    /// enregistrée ».</summary>
    public List<string> Screens { get; } = new();

    public Task CloseAsync() => Show("Fermeture");

    public Task GameSavedAsync() => Show("Partie enregistrée");

    private Task Show(string screen)
    {
        Screens.Add(screen);
        return Task.CompletedTask;
    }

    /// <summary>Réponse aux confirmations ; oui par défaut.</summary>
    public bool Confirms { get; set; } = true;

    public List<(string Title, string Message, string Confirm, string Cancel, bool Destructive)> Confirmations { get; } = new();

    public Task<bool> ConfirmAsync(string title, string message, string confirmLabel, string cancelLabel, bool destructive)
    {
        Screens.Add("Confirmation");
        Confirmations.Add((title, message, confirmLabel, cancelLabel, destructive));
        return Task.FromResult(Confirms);
    }

    public Task RunStepChangeAsync(Action change)
    {
        change();
        return Task.CompletedTask;
    }

    /// <summary>Fiches ouvertes d'un guerrier, d'une règle, d'une compétence, d'un sort ou d'un type, dans l'ordre : ce qu'elles
    /// montrent.</summary>
    public List<object> ShownSheets { get; } = new();

    private Task ShowSheet(object sheet)
    {
        ShownSheets.Add(sheet);
        return Task.CompletedTask;
    }

    public Task ShowWarriorArchetypeDetailAsync(WarriorArchetype archetype) => ShowSheet(archetype);

    public Task ShowWarriorDetailAsync(Warrior warrior, string archetypeName, IReadOnlyList<SpecialRuleChip> specialRules,
        IReadOnlyList<WarriorEquipment> equipment) =>
        ShowSheet((warrior, archetypeName, specialRules, equipment));

    public Task ShowSpecialRuleDetailAsync(SpecialRule rule) => ShowSheet(rule);

    public Task ShowSkillDetailAsync(Skill skill) => ShowSheet(skill);

    public Task ShowSpellDetailAsync(Spell spell) => ShowSheet(spell);

    public Task ShowWarbandArchetypeDetailAsync(WarbandArchetype archetype) => ShowSheet(archetype);

    public Task ShowHiredSwordDetailAsync(HiredSword hiredSword) => ShowSheet(hiredSword);

    public Task<IReadOnlyList<EquipmentItem>> PickEquipmentAsync(int warbandArchetypeId, bool allowCreate, bool unrestricted)
    {
        EquipmentRequests.Add((warbandArchetypeId, allowCreate, unrestricted));
        return Task.FromResult(PickedEquipment());
    }

    /// <summary>Sélecteurs d'achat ouverts, dans l'ordre.</summary>
    public List<(int WarbandArchetypeId, int AvailableGold, bool CommonOnly, bool AllowCreate, bool AlreadyHasFreeDagger,
        IReadOnlyList<EquipmentCarrier> Carriers)> PurchaseRequests
    { get; } = new();

    public Task<IReadOnlyList<EquipmentItem>> PickEquipmentAsync(int warbandArchetypeId, int availableGold, bool commonOnly, bool allowCreate,
        bool alreadyHasFreeDagger, IReadOnlyList<EquipmentCarrier> carriers)
    {
        PurchaseRequests.Add((warbandArchetypeId, availableGold, commonOnly, allowCreate, alreadyHasFreeDagger, carriers));
        return Task.FromResult(PickedEquipment());
    }

    /// <summary>Sélecteurs d'équipement d'une recrue ouverts, dans l'ordre ; le choix est <see cref="PickedEquipment"/>.</summary>
    public List<(int WarbandArchetypeId, int? EquipmentListId, int WarriorArchetypeId, int AvailableGold, int UnitCount, bool AlreadyHasFreeDagger,
        IReadOnlyDictionary<int, (int Quantity, SpecialRule? MaterialRule)> ReserveQuantities)> RecruitEquipmentRequests
    { get; } = new();

    public Task<IReadOnlyList<EquipmentItem>> PickRecruitEquipmentAsync(int warbandArchetypeId, int? equipmentListId, int warriorArchetypeId,
        int availableGold, int unitCount, bool alreadyHasFreeDagger, IReadOnlyDictionary<int, (int Quantity, SpecialRule? MaterialRule)> reserveQuantities)
    {
        RecruitEquipmentRequests.Add((warbandArchetypeId, equipmentListId, warriorArchetypeId, availableGold, unitCount, alreadyHasFreeDagger, reserveQuantities));
        return Task.FromResult(PickedEquipment());
    }

    /// <summary>Mutations choisies dans le sélecteur ; aucune par défaut.</summary>
    public IReadOnlyList<Mutation> PickedMutations { get; set; } = [];

    public List<(int WarbandArchetypeId, int AvailableGold, int UnitCount, IReadOnlyCollection<Mutation> Owned)> MutationRequests { get; } = new();

    public Task<IReadOnlyList<Mutation>> PickMutationsAsync(int warbandArchetypeId, int availableGold, int unitCount, IReadOnlyList<Mutation> owned)
    {
        MutationRequests.Add((warbandArchetypeId, availableGold, unitCount, owned));
        return Task.FromResult(PickedMutations);
    }

    /// <summary>Fiches de mutation ouvertes, dans l'ordre.</summary>
    public List<Mutation> ShownMutations { get; } = new();

    public Task ShowMutationDetailAsync(Mutation mutation)
    {
        ShownMutations.Add(mutation);
        return Task.CompletedTask;
    }

    /// <summary>Fiches de type de guerrier ouvertes, dans l'ordre.</summary>
    public List<int> ShownWarriorArchetypes { get; } = new();

    public Task ShowWarriorArchetypeDetailAsync(int warriorArchetypeId)
    {
        ShownWarriorArchetypes.Add(warriorArchetypeId);
        return Task.CompletedTask;
    }

    /// <summary>Lignes proposées à chaque ouverture du sélecteur de vente, dans l'ordre.</summary>
    public List<IReadOnlyList<SellableEquipmentCandidate>> SaleRequests { get; } = new();

    /// <summary>Le joueur règle les quantités du sélecteur de vente ; il ne vend rien par défaut.</summary>
    public Action<IReadOnlyList<SellableEquipmentCandidate>> Sell { get; set; } = _ => { };

    public Task<IReadOnlyList<SellableEquipmentCandidate>> PickSaleAsync(IReadOnlyList<SellableEquipmentCandidate> candidates)
    {
        SaleRequests.Add(candidates);
        Sell(candidates);
        return Task.FromResult<IReadOnlyList<SellableEquipmentCandidate>>(candidates.Where(c => c.IsSelected).ToList());
    }

    public Task<IReadOnlyList<MaterialChoice>?> PickMaterialsAsync(IReadOnlyList<MaterialChoice> choices)
    {
        MaterialRequests++;
        return Task.FromResult(PickedMaterials(choices));
    }

    /// <summary>Objets dont la fiche a été ouverte, dans l'ordre.</summary>
    public List<EquipmentItem> ShownDetails { get; } = new();

    /// <summary>Les mêmes fiches, avec le matériau montré.</summary>
    public List<(EquipmentItem Item, SpecialRule? MaterialRule)> ShownPlainDetails { get; } = new();

    public Task ShowEquipmentDetailAsync(EquipmentItem item, SpecialRule? materialRule)
    {
        ShownDetails.Add(item);
        ShownPlainDetails.Add((item, materialRule));
        return Task.CompletedTask;
    }

    /// <summary>Fiches complètes ouvertes, dans l'ordre.</summary>
    public List<(EquipmentItem Item, SpecialRule? MaterialRule, int? FoundValueOverride, SpecialRule? BlessingRule)> ShownFullDetails { get; } = new();

    public Task ShowEquipmentDetailAsync(EquipmentItem item, SpecialRule? materialRule, int? foundValueOverride, SpecialRule? blessingRule)
    {
        ShownFullDetails.Add((item, materialRule, foundValueOverride, blessingRule));
        return Task.CompletedTask;
    }

    /// <summary>Saisie du joueur ; null (annulé) par défaut.</summary>
    public string? PromptAnswer { get; set; }

    public List<(string Title, string Message, string InitialValue)> Prompts { get; } = new();

    public Task<string?> ShowPromptAsync(string title, string message, string initialValue)
    {
        Prompts.Add((title, message, initialValue));
        return Task.FromResult(PromptAnswer);
    }

    /// <summary>Objet rare choisi, avec son matériau ; aucun par défaut.</summary>
    public (EquipmentItem Item, SpecialRule? MaterialRule)? PickedRareEquipment { get; set; }

    public List<(int WarbandArchetypeId, HashSet<int> AllowedItemIds, int AvailableGold)> RareEquipmentRequests { get; } = new();

    public Task<(EquipmentItem Item, SpecialRule? MaterialRule)?> PickRareEquipmentAsync(int warbandArchetypeId,
        HashSet<int> allowedEquipmentListItemIds, int availableGold)
    {
        RareEquipmentRequests.Add((warbandArchetypeId, allowedEquipmentListItemIds, availableGold));
        return Task.FromResult(PickedRareEquipment);
    }

    /// <summary>Personnage spécial choisi ; aucun par défaut.</summary>
    public DramatisPersona? PickedDramatisPersona { get; set; }

    public List<(int? WarbandArchetypeId, IReadOnlyCollection<int>? Excluded)> DramatisPersonaRequests { get; } = new();

    public Task<DramatisPersona?> PickDramatisPersonaAsync(int? warbandArchetypeId, IReadOnlyCollection<int>? excludedDramatisPersonaIds)
    {
        DramatisPersonaRequests.Add((warbandArchetypeId, excludedDramatisPersonaIds));
        return Task.FromResult(PickedDramatisPersona);
    }

    /// <summary>Fiches de personnage ouvertes, dans l'ordre.</summary>
    public List<(DramatisPersona Persona, bool AsPair)> ShownPersonae { get; } = new();

    public Task ShowDramatisPersonaDetailAsync(DramatisPersona persona, bool asPair)
    {
        ShownPersonae.Add((persona, asPair));
        return Task.CompletedTask;
    }

    /// <summary>Index choisi dans une liste de choix : par défaut Annuler (-1).</summary>
    public Func<IReadOnlyList<string>, int> ActionSheetChoice { get; set; } = _ => -1;

    public List<string> ActionSheetTitles { get; } = new();

    /// <summary>Lot choisi pour un Franc-Tireur qui en a (index), ou null pour ✕ ; null par défaut.</summary>
    public Func<HiredSword, int?> LoadoutChoice { get; set; } = _ => null;

    public List<(string HiredSword, int? Current)> LoadoutRequests { get; } = new();

    public Task<HiredSwordLoadoutPick?> ChooseHiredSwordLoadoutAsync(HiredSword hiredSword, IReadOnlyCollection<EquipmentItem> catalogue,
        int? currentChoiceIndex)
    {
        LoadoutRequests.Add((hiredSword.Name, currentChoiceIndex));
        if (hiredSword.StartingEquipmentChoices.Count == 0) return Task.FromResult<HiredSwordLoadoutPick?>(HiredSwordLoadoutPick.For(hiredSword, null, catalogue));
        return Task.FromResult(LoadoutChoice(hiredSword) is { } index ? HiredSwordLoadoutPick.For(hiredSword, index, catalogue) : null);
    }

    public Task<int> ShowActionSheetAsync(string title, IReadOnlyList<string> options)
    {
        ActionSheetTitles.Add(title);
        return Task.FromResult(ActionSheetChoice(options));
    }

    /// <summary>Franc-Tireur choisi dans le sélecteur ; aucun par défaut.</summary>
    public HiredSword? PickedHiredSword { get; set; }

    /// <summary>Types exclus demandés à chaque ouverture du sélecteur de Franc-Tireur, dans l'ordre.</summary>
    public List<IReadOnlyList<int>?> HiredSwordExclusions { get; } = new();

    public Task<HiredSword?> PickHiredSwordAsync(int? warbandArchetypeId, IReadOnlyList<int>? excludedHiredSwordIds)
    {
        HiredSwordExclusions.Add(excludedHiredSwordIds);
        return Task.FromResult(PickedHiredSword);
    }

    /// <summary>Compétences choisies dans le sélecteur ; aucune par défaut.</summary>
    public Func<IReadOnlyList<Skill>> PickedSkills { get; set; } = () => [];

    /// <summary>Compétences exclues demandées à chaque ouverture du sélecteur, dans l'ordre.</summary>
    public List<IReadOnlyCollection<int>?> ExcludedSkillRequests { get; } = new();

    /// <summary>Ce que chaque ouverture du sélecteur de compétences autorise, dans l'ordre.</summary>
    public List<(Warrior? Warrior, IReadOnlyList<SkillCategory>? Categories, IReadOnlyList<int> ExtraSkillIds, bool SingleSelect, bool IsSpellcaster)> SkillRequests { get; } = new();

    public Task<IReadOnlyList<Skill>> PickSkillAsync(int warbandArchetypeId, int? warriorArchetypeId = null,
        IReadOnlyList<SkillCategory>? allowedCategories = null, IReadOnlyList<int>? extraAllowedSkillIds = null, bool singleSelect = false,
        Warrior? forWarrior = null, bool forWarriorIsSpellcaster = false, IReadOnlyCollection<int>? excludedSkillIds = null)
    {
        ExcludedSkillRequests.Add(excludedSkillIds);
        SkillRequests.Add((forWarrior, allowedCategories, extraAllowedSkillIds ?? [], singleSelect, forWarriorIsSpellcaster));
        return Task.FromResult(PickedSkills());
    }

    /// <summary>Sorts choisis dans le sélecteur ; aucun par défaut.</summary>
    public Func<IReadOnlyList<Spell>> PickedSpells { get; set; } = () => [];

    public Task<IReadOnlyList<Spell>> PickSpellsAsync(IReadOnlyList<int> allowedMagicSchoolIds) => Task.FromResult(PickedSpells());

    /// <summary>Sort tiré au dé ; null (annulé) par défaut.</summary>
    public Spell? RolledSpell { get; set; }

    /// <summary>Doublon accepté à chaque tirage demandé, dans l'ordre.</summary>
    public List<bool> SpellRollAllowDuplicate { get; } = new();

    public Task<Spell?> RollSpellAsync(IReadOnlyList<MagicSchool> schools, IReadOnlyCollection<int> knownSpellIds, bool allowDuplicate)
    {
        SpellRollAllowDuplicate.Add(allowDuplicate);
        return Task.FromResult(RolledSpell);
    }
}

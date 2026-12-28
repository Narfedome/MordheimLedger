using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Features.Warbands.CreateEdit;
using MordheimLedgerApp.Features.Warbands.Inventory;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands;

[QueryProperty(nameof(WarbandId), "warbandId")]
public partial class WarbandDetailViewModel : BaseViewModel
{
    private readonly IWarbandService _warbandService;
    private readonly ILibraryReader _libraryService;
    private readonly IDetailDialogService _detailDialogs;
    private readonly IEquipmentPickerService _equipmentPicker;
    private readonly ISkillPickerService _skillPicker;
    private readonly IInjuryPickerService _injuryPicker;
    private readonly ISpellPickerService _spellPicker;
    private readonly IMutationPickerService _mutationPicker;
    private readonly IHiredSwordPickerService _hiredSwordPicker;
    private readonly IDramatisPersonaPickerService _dramatisPersonaPicker;
    private readonly ISellEquipmentPickerService _sellEquipmentPicker;

    private List<WarriorArchetype> _recruitableArchetypes = new();
    private List<HiredSword> _recruitableHiredSwords = new();
    private List<DramatisPersona> _recruitableDramatisPersonae = new();
    private List<SpecialRule> _bandWideSpecialRules = new();
    private List<MagicSchool> _bandMagicSchools = new();

    /// <summary>All WarbandArchetype names (not just this warband's own), needed to resolve a Hatred
    /// rule's target - which can point at any band type, not just the current one. See
    /// BuildSpecialRuleChips.</summary>
    private Dictionary<int, string> _warbandArchetypeNames = new();

    [ObservableProperty]
    private int warbandId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNextGameNote))]
    [NotifyPropertyChangedFor(nameof(HasGameInProgress))]
    [NotifyPropertyChangedFor(nameof(IsArchived), nameof(IsPlayable), nameof(ArchivedBannerText), nameof(CanStartGame), nameof(CanEndGame), nameof(CanShowInventory))]
    private Warband? warband;

    /// <summary>Bande archivée (1.6) : consultation seule - ni partie, ni inventaire, ni modification ; un bandeau
    /// propose de la désarchiver.</summary>
    public bool IsArchived => Warband?.IsArchived ?? false;

    public bool IsPlayable => Warband is { IsArchived: false };

    public bool CanStartGame => IsPlayable && !HasGameInProgress;

    public bool CanEndGame => IsPlayable && HasGameInProgress;

    public bool CanShowInventory => IsPlayable && HasInventory;

    public string ArchivedBannerText => Warband?.ArchivedAt is { } at
        ? string.Format(Loc["WarbandArchivedBannerFormat"], at.ToString("d MMMM yyyy", LocalizationService.Instance.Culture))
        : string.Empty;

    [RelayCommand]
    private async Task UnarchiveAsync()
    {
        if (Warband is not { IsArchived: true } warband) return;
        await _leaderSuccession.UnarchiveAsync(warband);
        await LoadAsync(WarbandId);
    }

    /// <summary>Warband.NextGameNote non-null (voir sa doc) - une bannière dédiée sur cette page plutôt
    /// qu'une entrée d'Historique de plus, pour rester visible tant qu'elle s'applique (jusqu'à la Fin de
    /// Partie suivante, qui la consomme - voir ExplorationStepsViewModel.SaveSteps).</summary>
    public bool HasNextGameNote => !string.IsNullOrWhiteSpace(Warband?.NextGameNote);

    /// <summary>Warband.GameInProgress (voir sa doc) - bascule quel des deux boutons "Lancer la partie"/
    /// "Fin de partie" s'affiche sur cette page (jamais les deux).</summary>
    public bool HasGameInProgress => Warband?.GameInProgress ?? false;

    /// <summary>Rulebook "calculate the warband rating" - sum over Heroes+Henchmen (active roster, dead
    /// warriors excluded) of (IsLargeCreature ? 20 : 5) + Experience. Recomputed after every LoadAsync -
    /// see IWarbandService.GetWarbandRatingAsync for the equivalent lightweight query used by
    /// WarbandListViewModel, which doesn't otherwise load the full roster.</summary>
    [ObservableProperty]
    private int rating;

    [ObservableProperty]
    private ObservableCollection<WarriorRow> heroes = new();

    [ObservableProperty]
    private ObservableCollection<WarriorRow> henchmen = new();

    /// <summary>Own block, split out of Henchmen (2026-09-01, user request) - a recruited Hired Sword
    /// (Warrior.IsHiredSword) used to land in Henchmen (IsHero stays false for these, see the model's own
    /// doc) with just a distinguishing RoleName label, no separate visual grouping. Empty for most bands
    /// (no Hired Sword recruited) - see HasHiredSwords, which hides the whole block then.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHiredSwords))]
    private ObservableCollection<WarriorRow> hiredSwords = new();

    /// <summary>Same split, for a recruited Dramatis Persona (Warrior.IsDramatisPersona) - see
    /// HiredSwords' own doc, identical reasoning/history.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDramatisPersonae))]
    private ObservableCollection<WarriorRow> dramatisPersonae = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDeadWarriors))]
    private ObservableCollection<WarriorRow> deadWarriors = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRetiredWarriors))]
    private ObservableCollection<WarriorRow> retiredWarriors = new();

    /// <summary>Mentions honorables : un seul groupe pour les morts et les départs (renvoyés, partis, perdus), chacun avec
    /// sa pastille de cause - remplace les groupes Morts et Retraités à l'écran.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHonorableMentions))]
    private ObservableCollection<WarriorRow> honorableMentions = new();

    public bool HasHonorableMentions => HonorableMentions.Count > 0;

    [ObservableProperty]
    private bool honorableMentionsExpanded;

    [RelayCommand]
    private void ToggleHonorableMentions() => HonorableMentionsExpanded = !HonorableMentionsExpanded;

    public bool HasHiredSwords => HiredSwords.Count > 0;
    public bool HasDramatisPersonae => DramatisPersonae.Count > 0;

    /// <summary>Every living, active-roster warrior across all four groups (Heroes/Henchmen/HiredSwords/
    /// DramatisPersonae) - the same set "Heroes.Concat(Henchmen)" used to mean before Francs-Tireurs/
    /// Dramatis Personae got their own blocks (2026-09-01). Callers that need "everyone who could fight
    /// this battle" (Rating, Start Game, End of Game, inventory reassignment) should use this instead of
    /// concatenating the four groups by hand.</summary>
    public IEnumerable<WarriorRow> AllActiveWarriorRows => Heroes.Concat(Henchmen).Concat(HiredSwords).Concat(DramatisPersonae);

    /// <summary>Hides the whole Morts/Retraités block when empty (user request 2026-09-01) - unlike
    /// Heroes/Henchmen, which every warband always has at least one of, these (and the two groups above)
    /// are the exception rather than the rule for most bands.</summary>
    public bool HasDeadWarriors => DeadWarriors.Count > 0;
    public bool HasRetiredWarriors => RetiredWarriors.Count > 0;

    [ObservableProperty]
    private bool heroesExpanded = true;

    [ObservableProperty]
    private bool henchmenExpanded = true;

    [ObservableProperty]
    private bool hiredSwordsExpanded = true;

    [ObservableProperty]
    private bool dramatisPersonaeExpanded = true;

    [ObservableProperty]
    private bool deadExpanded;

    [ObservableProperty]
    private bool retiredExpanded;

    /// <summary>Objets trouvés mais pas encore assignés à un guerrier (voir Models.WarbandEquipment,
    /// alimenté par l'étape Exploration du wizard Fin de Partie) - un bouton en en-tête de page
    /// (visible seulement si HasInventory) ouvre WarbandInventoryDialog pour les réattribuer, plutôt
    /// qu'une section dépliable dans le roster (retour utilisateur explicite, 2026-08-18).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInventory), nameof(CanShowInventory))]
    private ObservableCollection<WarbandEquipment> inventory = new();

    public bool HasInventory => Inventory.Count > 0;

    [ObservableProperty]
    private ObservableCollection<HistoryEntry> historyEntries = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRosterTab))]
    private bool showHistory;

    /// <summary>Onglet Adversaires (v2, lot 4a - maquette « Partie connectée », variante 3A) : visible pendant une partie
    /// connectée jouée avec cette bande.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRosterTab))]
    private bool showOpponents;

    public bool ShowRosterTab => !ShowHistory && !ShowOpponents;

    [ObservableProperty]
    private bool hasConnectedGame;

    /// <summary>Hôte dont la Fin de partie est enregistrée : « En attente des autres joueurs (n) », vide sinon.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaitingForOthers))]
    private string waitingForOthersText = string.Empty;

    public bool IsWaitingForOthers => WaitingForOthersText.Length > 0;

    public ObservableCollection<Lobby.OpponentRow> Opponents { get; } = [];

    private readonly LobbySession _lobby;

    private readonly ILeaderSuccessionService _leaderSuccession;
    private readonly IWarriorDepartureService _departures;
    private readonly ISingleUseService _singleUse;

    public WarbandDetailViewModel(IWarbandService warbandService, ILibraryReader libraryService, IDetailDialogService detailDialogs,
        IEquipmentPickerService equipmentPicker, ISkillPickerService skillPicker, IInjuryPickerService injuryPicker,
        ISpellPickerService spellPicker, IMutationPickerService mutationPicker, IHiredSwordPickerService hiredSwordPicker,
        IDramatisPersonaPickerService dramatisPersonaPicker, ISellEquipmentPickerService sellEquipmentPicker,
        Core.Exchange.ExchangeService exchange, LobbySession lobby, ILeaderSuccessionService leaderSuccession,
        IWarriorDepartureService departures, ISingleUseService singleUse)
    {
        _exchange = exchange;
        _leaderSuccession = leaderSuccession;
        _departures = departures;
        _singleUse = singleUse;
        _lobby = lobby;
        WeakReferenceMessenger.Default.Register<LobbyChangedMessage>(this, (r, m) => ((WarbandDetailViewModel)r).RefreshConnectedGame());
        WeakReferenceMessenger.Default.Register<LobbyEndedMessage>(this, (r, m) =>
        {
            _ = Services.UiErrors.RunAsync(((WarbandDetailViewModel)r).AnnounceClosedGameAsync, "WarbandDetailViewModel.ConnectedGameEnded", showMessage: false);
        });
        _warbandService = warbandService;
        _libraryService = libraryService;
        _detailDialogs = detailDialogs;
        _equipmentPicker = equipmentPicker;
        _skillPicker = skillPicker;
        _injuryPicker = injuryPicker;
        _spellPicker = spellPicker;
        _mutationPicker = mutationPicker;
        _hiredSwordPicker = hiredSwordPicker;
        _dramatisPersonaPicker = dramatisPersonaPicker;
        _sellEquipmentPicker = sellEquipmentPicker;

        // Le roster affiche des noms d'Équipement/Compétences/Blessures résolus dans la langue courante
        // - sans ça, ils resteraient périmés si la langue change pendant que cette page est déjà
        // affichée (même besoin que les pages Bibliothèque, voir WarbandArchetypeViewModel).
        WeakReferenceMessenger.Default.Register<LanguageChangedMessage>(this, (r, m) =>
        {
            var vm = (WarbandDetailViewModel)r;
            if (vm.Warband is not null) _ = vm.LoadAsync(vm.WarbandId);
        });
    }

    /// <summary>Chargement lancé par le paramètre de navigation (OnWarbandIdChanged) - attendu par
    /// WarbandDetailPage avant sa visite guidée, pour que le roster soit à l'écran.</summary>
    public Task InitialLoad { get; private set; } = Task.CompletedTask;

    // Jamais attendu par le paramètre de navigation lui-même : sans la garde, une erreur de lecture laissait la
    // fiche vide en silence.
    partial void OnWarbandIdChanged(int value) =>
        InitialLoad = Services.UiErrors.RunAsync(() => LoadAsync(value), nameof(WarbandDetailViewModel));

    [RelayCommand]
    private void ToggleHeroes() => HeroesExpanded = !HeroesExpanded;

    [RelayCommand]
    private void ToggleHenchmen() => HenchmenExpanded = !HenchmenExpanded;

    [RelayCommand]
    private void ToggleHiredSwords() => HiredSwordsExpanded = !HiredSwordsExpanded;

    [RelayCommand]
    private void ToggleDramatisPersonae() => DramatisPersonaeExpanded = !DramatisPersonaeExpanded;

    [RelayCommand]
    private void ToggleDead() => DeadExpanded = !DeadExpanded;

    [RelayCommand]
    private void ToggleRetired() => RetiredExpanded = !RetiredExpanded;

    private int _loadedDataVersion = -1;

    /// <summary>Rien n'a été écrit en base depuis le dernier chargement de cette fiche : le retour sur la page
    /// (dialog ou formulaire annulé, consultation, Fin de partie abandonnée) ne relit rien - refonte de
    /// novembre 2026.</summary>
    internal bool IsUpToDate => _loadedDataVersion == _warbandService.DataVersion;

    internal async Task LoadAsync(int id)
    {
        _loadedDataVersion = _warbandService.DataVersion;
        await Loading.RunAsync(async () =>
        {
            // Lectures + résolution du catalogue hors du thread UI (2026-11-03) : à la première ouverture
            // d'une fiche, le mapping des catalogues (Francs-Tireurs, Dramatis Personae...) bloquait
            // l'écran ~2,7 s sur Android. Les continuations des services repassaient toutes sur le thread
            // UI (cache de tables déjà rempli = tâches déjà terminées). Seule l'affectation aux propriétés
            // liées reste sur le thread UI, ci-dessous.
            var data = await Task.Run(() => LoadRosterAsync(id, LocalizationService.Instance.Language));
            Warband = data.Warband;
            if (data.Warband is null) return;

            _recruitableArchetypes = data.RecruitableArchetypes;
            _recruitableHiredSwords = data.RecruitableHiredSwords;
            _recruitableDramatisPersonae = data.RecruitableDramatisPersonae;
            _bandWideSpecialRules = data.BandWideSpecialRules;
            _bandMagicSchools = data.BandMagicSchools;
            _warbandArchetypeNames = data.WarbandArchetypeNames;

            var rows = data.Rows;
            foreach (var row in rows) row.IsWarbandArchived = data.Warband.IsArchived;
            var alive = rows.Where(r => !r.IsDead && !r.IsRetired).ToList();
            // Francs-Tireurs/Dramatis Personae : blocs à part depuis le 2026-09-01 (retour utilisateur) -
            // avant, un Franc-Tireur recruté tombait dans Henchmen (IsHero=false pour lui, voir sa propre
            // doc). Un Dramatis Persona recruté a IsHero=TRUE en revanche (règle du livre : "suffer
            // serious injuries, just like Heroes" - voir EntityMapping.ToWarrior(this DramatisPersona,
            // ...) pour le raisonnement complet), donc explicitement exclu ici pour ne pas doublonner
            // avec son propre bloc DramatisPersonae ci-dessous.
            Heroes = new ObservableCollection<WarriorRow>(alive.Where(r => r.Warrior.IsHero && !r.Warrior.IsDramatisPersona));
            Henchmen = new ObservableCollection<WarriorRow>(alive.Where(r => !r.Warrior.IsHero && !r.Warrior.IsHiredSword && !r.Warrior.IsDramatisPersona));
            HiredSwords = new ObservableCollection<WarriorRow>(alive.Where(r => r.Warrior.IsHiredSword));
            DramatisPersonae = new ObservableCollection<WarriorRow>(alive.Where(r => r.Warrior.IsDramatisPersona));
            DeadWarriors = new ObservableCollection<WarriorRow>(rows.Where(r => r.IsDead));
            RetiredWarriors = new ObservableCollection<WarriorRow>(rows.Where(r => r.IsRetired));
            HonorableMentions = new ObservableCollection<WarriorRow>(rows.Where(r => r.IsHonorableMention).OrderBy(r => r.Warrior.Id));
            // Exclut du calcul tout guerrier basculé "hostile" via "Une Poignée d'Or" (2026-09-01, Ulli &
            // Marquand corrompus par l'adversaire pour cette bataille - voir Warrior.IsHostileThisBattle) :
            // il reste dans le roster (pas supprimé), juste sans contribution à la Valeur tant que le
            // flag est actif.
            Rating = alive.Where(r => !r.Warrior.IsHostileThisBattle).Sum(r => WarbandRatingRules.WarriorContribution(
                r.Warrior.IsLargeCreature, r.Warrior.Experience, r.Warrior.HeadCount, r.Warrior.HiredSwordBaseRating, r.Warrior.DramatisPersonaRatingBonus));

            Inventory = new ObservableCollection<WarbandEquipment>(data.Inventory);
            HistoryEntries = new ObservableCollection<HistoryEntry>(data.History);
            GameBanner = data.GameBanner;
        });
        await SyncConnectedGameAsync();
    }

    private sealed record RosterData(
        Warband? Warband,
        List<WarriorArchetype> RecruitableArchetypes,
        List<HiredSword> RecruitableHiredSwords,
        List<DramatisPersona> RecruitableDramatisPersonae,
        List<SpecialRule> BandWideSpecialRules,
        List<MagicSchool> BandMagicSchools,
        Dictionary<int, string> WarbandArchetypeNames,
        List<WarriorRow> Rows,
        List<WarbandEquipment> Inventory,
        List<HistoryEntry> History,
        string? GameBanner = null);

    /// <summary>Tout ce que LoadAsync lit en base et résout depuis le catalogue, sans toucher à aucune
    /// propriété liée - appelée hors du thread UI.</summary>
    private async Task<RosterData> LoadRosterAsync(int id, string language)
    {
        var warband = await _warbandService.GetWarbandAsync(id);
        if (warband is null)
            return new RosterData(null, new(), new(), new(), new(), new(), new(), new(), new(), new());

        var recruitableArchetypes = await _libraryService.GetWarriorArchetypesAsync(warband.WarbandArchetypeId, language);
        // Pour la résolution du RoleName d'un guerrier recruté d'un Franc-Tireur (voir WarriorRosterBuilder) - le
        // catalogue complet, pas filtré par restriction de bande (un Franc-Tireur déjà recruté doit
        // toujours afficher son nom, même si son entrée catalogue a depuis été restreinte à d'autres
        // bandes).
        var recruitableHiredSwords = await _libraryService.GetHiredSwordsAsync(language);
        // Même besoin, pour la résolution du RoleName/SpecialRules/MagicSchool d'un guerrier recruté
        // depuis le catalogue Dramatis Personae (voir WarriorRosterBuilder) - catalogue complet, même raison.
        var recruitableDramatisPersonae = await _libraryService.GetDramatisPersonaeAsync(language);
        var warbandArchetype = await _libraryService.GetWarbandArchetypeAsync(warband.WarbandArchetypeId, language);
        var bandWideSpecialRules = warbandArchetype?.SpecialRules ?? new List<SpecialRule>();
        var bandMagicSchools = warbandArchetype?.MagicSchools ?? new List<MagicSchool>();
        var allWarbandArchetypes = await _libraryService.GetWarbandArchetypesAsync(language);
        var warbandArchetypeNames = allWarbandArchetypes.ToDictionary(a => a.Id, a => a.Name);

        var loaded = await _warbandService.GetWarriorsAsync(id, language);
        var leaderRule = WarriorRosterBuilder.HasSuccessor(loaded, recruitableArchetypes)
            ? (await _libraryService.GetSpecialRulesAsync(language)).FirstOrDefault(r => r.OfficialId == Core.Data.OfficialIds.LeaderRule)
            : null;
        var rosterBuilder = new WarriorRosterBuilder(Loc, recruitableArchetypes, recruitableHiredSwords, recruitableDramatisPersonae,
            bandWideSpecialRules, bandMagicSchools, warbandArchetypeNames, await _libraryService.GetMagicSchoolsAsync(language), leaderRule);
        var rows = rosterBuilder.Build(loaded).Select(w => new WarriorRow(w)).ToList();

        foreach (var row in rows)
            row.HasEnemiesCounter = !warband.IsArchived && EnemiesOutOfActionRules.HasCounter(warband.GameInProgress, row.Warrior);

        var inventory = await _warbandService.GetWarbandEquipmentAsync(id, language);
        var history = await _warbandService.GetHistoryEntriesAsync(id);
        var gameBanner = await ApplySingleUsesAsync(warband, rows, language);

        return new RosterData(warband, recruitableArchetypes, recruitableHiredSwords, recruitableDramatisPersonae,
            bandWideSpecialRules, bandMagicSchools, warbandArchetypeNames, rows, inventory, history, gameBanner);
    }

    private readonly Core.Exchange.ExchangeService _exchange;

    /// <summary>Partage de la bande (v2, lots 2 et 3) : fichier .mordheim (bande, photos, contenu du Codex qu'elle
    /// utilise) ou QR code(s) de la bande seule, voir BaseViewModel.ShareAsync.</summary>
    [RelayCommand]
    private Task ShareWarband() => Warband is { } warband
        ? ShareAsync(warband.Name, isWarband: true, options => _exchange.ExportWarbandsAsync(new[] { warband.Id }, options))
        : Task.CompletedTask;

    /// <summary>Ouvre l'inventaire de bande dans un dialog dédié (WarbandInventoryDialog) où chaque objet
    /// peut être réattribué à un guerrier via un simple ActionSheet - toujours recharger le roster à la
    /// fermeture, quel que soit le mode de fermeture (X ou auto-fermeture sur liste vide côté dialog),
    /// même logique que OpenWarriorEditDialogAsync : le dialog persiste ses changements immédiatement,
    /// pas de distinction Enregistrer/Annuler à respecter ici.</summary>
    [RelayCommand]
    private async Task ShowInventory()
    {
        // Un Dramatis Persona n'utilise que son propre équipement (décision de l'utilisateur, recette 1.6).
        var candidates = AllActiveWarriorRows.Where(r => !r.Warrior.IsDramatisPersona).ToList();
        var dialogViewModel = new WarbandInventoryDialogViewModel(Inventory, candidates, _warbandService);
        await ShowDialogAsync(new WarbandInventoryDialog(dialogViewModel));
        await LoadAsync(WarbandId);
    }

    [RelayCommand]
    private static async Task BackAsync() => await Shell.Current.GoToAsync("..");

    [RelayCommand]
    private void ShowRoster() => ShowHistory = ShowOpponents = false;

    [RelayCommand]
    private void ShowHistoryTab()
    {
        ShowOpponents = false;
        ShowHistory = true;
    }

    [RelayCommand]
    private void ShowOpponentsTab()
    {
        ShowHistory = false;
        ShowOpponents = true;
    }

    /// <summary>Partie connectée de cette bande : adversaires à jour, onglet masqué quand elle se termine. Chez un hôte qui
    /// a fini, il reste jusqu'au départ des invités, même si la bande a lancé une partie seule.</summary>
    private void RefreshConnectedGame()
    {
        HasConnectedGame = Warband is { } warband && _lobby.IsHeldBy(warband.Id);
        if (!HasConnectedGame && ShowOpponents) ShowOpponents = false;
        Opponents.Clear();
        WaitingForOthersText = HasConnectedGame && _lobby.LocalGameFinished
            ? string.Format(Loc["LobbyWaitingOthers"], _lobby.GuestsStillIn)
            : string.Empty;
        if (!HasConnectedGame) return;
        // Cet appareil en reconnexion : présence des autres périmée, non affichée.
        var showPresence = !_lobby.IsReconnecting;
        var isHost = _lobby.Connection?.IsHost == true;
        foreach (var player in _lobby.Opponents)
            Opponents.Add(new Lobby.OpponentRow(player.Id, player.Name, player.Warband!.Name,
                string.Format(Loc["LobbyPlayerWarband"], player.Name, player.Warband.ArchetypeName, player.Warband.Rating),
                player.Connected, showPresence ? LobbyTexts.Presence(Loc, player, _lobby.DisconnectedSince(player.Id)) : string.Empty,
                showPresence,
                CanRemove: isHost && !player.Connected));
    }

    /// <summary>Après chargement : lancer la partie d'un invité quand l'hôte vient de la commencer, et finir la partie
    /// connectée une fois la Fin de partie de cette bande terminée (l'hôte attend alors les autres joueurs).</summary>
    private async Task SyncConnectedGameAsync()
    {
        if (Warband is not { } warband) return;
        if (_lobby.TakePendingStart(warband.Id) && !warband.GameInProgress) await RunStartGameAsync();
        else if (_lobby.IsPlayingWith(warband.Id) && _lobby.LocalGameStarted && !warband.GameInProgress) await _lobby.FinishLocalGameAsync();
        RefreshConnectedGame();
        await AnnounceClosedGameAsync();
    }

    /// <summary>Partie fermée par l'hôte, ou retour refusé après une coupure : prévenir, une seule fois, quand la fiche de la bande qui
    /// la jouait est à l'écran. Appelé aussi au retour sur la fiche et à la fin de son chargement : la partie a pu se fermer
    /// pendant ce temps.</summary>
    internal async Task AnnounceClosedGameAsync()
    {
        if (Warband is not { } warband || Shell.Current?.CurrentPage?.BindingContext != this) return;
        if (_lobby.TakeCloseNotice(warband.Id) is not { } reason) return;
        await ShowInfoAsync(Loc["LobbyTitle"], Loc[LobbyTexts.CloseReasonKey(reason, gameStarted: true)]);
    }

    [RelayCommand]
    private Task OpenOpponent(Lobby.OpponentRow row) => Shell.Current.GoToAsync($"{nameof(Lobby.OpponentWarbandPage)}?playerId={row.PlayerId}");

    /// <summary>« Annuler la partie » (v2, lot 4b) : la bande n'est plus « en partie », rien d'autre n'est enregistré ni
    /// défait (ce que « Avant la partie » a noté reste dans l'Historique), sauf les objets à usage unique pris pour la partie
    /// (1.6), qui restent sur la fiche. Quitte aussi la partie connectée que cette bande joue ; une partie seule lancée en
    /// attendant les invités s'annule sans y toucher.</summary>
    [RelayCommand]
    private async Task CancelGame()
    {
        if (Warband is not { GameInProgress: true } warband) return;
        // Hôte d'une partie connectée : l'annuler la ferme pour les invités, dit dans la même question (décision 7).
        if (!await Lobby.LobbyConfirmations.CancelGameAsync(_lobby.IsPlayingWith(warband.Id) ? _lobby.GuestsLeftBehind : [])) return;
        warband.GameInProgress = false;
        await _warbandService.SaveWarbandAsync(warband);
        await _warbandService.ReplaceGameItemUsesAsync(warband.Id, Array.Empty<GameItemUse>());
        if (_lobby.IsPlayingWith(warband.Id)) await _lobby.LeaveAsync();
        else _lobby.ForgetRejoin(warband.Id);
        await LoadAsync(warband.Id);
    }

    /// <summary>Quitter la partie connectée. L'hôte qui la quitte la ferme pour tous : s'il reste des invités, la
    /// confirmation dit que leurs échanges en cours passeront à la table (décision 7).</summary>
    [RelayCommand]
    private async Task LeaveConnectedGame()
    {
        var guests = _lobby.GuestsLeftBehind;
        var confirmed = guests.Count > 0
            ? await Lobby.LobbyConfirmations.CloseForAllAsync(guests)
            : await ConfirmAsync(Loc["LobbyLeaveTitle"], Loc["LobbyLeaveConfirm"], Loc["LobbyLeave"], Loc["BtnCancel"], destructive: true);
        if (confirmed) await _lobby.LeaveAsync();
    }

    /// <summary>« Retirer » (hôte) : un joueur déconnecté perd sa place, après confirmation (décisions 16 et 17).</summary>
    [RelayCommand]
    private async Task RemoveOpponent(Lobby.OpponentRow row)
    {
        if (await Lobby.LobbyConfirmations.RemovePlayerAsync(row.PlayerName, gameStarted: true)) await _lobby.RemovePlayerAsync(row.PlayerId);
    }

    /// <summary>"Rendre hostile" - Une Poignée d'Or (2026-09-01, Ulli &amp; Marquand uniquement, see
    /// WarriorRow.CanToggleHostile). Purely a manual player-facing bookkeeping toggle: the app can't
    /// detect a mid-battle secret bribe itself (see the SpecialRule's own description), so the player
    /// flips this once an enemy successfully corrupts the pair. Persists immediately (same
    /// no-Enregistrer-button convention as ShowInventory) and recomputes Rating right away, excluding
    /// their contribution while the flag is set (see LoadAsync). Bascule TOUJOURS les deux moitiés de la
    /// paire ensemble (2026-09-01, retour utilisateur) - Ulli et Marquand sont corrompus ou non comme un
    /// seul bloc dans le livre, jamais l'un sans l'autre ; tapoter la carte de l'un des deux suffit,
    /// l'autre suit automatiquement au même état (pas un toggle indépendant du sien).</summary>
    [RelayCommand]
    private async Task ToggleHostile(WarriorRow row)
    {
        if (Warband is null || IsArchived) return;

        var newValue = !row.IsHostileThisBattle;
        row.IsHostileThisBattle = newValue;
        row.Warrior.IsHostileThisBattle = newValue;
        await _warbandService.SaveWarriorAsync(row.Warrior);

        var persona = _recruitableDramatisPersonae.FirstOrDefault(p => p.Id == row.Warrior.DramatisPersonaId);
        if (persona?.PairedWithDramatisPersonaId is { } partnerId
            && DramatisPersonae.FirstOrDefault(r => r.Warrior.DramatisPersonaId == partnerId) is { } partnerRow
            && partnerRow.IsHostileThisBattle != newValue)
        {
            partnerRow.IsHostileThisBattle = newValue;
            partnerRow.Warrior.IsHostileThisBattle = newValue;
            await _warbandService.SaveWarriorAsync(partnerRow.Warrior);
        }

        Rating = AllActiveWarriorRows.Where(r => !r.Warrior.IsHostileThisBattle).Sum(r => WarbandRatingRules.WarriorContribution(
            r.Warrior.IsLargeCreature, r.Warrior.Experience, r.Warrior.HeadCount, r.Warrior.HiredSwordBaseRating, r.Warrior.DramatisPersonaRatingBonus));
    }

    // AllowConcurrentExecutions : une seule commande pour toutes les cartes, qui se griseraient sinon à chaque appui.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task AddEnemyOutOfAction(WarriorRow row) => ChangeEnemiesOutOfActionAsync(row, 1);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RemoveEnemyOutOfAction(WarriorRow row) => ChangeEnemiesOutOfActionAsync(row, -1);

    /// <summary>Enregistré à chaque appui : l'appli peut être fermée en pleine partie.</summary>
    private async Task ChangeEnemiesOutOfActionAsync(WarriorRow row, int delta)
    {
        if (!row.HasEnemiesCounter || row.EnemiesOutOfAction + delta < 0) return;
        row.EnemiesOutOfAction += delta;
        row.Warrior.EnemiesOutOfAction = row.EnemiesOutOfAction;
        await _warbandService.AddEnemiesOutOfActionAsync(row.Warrior.Id, delta);
    }

    [RelayCommand]
    private async Task EditWarrior(WarriorRow row)
    {
        if (Warband is null) return;

        var w = row.Warrior;
        // Copie exhaustive de TOUS les champs de Warrior - SaveWarriorAsync fait un UPDATE complet
        // (warrior.ToEntity()), donc un champ oublié ici est silencieusement remis à sa valeur par
        // défaut au premier Enregistrer (bug trouvé en ajoutant les 3 champs Franc-Tireur ci-dessous :
        // IsLargeCreature/GainsExperience/IsLeader/AllowedSkillCategories/CanUseEquipment/tous les Max*/
        // tous les Starting*/IncreasedCharacteristics/SickGamesRemaining/Hatreds manquaient déjà tous,
        // silencieusement effacés à chaque édition - CanUseEquipment=false est précisément ce qui masque
        // le bouton "+" équipement d'un Franc-Tireur, donc ce trou touchait directement la nouvelle
        // fonctionnalité, pas seulement un bug préexistant sans rapport). Même classe de bug trouvée en
        // passant le 2026-09-01 en câblant IsHostileThisBattle (Une Poignée d'Or) :
        // DramatisPersonaId/DramatisPersonaRatingBonus manquaient déjà tous les deux - éditer un guerrier
        // recruté depuis le catalogue Dramatis Personae via ce bouton Éditer effaçait silencieusement son
        // lien vers son personnage catalogue au premier Enregistrer. Corrigé au passage.
        var copy = new Warrior
        {
            Id = w.Id,
            WarbandId = w.WarbandId,
            WarriorArchetypeId = w.WarriorArchetypeId,
            HiredSwordId = w.HiredSwordId,
            HiredSwordBaseRating = w.HiredSwordBaseRating,
            HiredSwordUpkeepPrepaid = w.HiredSwordUpkeepPrepaid,
            DramatisPersonaId = w.DramatisPersonaId,
            DramatisPersonaRatingBonus = w.DramatisPersonaRatingBonus,
            IsHostileThisBattle = w.IsHostileThisBattle,
            EnemiesOutOfAction = w.EnemiesOutOfAction,
            Name = w.Name,
            PhotoPath = w.PhotoPath,
            IsHero = w.IsHero,
            Cost = w.Cost,
            Experience = w.Experience,
            Status = w.Status,
            SickGamesRemaining = w.SickGamesRemaining,
            HeadCount = w.HeadCount,
            Movement = w.Movement,
            MovementOverride = w.MovementOverride,
            WeaponSkill = w.WeaponSkill,
            BallisticSkill = w.BallisticSkill,
            Strength = w.Strength,
            Toughness = w.Toughness,
            Wounds = w.Wounds,
            Initiative = w.Initiative,
            Attacks = w.Attacks,
            Leadership = w.Leadership,
            StartingMovement = w.StartingMovement,
            StartingWeaponSkill = w.StartingWeaponSkill,
            StartingBallisticSkill = w.StartingBallisticSkill,
            StartingStrength = w.StartingStrength,
            StartingToughness = w.StartingToughness,
            StartingWounds = w.StartingWounds,
            StartingInitiative = w.StartingInitiative,
            StartingAttacks = w.StartingAttacks,
            StartingLeadership = w.StartingLeadership,
            EquipmentListId = w.EquipmentListId,
            CanUseEquipment = w.CanUseEquipment,
            AllowedSkillCategories = w.AllowedSkillCategories,
            Equipment = w.Equipment,
            Skills = w.Skills,
            Injuries = w.Injuries,
            Hatreds = w.Hatreds,
            Spells = w.Spells,
            Mutations = w.Mutations,
            Animal = w.Animal,
            IsLargeCreature = w.IsLargeCreature,
            GainsExperience = w.GainsExperience,
            IsLeader = w.IsLeader,
            CastsAsSuccessor = w.CastsAsSuccessor,
            HasPendingSuccessorSpell = w.HasPendingSuccessorSpell,
            ExtraMagicSchoolId = w.ExtraMagicSchoolId,
            AddictedToEquipmentItemId = w.AddictedToEquipmentItemId,
            GainedSpecialRuleIds = new List<int>(w.GainedSpecialRuleIds),
            MaxMovement = w.MaxMovement,
            MaxWeaponSkill = w.MaxWeaponSkill,
            MaxBallisticSkill = w.MaxBallisticSkill,
            MaxStrength = w.MaxStrength,
            MaxToughness = w.MaxToughness,
            MaxWounds = w.MaxWounds,
            MaxInitiative = w.MaxInitiative,
            MaxAttacks = w.MaxAttacks,
            MaxLeadership = w.MaxLeadership,
            IncreasedCharacteristics = w.IncreasedCharacteristics
        };

        var archetype = _recruitableArchetypes.FirstOrDefault(a => a.Id == w.WarriorArchetypeId);
        var hiredSword = _recruitableHiredSwords.FirstOrDefault(h => h.Id == w.HiredSwordId);
        await OpenWarriorEditDialogAsync(copy, archetype, hiredSword);
    }

    /// <summary>Ouvre WarriorEditDialog sur warrior (déjà en base - un guerrier fraîchement recruté ou
    /// une copie défensive d'un guerrier existant, voir RecruitWarriorAsync/EditWarrior) et applique le
    /// résultat - factorisé ici, les deux appelants ne différaient que par la provenance du Warrior.
    /// hiredSword non-null seulement pour un guerrier
    /// recruté d'un Franc-Tireur (archetype reste alors null, voir Warrior.IsHiredSword) - son école de
    /// magie propre (HiredSword.MagicSchool, ex. le Sorcier) prime sur celle de la bande.</summary>
    private async Task OpenWarriorEditDialogAsync(Warrior warrior, WarriorArchetype? archetype, HiredSword? hiredSword)
    {
        if (Warband is null) return;

        var isSpellcaster = archetype?.IsSpellcaster == true || hiredSword?.MagicSchool is not null || warrior.CastsAsSuccessor
            || warrior.ExtraMagicSchoolId is not null;
        var isMutant = archetype?.CanBuyMutations ?? false;
        var archetypeRules = archetype?.SpecialRules ?? hiredSword?.SpecialRules ?? new List<SpecialRule>();
        var specialRules = _bandWideSpecialRules.Concat(archetypeRules).DistinctBy(r => r.Id).ToList();
        // École(s) proposée(s) au picker de sort : celles DE LA BANDE pour un guerrier normal, mais la
        // seule école PROPRE au Franc-Tireur pour lui (voir HiredSword.MagicSchoolId) - jamais les deux
        // mélangées, un Franc-Tireur n'a pas accès aux écoles de la bande qui l'engage.
        // Un guerrier qui a appris une école en propre (Magie Mineure du Grimoire) garde les écoles calculées sur sa carte.
        var rowSchools = AllActiveWarriorRows.FirstOrDefault(r => r.Warrior.Id == warrior.Id)?.MagicSchools.ToList();
        var magicSchools = hiredSword?.MagicSchool is { } hiredSwordSchool ? new List<MagicSchool> { hiredSwordSchool }
            : warrior.ExtraMagicSchoolId is not null && rowSchools is { Count: > 0 } ? rowSchools : _bandMagicSchools;

        WarriorEditDialogViewModel NewViewModel() => new(warrior, Loc["WarriorEditTitle"], Warband, _warbandService,
            _libraryService, _detailDialogs, _equipmentPicker, _skillPicker, _injuryPicker, _spellPicker, isSpellcaster, magicSchools,
            _mutationPicker, isMutant, specialRules);

        // Crayon (2026-11-14) : d'abord la page légère, photo et nom ; « Corriger la fiche » l'enregistre puis ouvre la
        // correction complète, sur le même guerrier. Ni l'une ni l'autre ne touche à la trésorerie.
        var quick = NewViewModel();
        var saved = await ShowFormAsync(new WarriorQuickEditForm(quick));
        await ApplyWarriorEditAsync(warrior, quick, saved == true);

        if (quick.WantsCorrection)
        {
            var correction = NewViewModel();
            var corrected = await ShowFormAsync(new WarriorEditForm(correction));
            await ApplyWarriorEditAsync(warrior, correction, corrected == true);
        }

        // Recharger dès que quelque chose a été écrit, même si le formulaire a été annulé : équipement, compétences,
        // blessures... de la correction sont écrits immédiatement, indépendamment d'Enregistrer/Annuler. Rien
        // d'écrit (consultation, annulation sans effet) : pas de rechargement.
        if (!IsUpToDate) await Loading.RunAsync(() => LoadAsync(Warband.Id));
    }

    /// <summary>Enregistre le profil (nom, photo, caractéristiques) si le formulaire l'a été, et range les fichiers
    /// photo. Un guerrier retiré (WasDeleted) n'existe plus en base : rien à enregistrer, et rien n'est remboursé -
    /// c'est une correction, la mort d'un guerrier passe par la Fin de partie.</summary>
    private async Task ApplyWarriorEditAsync(Warrior warrior, WarriorEditDialogViewModel viewModel, bool saved)
    {
        if (saved && !viewModel.WasDeleted)
            await Loading.RunAsync(() => _warbandService.SaveWarriorAsync(warrior));
        viewModel.FinalizePhoto(saved && !viewModel.WasDeleted);
    }

    // Puces de la carte guerrier (Règles spéciales/Blessures/Sorts/Mutations/Monture/Équipement/
    // Compétences) tapables - ouvrent le même dialog récap en lecture seule que la Bibliothèque/le
    // recrutement, via IDetailDialogService (voir ce service pour pourquoi il existe : cette
    // résolution de restrictions était dupliquée à la main dans ~28 endroits avant lui).
    [RelayCommand]
    private Task ShowSpecialRuleDetail(SpecialRuleChip chip) => _detailDialogs.ShowSpecialRuleDetailDialogAsync(chip.Item);

    /// <summary>Haine section : contrairement à ShowSpecialRuleDetail (qui ouvre la vraie fiche catalogue
    /// de la règle source), ce recap est volontairement générique - la règle de Haine elle-même
    /// (relance des jets Pour Toucher au 1er round) est toujours la même quel que soit ce qui l'accorde
    /// (Rancune ou une règle spéciale de bande), donc pas de Item à résoudre ici (voir
    /// WarriorHatredChip). chip.Name ("Haine : X") sert de titre, la cible reste donc visible.</summary>
    [RelayCommand]
    private Task ShowHatredDetail(WarriorHatredChip chip) =>
        ShowDialogAsync(new ChipDetailDialog(new ChipDetailDialogViewModel(chip.Name, Loc["HatredRuleDescription"])));

    /// <summary>Tap sur la miniature de la carte guerrier : la photo en grand s'il y en a une, sinon (silhouette)
    /// raccourci vers la fiche guerrier pour en ajouter une - sauf carte figée (mort/retraité), où la
    /// silhouette ne mène nulle part.</summary>
    [RelayCommand]
    private Task ShowWarriorPhoto(WarriorRow row)
    {
        if (row.PhotoSource is { } photo)
            return ShowDialogAsync(new WarriorPhotoDialog(new WarriorPhotoDialogViewModel(row.Warrior.Name, photo)));
        return row.IsEditable ? EditWarrior(row) : Task.CompletedTask;
    }

    [RelayCommand]
    private Task ShowInjuryDetail(InjuryChipGroup group) => _detailDialogs.ShowInjuryDetailDialogAsync(group.Representative.Item);

    [RelayCommand]
    private Task ShowSpellDetail(WarriorSpell spell) => _detailDialogs.ShowSpellDetailDialogAsync(spell.Item);

    [RelayCommand]
    private Task ShowMutationDetail(WarriorMutation mutation) => _detailDialogs.ShowMutationDetailDialogAsync(mutation.Item);

    [RelayCommand]
    private Task ShowAnimalDetail(EquipmentItem animal) => _detailDialogs.ShowEquipmentDetailDialogAsync(animal);

    [RelayCommand]
    private Task ShowEquipmentDetail(WarriorEquipment equipment) =>
        _detailDialogs.ShowEquipmentDetailDialogAsync(equipment.Item, equipment.MaterialRule, equipment.FoundValueOverride, equipment.BlessingRule);

    [RelayCommand]
    private Task ShowSkillDetail(WarriorSkill skill) => _detailDialogs.ShowSkillDetailDialogAsync(skill.Item);

    /// <summary>École de magie de la bande (puce band-wide, pas liée à un guerrier précis) - même popup
    /// Nom+Description+Sorts que WarbandArchetypeDetailDialogViewModel.ShowMagicSchoolDetail, pas de
    /// XxxDetailDialog dédié pour MagicSchool dans IDetailDialogService (voir ChipDetailDialogViewModel).</summary>
    [RelayCommand]
    private async Task ShowMagicSchoolDetail(MagicSchool school)
    {
        var language = LocalizationService.Instance.Language;
        var spells = (await _libraryService.GetSpellsAsync(language)).Where(s => s.MagicSchoolId == school.Id).ToList();
        await ShowDialogAsync(new ChipDetailDialog(new ChipDetailDialogViewModel(school.Name, school.Description, spells)));
    }

    /// <summary>Détache une partie d'un groupe d'Hommes de main existant dans un nouveau groupe (même
    /// profil, XP et équipement par modèle), pour l'équiper ensuite différemment - retour utilisateur
    /// 2026-11-02 ("impossible de séparer les goules pour faire des groupes différents"). Même invite que
    /// SplitHenchmanGroupDraft du recrutement, ici sur un groupe déjà en base.</summary>
    /// <summary>Retire des figurines d'un groupe d'Hommes de main sans supprimer le groupe (une figurine
    /// perdue hors du wizard de Fin de Partie, qui gère déjà ses propres morts) - retour utilisateur
    /// 2026-11-02 ("je vois pas où le supprimer sans supprimer le groupe entier"). Le groupe garde au moins
    /// une figurine : pour le perdre en entier, passer par la fiche du guerrier.</summary>
    // AllowConcurrentExecutions : une seule instance de commande pour tous les boutons du roster - sans
    // ça, tous les autres se grisent tant que l'invite de l'un est ouverte.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RemoveHenchmanFigures(WarriorRow row)
    {
        if (Warband is null || !row.CanManageGroup) return;
        var group = row.Warrior;

        var input = await ShowPromptAsync(Loc["WarbandsRemoveFiguresTitle"], string.Format(Loc["WarbandsRemoveFiguresPrompt"], group.Name, group.HeadCount - 1), initialValue: "1");
        if (!int.TryParse(input, out var removed) || removed <= 0 || removed >= group.HeadCount) return;

        await Loading.RunAsync(async () =>
        {
            group.HeadCount -= removed;
            await _warbandService.SaveWarriorAsync(group);
            await _warbandService.AddHistoryEntryAsync(Warband.Id, string.Format(Loc["HistoryHenchmanDeathSentence"], group.Name, removed, group.HeadCount));
            await LoadAsync(Warband.Id);
        });
    }

    [RelayCommand]
    private async Task AddNote()
    {
        if (Warband is null) return;

        var text = await ShowPromptAsync(Loc["HistoryNotePromptTitle"], Loc["PromptName"]);
        if (string.IsNullOrWhiteSpace(text)) return;

        await _warbandService.AddHistoryEntryAsync(Warband.Id, text);
        var history = await _warbandService.GetHistoryEntriesAsync(Warband.Id);
        HistoryEntries = new ObservableCollection<HistoryEntry>(history);
    }

}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using MordheimLedgerApp.Components;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Features.Library.EquipmentItems.CreateEdit;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Library.EquipmentItems;

public partial class EquipmentItemViewModel : BaseViewModel
{
    private readonly ILibraryService _libraryService;
    private readonly IDetailDialogService _detailDialogs;
    private readonly IEquipmentPickerNavigationService _pickerNavigation;
    private readonly IWarbandArchetypePickerService _warbandPicker;
    private readonly ISpecialRulePickerService _specialRulePicker;
    private List<EquipmentItem> _allItems = new();
    private List<WarbandArchetype> _warbandArchetypes = new();

    /// <summary>Sections of the grid, one per EquipmentCategory - always grouped internally (cf.
    /// SpellViewModel.SpellGroups), the header is just hidden outside the "All" filter where it'd be
    /// redundant with the filter button already shown above (see ShowGroupHeaders).</summary>
    [ObservableProperty]
    private PagedGroupCollection<EquipmentItemGroup, EquipmentItemRow> equipmentItemGroups = new();

    /// <summary>Group headers are redundant once a single category is picked (its name is already on
    /// the filter button) - only shown for the "All" filter, cf. SpellViewModel.ShowGroupHeaders.</summary>
    public bool ShowGroupHeaders => SelectedCategory is null;

    // IsSelected porté par la ligne (SelectionMode="None"), pas la sélection native - cf.
    // SelectableGridItemBorderStyle.
    [ObservableProperty]
    private EquipmentItemRow? selectedRow;

    /// <summary>Le vrai critère de filtre - null = Tout. Distinct de SelectedCategoryLabel (juste
    /// l'affichage) : comparer des libellés résolus par LocalizationService cassait le filtre au
    /// changement de langue (le libellé "Tout" figé dans l'ancienne langue ne correspondait plus à
    /// rien après un rechargement en LoadData, filtrant silencieusement la liste à vide).</summary>
    [ObservableProperty]
    private EquipmentCategory? selectedCategory;

    [ObservableProperty]
    private string selectedCategoryLabel = string.Empty;

    /// <summary>Set by EquipmentItemSelectorPage right after construction: en mode picker, un tap
    /// bascule la sélection d'une ligne (liseré bleu, plusieurs lignes à la fois) au lieu du
    /// remplacement à une seule ligne utilisé par l'onglet Library (IsCrud) pour Éditer/Supprimer.</summary>
    public bool IsSelectorMode { get; set; }

    /// <summary>Multi-sélection en mode picker uniquement - alimentée par Select, vidée par ApplyFilter.</summary>
    public ObservableCollection<EquipmentItemRow> SelectedRows { get; } = new();

    public bool HasSelectedRows => SelectedRows.Count > 0;

    /// <summary>Null (Library CRUD tab) = no filter. Non-null (picker mode, set by
    /// EquipmentPickerService before construction) = picker mode is active. Only directly consulted for
    /// filtering when AllowedEquipmentListItemIds is null (the EquipmentList editor's "add item"
    /// picker) - see ApplyFilter.</summary>
    public int? AllowedWarbandArchetypeId { get; set; }

    /// <summary>Narrows RestrictedToWarriorArchetypeIds-tagged items within either channel below to just
    /// this warrior - null = no further narrowing (e.g. the EquipmentList editor's own "add item"
    /// picker, which isn't scoped to one specific warrior).</summary>
    public int? AllowedWarriorArchetypeId { get; set; }

    /// <summary>Set only by the roster recruit/purchase picker (EquipmentPickerService, when the
    /// recruit has an assigned EquipmentList) - member item ids of that list. When set, this is the
    /// SOLE source of truth for what the recruit may buy: the list is what "usable by this warrior"
    /// means, so Rare items a warrior can access must themselves be added as list members (with
    /// RestrictedToWarriorArchetypeIds narrowing them within a list shared by several archetypes, e.g.
    /// Holy Tome in the Witch Hunter list - Warrior-Priest only). AllowedWarbandArchetypeId is only
    /// consulted when this is null, i.e. the EquipmentList editor's own "add item" picker, which has no
    /// list of its own yet and needs the broad "common + this band's own items" browse instead.</summary>
    public HashSet<int>? AllowedEquipmentListItemIds { get; set; }

    /// <summary>Set by EquipmentPickerService for WarbandEditDialogViewModel's rules-applied mode (user
    /// request 2026-09-24 - a warband being created buys from its equipment list only): EVERY category is
    /// restricted to AllowedEquipmentListItemIds, not just weapons/armour, and nothing outside the list is
    /// offered - Rare list members included (a list's own Rare item, e.g. the Mercenaries' Pistol, is
    /// buyable at creation). A warrior with no list at all falls back to the broad band browse, Common
    /// items only - no Rare item outside a list either way. False everywhere else.</summary>
    public bool EquipmentListOnly { get; set; }

    /// <summary>Set only by the roster recruit/purchase picker (EquipmentPickerService) when a gold
    /// budget applies to this purchase - null (Library CRUD tab, EquipmentList editor's own "add item"
    /// picker) hides BudgetDisplay entirely. The gold available BEFORE this picker session, not yet
    /// debited.</summary>
    public int? AvailableGold { get; set; }

    /// <summary>Cost multiplier applied to BudgetDisplay's running total - a henchman row's effectif for
    /// a grouped purchase (WarbandEditDialogViewModel.AddEquipment), 1 for an individual purchase.</summary>
    public int UnitCount { get; set; } = 1;

    /// <summary>Set by the caller alongside AvailableGold - true when the target (warrior/henchman group)
    /// already carries a free dagger (EquipmentItem.IsFreeDagger), so the Dagger tile shows its normal
    /// price instead of "Gratuit"/"Free" - see EquipmentItemRow.IsFreeForThisPurchase.</summary>
    public bool AlreadyHasFreeDagger { get; set; }

    /// <summary>Set by EquipmentPickerService (before LoadData) when the caller wants the picker locked
    /// onto one category - e.g. WarriorEditDialogViewModel.SelectAnimal reuses this same picker pre-
    /// filtered to Animals instead of a separate Animal-only picker. Non-null hides the category-change
    /// button (see EquipmentItemView.xaml) and forces SelectedCategory to this value in LoadData.</summary>
    public EquipmentCategory? LockedCategory { get; set; }

    public bool IsCategoryLocked => LockedCategory.HasValue;

    /// <summary>Set by EquipmentPickerService (before LoadData) for the End of Game "Objets rares" step -
    /// excludes common (Rarity null) MissileWeapon/BlackPowderWeapon/Armour items, which have no search
    /// path at all in that context (no Rarity to roll against, and Gromril/Ithilmar only apply to melee
    /// weapons - any melee weapon, common or rare): showing them would just be dead-end
    /// clutter. Every other category (MeleeWeapon - common ones ARE searchable via a material - Misc/
    /// Consumable/etc.) and any genuinely Rare item regardless of category stay visible - user request
    /// 2026-08-28, explicit that the restriction is "juste pour les armes/armure", not the whole
    /// catalog. False everywhere else.</summary>
    public bool RareSearchMode { get; set; }

    /// <summary>Set by EquipmentPickerService (before LoadData) when the caller wants at most one item
    /// picked at a time (e.g. the End of Game "Objets rares" step - a Hero nominates ONE item to attempt
    /// their single roll against, "You may also only make one roll for each Hero"). Tapping a new tile
    /// replaces any previous selection instead of adding to it - see Select. False everywhere else
    /// (Library CRUD tab, every normal multi-item purchase picker).</summary>
    public bool SingleSelectMode { get; set; }

    /// <summary>Set by EquipmentPickerService (before LoadData) for the End of Game "Recrutement" step -
    /// a newly hired recruit "can only buy Common items from his warband's equipment chart freely...
    /// may only be given Rare items if the warband can obtain them via the normal trading rules"
    /// (rulebook, "New Recruits") - excludes every item with a Rarity value (EquipmentItem.Rarity.
    /// HasValue), regardless of category or AllowedEquipmentListItemIds membership. False everywhere
    /// else (every other picker still lets a Rare list member through).</summary>
    public bool CommonOnly { get; set; }

    /// <summary>Set by EquipmentPickerService (before LoadData) - true (défaut, inchangé) laisse le "+"
    /// créer un nouvel objet catalogue directement depuis le sélecteur (achat/recrutement classique
    /// d'une bande). False pour tous les sélecteurs du wizard Fin de Partie (2026-09-23, retour
    /// utilisateur - "dans les sélecteurs du end of game, on ne doit pas avoir le + pour créer un
    /// nouvel élément") : créer un objet catalogue à la volée n'a pas sa place au milieu de ce wizard
    /// (Achat/Vente, Recrutement, Objets rares - PickRareEquipmentAsync le pose toujours à false, jamais
    /// exposé en paramètre puisque exclusif à ce contexte). Sans effet en mode CRUD (Bibliothèque), qui
    /// a son propre bouton "+" séparé (IsCrud, toujours visible).</summary>
    public bool AllowCreate { get; set; } = true;

    /// <summary>Set by EquipmentPickerService (before LoadData) when the caller wants a "Réserve" section
    /// pinned at the top of the picker, listing items the warband already has in stock - keyed by
    /// EquipmentItem.Id. Quantity is summed across materials (still just one tile per Item, not per
    /// variant - EquipmentItemRow/EquipmentItemView show one tile per Item), but MaterialRule carries a
    /// REPRESENTATIVE material for that stock when one exists (ex. Gromril, or a dedicated "Ornate Weapon"
    /// rule for an Exploration find) - retour utilisateur 2026-09-21, "dans le sélecteur on affiche aussi
    /// si il y a un matériau sur l'arme" - shown as a name suffix (EquipmentItemRow.NameDisplay). Null
    /// (every other picker) omits the section entirely.</summary>
    public IReadOnlyDictionary<int, (int Quantity, SpecialRule? MaterialRule)>? ReserveQuantities { get; set; }

    /// <summary>Guerrier pour qui on achète (fiche guerrier, WarriorEditDialogViewModel.AddEquipment) - null
    /// partout ailleurs. Avec une liste d'équipement (AllowedEquipmentListItemIds), une arme ou armure hors
    /// liste qu'une de ses compétences ouvre (Entraînement aux Armes, Expert en Armes...) reste proposée,
    /// dans un groupe « Ouvert par … » à part, au lieu d'être masquée. Qui ouvre quoi est décidé par
    /// Core.Rules.EquipmentEligibility.AccessFor, pas ici. C'est la règle : pas de message ambre.</summary>
    public Warrior? ForWarrior { get; set; }

    /// <summary>Achat pour la Réserve (maquette « Achat vers la Réserve ») : la bande, pour afficher sur chaque
    /// tuile d'arme ou d'armure qui peut la porter (Core.Rules.EquipmentEligibility.CarriersOf). Rien n'est
    /// filtré : « Personne » reste achetable, juste grisé.</summary>
    public IReadOnlyList<EquipmentCarrier>? Carriers { get; set; }

    /// <summary>Objets admis par ApplyFilter seulement parce qu'une compétence de ForWarrior les ouvre, avec
    /// le nom de cette compétence (titre de leur groupe).</summary>
    private readonly Dictionary<int, string> _openedBySkill = new();

    private readonly HashSet<int> _createdHere = new();

    public bool ShowBudget => AvailableGold.HasValue;

    /// <summary>Stepper -/+ par tuile : seulement là où un budget s'applique (ShowBudget) ET où plusieurs
    /// exemplaires ont un sens - jamais en SingleSelectMode (ex. Objets rares du wizard Fin de Partie, un
    /// seul objet recherché par Héros), où "+" contournait en plus la sélection unique (IncrementQuantity
    /// ajoute la tuile sans désélectionner les autres, contrairement à Select) - retour utilisateur
    /// 2026-09-24. Pour un groupe d'Hommes de main, la quantité est PAR MODÈLE (deux dagues chacun, Support #6) et le
    /// coût est multiplié par UnitCount.</summary>
    public bool ShowQuantityStepper => ShowBudget && !SingleSelectMode;

    /// <summary>Live "spent this session / remaining" line, recomputed on every Select/quantity change -
    /// ignores any material-rule cost multiplier (Gromril...), only decided by the caller after the
    /// picker closes, so this is an estimate, not the exact final cost. Sums EquipmentItemRow.TotalCost
    /// (Quantity-aware, and free-dagger-aware), not a flat per-row unit price.</summary>
    public string BudgetDisplay
    {
        get
        {
            var spent = SelectedRows.Sum(r => r.TotalCost) * UnitCount;
            return string.Format(Loc["EquipmentPickerBudgetDisplay"], spent, (AvailableGold ?? 0) - spent);
        }
    }

    public EquipmentItemViewModel(ILibraryService libraryService, IDetailDialogService detailDialogs, IEquipmentPickerNavigationService pickerNavigation,
        IWarbandArchetypePickerService warbandPicker, ISpecialRulePickerService specialRulePicker)
    {
        _libraryService = libraryService;
        _detailDialogs = detailDialogs;
        _pickerNavigation = pickerNavigation;
        _warbandPicker = warbandPicker;
        _specialRulePicker = specialRulePicker;
        selectedCategoryLabel = Loc["LibFilterAll"];

        // Voir WarbandArchetypeViewModel - rechargement explicite requis sur changement de langue
        // (onglet TabBar gardé en mémoire par Shell).
        WeakReferenceMessenger.Default.Register<LanguageChangedMessage>(this,
            (r, m) => _ = ((EquipmentItemViewModel)r).LoadData());
    }

    public async Task InitializeAsync() => await Loading.RunAsync(LoadData);

    /// <summary>Gromril/Ithilmar (les seules SpecialRule avec CostMultiplier+Rarity, même filtre que
    /// Gromril/Ithilmar, the only materials with a Rarity) - chargé UNIQUEMENT quand RareSearchMode
    /// est actif (seul appelant qui en a besoin, voir ApplyFilter), jamais interrogé pour les 9 autres
    /// usages de ce picker partagé.</summary>
    private List<SpecialRule> _rareMaterialOptions = new();

    private async Task LoadData()
    {
        _allItems = await _libraryService.GetEquipmentItemsAsync(LocalizationService.Instance.Language);
        _warbandArchetypes = await _libraryService.GetWarbandArchetypesAsync(LocalizationService.Instance.Language);
        if (RareSearchMode)
        {
            var specialRules = await _libraryService.GetSpecialRulesAsync(LocalizationService.Instance.Language);
            _rareMaterialOptions = specialRules.Where(r => r.CostMultiplier.HasValue && r.Rarity.HasValue).ToList();
        }
        if (LockedCategory is { } locked) SelectedCategory = locked;
        RefreshSelectedCategoryLabel();
        ApplyFilter();
    }

    /// <summary>Recompute le libellé affiché depuis SelectedCategory (le vrai critère) - à refaire à
    /// chaque LoadData puisque le texte dépend de la langue courante.</summary>
    private void RefreshSelectedCategoryLabel() =>
        SelectedCategoryLabel = SelectedCategory is { } category ? CategoryLabel(category) : Loc["LibFilterAll"];

    partial void OnSelectedCategoryChanged(EquipmentCategory? value) => OnPropertyChanged(nameof(ShowGroupHeaders));

    private void ApplyFilter()
    {
        IEnumerable<EquipmentItem> filtered = _allItems;
        if (SelectedCategory is { } category)
            filtered = filtered.Where(i => i.Category == category);
        if (RareSearchMode)
        {
            var weaponOrArmourWithNoSearchPath = new[]
                { EquipmentCategory.MissileWeapon, EquipmentCategory.BlackPowderWeapon, EquipmentCategory.Armour };
            filtered = filtered.Where(i => i.Rarity.HasValue || i.Category == EquipmentCategory.MeleeWeapon
                || !weaponOrArmourWithNoSearchPath.Contains(i.Category));
        }
        if (AllowedWarbandArchetypeId is { } warbandId)
        {
            // Les Artefacts Magiques ne se trouvent que via la table dédiée de l'Exploration - jamais
            // achetables ni ajoutables à une liste d'équipement de départ (demande explicite de
            // l'utilisateur, 2026-08-20). Ne s'applique qu'ici (contexte "achat"/liste, jamais au Codex/
            // CRUD ci-dessus où AllowedWarbandArchetypeId reste null) - la consultation en lecture seule
            // du Codex les affiche normalement. Même exclusion pour IsUniqueArtefact (ex. l'épée d'Aenur,
            // Ienh-Khain) - un objet unique propre à un seul Dramatis Persona, jamais achetable non plus,
            // mais qui n'appartient à aucune des 6 Artefacts Magiques canoniques de la table d'Exploration
            // (voir EquipmentCategory.MagicalArtefact, réservé à celle-ci - décision utilisateur 2026-08-31
            // de ne pas réutiliser cette catégorie pour ce cas). Même principe pour IsExplorationOnly (ex.
            // Manuel d'Entraînement, Pierres de Quartz, Améthyste, Collier) : trouvés uniquement via
            // l'Exploration (Bijoutier etc.), jamais vendus par un marchand - certains n'ont même pas de
            // Rarity renseignée (donc passeraient le filtre CommonOnly sans cette exclusion). Champ DÉDIÉ,
            // pas une réutilisation d'IsSellable (retour utilisateur 2026-09-05 - "dans le json c'est pas
            // explicite... je veux mettre un objet non achetable comme je fais ?" - les deux notions sont
            // des faits séparés sur un même objet : IsSellable dit "revendable", IsExplorationOnly dit "pas
            // achetable au départ", voir EquipmentItem.IsExplorationOnly's own doc).
            filtered = filtered.Where(i => i.Category != EquipmentCategory.MagicalArtefact && !i.IsUniqueArtefact && !i.IsExplorationOnly);

            bool WarriorOk(EquipmentItem i) => i.RestrictedToWarriorArchetypeIds.Count == 0
                || (AllowedWarriorArchetypeId is { } wa && i.RestrictedToWarriorArchetypeIds.Contains(wa));

            bool BroadBandScoped(EquipmentItem i) =>
                i.RestrictedToWarbandArchetypeIds.Count == 0 || i.RestrictedToWarbandArchetypeIds.Contains(warbandId);

            if (EquipmentListOnly)
            {
                filtered = AllowedEquipmentListItemIds is { } strictListIds
                    ? filtered.Where(i => strictListIds.Contains(i.Id) && WarriorOk(i))
                    : filtered.Where(i => BroadBandScoped(i) && !i.Rarity.HasValue);
            }
            else if (AllowedEquipmentListItemIds is { } listIds)
            {
                // Seules les armes/armures sont vraiment rattachées à une liste d'équipement - le reste du
                // catalogue (Divers/Consommable/Drogues/Munitions/Montures) vient du Trading Post général,
                // jamais listé nulle part, donc pas à restreindre par liste (retour utilisateur 2026-08-28,
                // étendu 2026-09-21 : "la liste des items dispo n'est pas limitée aux items que l'on peut
                // équiper... on bloque juste si une arme ou une armure n'est pas présent dans la liste
                // d'équipement du personnage" - ce même principe, jusque-là réservé à RareSearchMode, doit
                // s'appliquer aussi au picker de recrutement/achat normal, pas seulement à la recherche
                // d'Objets rares). Repasse sur le large "commun + objets de la bande" habituel pour tout le
                // reste, qui exclut déjà correctement un objet restreint à une AUTRE bande (ex. Marteau des
                // Sorcières pour des Skavens) via RestrictedToWarbandArchetypeIds, sans rapport avec les
                // listes.
                var listScopedCategories = new[]
                    { EquipmentCategory.MeleeWeapon, EquipmentCategory.MissileWeapon, EquipmentCategory.BlackPowderWeapon, EquipmentCategory.Armour };
                _openedBySkill.Clear();
                bool OpenedForWarrior(EquipmentItem i)
                {
                    // Une ouverture par compétence ne lève que la liste d'équipement : un objet réservé à une
                    // autre bande ou à un autre type de guerrier reste masqué (maquette « Sélecteur
                    // d'équipement »).
                    if (ForWarrior is null || !BroadBandScoped(i) || !WarriorOk(i)) return false;
                    var access = EquipmentEligibility.AccessFor(i, ForWarrior, listIds);
                    if (access.Kind != EquipmentAccessKind.OpenedBySkill) return false;
                    _openedBySkill[i.Id] = access.SkillName ?? string.Empty;
                    return true;
                }
                filtered = filtered.Where(i => listScopedCategories.Contains(i.Category)
                    ? (listIds.Contains(i.Id) && WarriorOk(i)) || OpenedForWarrior(i)
                    : BroadBandScoped(i)).ToList();
            }
            else
            {
                // Broad warband-scoped browse (EquipmentList editor's own "add item" picker, or a
                // warrior with no assigned list) - common pool + this band's own items, unchanged from
                // before EquipmentList existed.
                filtered = filtered.Where(BroadBandScoped);
            }
        }

        // Certains objets ont une disponibilité conditionnelle à la composition de la bande (ex.
        // Champignons Bonnets de Fou, Rare 9 - "Common if warband includes Goblins", retour utilisateur
        // 2026-09-05) : Rare pour tout le monde, mais Commun dès qu'on achète POUR un guerrier restreint
        // (RestrictedToWarriorArchetypeIds) éligible - même signal qu'AllowedWarriorArchetypeId utilisé
        // par WarriorOk ci-dessus, réévalué ici plutôt que remonté hors de son scope local. Approximation
        // délibérée : "acheter pour CE guerrier précis" plutôt qu'une vraie recherche "la bande possède
        // déjà un Gobelin dans son roster" (pas de contexte roster complet disponible ici) - suffisant
        // pour le cas réel (équiper un guerrier restreint déjà recruté), pas encore pour un achat général
        // en réserve (étape Achat/Vente) sans guerrier précis visé.
        if (CommonOnly)
            filtered = filtered.Where(i => !i.Rarity.HasValue
                || (i.RestrictedToWarriorArchetypeIds.Count > 0 && AllowedWarriorArchetypeId is { } commonWa && i.RestrictedToWarriorArchetypeIds.Contains(commonWa)));

        // Un objet créé par le « + » de ce sélecteur reste proposé même hors de la liste d'équipement ou de la
        // catégorie filtrée : le joueur vient de le créer pour s'en servir ici.
        if (_createdHere.Count > 0)
            filtered = _allItems.Where(i => _createdHere.Contains(i.Id)).Concat(filtered).DistinctBy(i => i.Id);

        var groups = new ObservableCollection<EquipmentItemGroup>();
        var reserveGroup = ReserveQuantities is { Count: > 0 } ? new EquipmentItemGroup(LocalizationService.Instance["EndOfGameEquipmentTradingStashSource"]) : null;
        var openedGroups = new List<EquipmentItemGroup>();
        foreach (var item in filtered)
        {
            EquipmentItemGroup? group;
            if (_openedBySkill.TryGetValue(item.Id, out var skillName))
            {
                // Groupe « Ouvert par … » après les catégories de la liste, titre toujours visible (même
                // filtré sur une catégorie : il dit pourquoi ces objets sont là).
                var openedName = string.Format(LocalizationService.Instance["EquipmentOpenedByGroup"], skillName);
                group = openedGroups.FirstOrDefault(g => g.Name == openedName);
                if (group is null)
                {
                    group = new EquipmentItemGroup(openedName) { ShowHeader = true, IsOpenedBySkill = true };
                    openedGroups.Add(group);
                }
            }
            else
            {
                var groupName = CategoryLabel(item.Category);
                group = groups.FirstOrDefault(g => g.Name == groupName);
                if (group is null)
                {
                    group = new EquipmentItemGroup(groupName) { ShowHeader = ShowGroupHeaders };
                    groups.Add(group);
                }
            }
            // Tuile nue omise en RareSearchMode pour une arme de corps à corps COMMUNE (pas de Rarity) -
            // 2026-09-23, retour utilisateur "vu que c'est que pour les armes rare on peut enlever les
            // armes sans amélioration pour les armes communes" : sans matériau, une arme commune n'a
            // aucune Rarity à rechercher (RareItemSearchEntry.EffectiveRarity serait null, "disponible
            // sans jet" - pas une vraie recherche), donc rien à proposer ici. Une arme déjà Rare garde SA
            // tuile nue (recherchable à sa propre Rarity, le matériau n'est qu'un supplément optionnel).
            var isMeleeWeapon = item.Category == EquipmentCategory.MeleeWeapon;
            var skipPlainTile = RareSearchMode && isMeleeWeapon && !item.Rarity.HasValue;
            if (!skipPlainTile)
            {
                var isFreeForThisPurchase = item.IsFreeDagger && AvailableGold.HasValue && !AlreadyHasFreeDagger;
                var row = new EquipmentItemRow(item, isFreeForThisPurchase) { UnitCount = UnitCount };
                if (Carriers is { } carriers) row.SetCarriers(EquipmentEligibility.CarriersOf(item, carriers));
                group.Add(row);
            }

            // Variantes matériau (RareSearchMode uniquement, 2026-09-23) - une tuile de plus par matériau
            // éligible (Gromril/Ithilmar) pour toute arme de corps à corps, commune OU déjà Rare (même
            // règle d'origine - "toute arme de corps à corps peuvent être
            // en gromril, même les armes rares") : évite d'avoir à choisir l'objet nu puis taper une
            // pastille à part sur l'étape, la tuile porte directement le matériau (EquipmentItemRow.
            // MaterialRule, lu par EquipmentPickerService.PickRareEquipmentAsync à la confirmation).
            if (RareSearchMode && isMeleeWeapon)
                foreach (var material in _rareMaterialOptions)
                    group.Add(new EquipmentItemRow(item, material) { UnitCount = UnitCount });

            // Une tuile "Réserve" SÉPARÉE (jamais la même instance que celle de la catégorie ci-dessus,
            // voir EquipmentItemRow.IsReserveRow's own doc) - retour utilisateur 2026-09-21 : "aujourd'hui
            // si on a une épée dans la réserve elle ne s'affiche plus dans la section du marché, et si on
            // la sélectionne dans la réserve elle coûte des golds et on peut en prendre de façon
            // illimitée" - les deux tuiles cohabitent et peuvent être choisies en même temps (ex. 2 en
            // réserve + 1 achetée), chacune avec son propre stepper/prix/plafond.
            if (reserveGroup is not null && ReserveQuantities!.TryGetValue(item.Id, out var reserveStock) && reserveStock.Quantity > 0)
                reserveGroup.Add(new EquipmentItemRow(item, reserveStock.Quantity, reserveStock.MaterialRule) { UnitCount = UnitCount });
        }
        foreach (var opened in openedGroups) groups.Add(opened);
        if (reserveGroup is { Count: > 0 }) groups.Insert(0, reserveGroup);
        EquipmentItemGroups = new PagedGroupCollection<EquipmentItemGroup, EquipmentItemRow>(groups, g => new EquipmentItemGroup(g.Name) { ShowHeader = g.ShowHeader, IsOpenedBySkill = g.IsOpenedBySkill });

        SelectedRow = null;
        SelectedRows.Clear();
        OnPropertyChanged(nameof(HasSelectedRows));
        OnPropertyChanged(nameof(BudgetDisplay));
    }

    private string CategoryLabel(EquipmentCategory category) => Loc[$"EquipmentCategory{category}"];

    partial void OnSelectedRowChanged(EquipmentItemRow? oldValue, EquipmentItemRow? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue != null) newValue.IsSelected = true;
    }

    /// <summary>Tap sur la tuile elle-même (pas sur le stepper +/-) : bascule 0/1 exemplaire, comme avant
    /// l'ajout du stepper de quantité - IncrementQuantity/DecrementQuantity gèrent le reste une fois
    /// sélectionnée. En SingleSelectMode, sélectionner une nouvelle tuile désélectionne d'abord toute
    /// autre tuile déjà choisie (jamais un panier) - voir SingleSelectMode.</summary>
    [RelayCommand]
    private void Select(EquipmentItemRow row)
    {
        if (!IsSelectorMode)
        {
            SelectedRow = row;
            return;
        }

        // Filet de sécurité derrière le calque de tap de EquipmentItemView.xaml : un tap de la tuile qui
        // suit immédiatement un -/+ sur CETTE tuile est le même geste remonté jusqu'à elle, pas un
        // second tap - l'ignorer plutôt que d'annuler ce que le -/+ vient de faire.
        if (ReferenceEquals(row, _lastStepperRow) && Environment.TickCount64 - _lastStepperTick < StepperTapGuardMs)
            return;

        if (row.Quantity > 0)
        {
            row.Quantity = 0;
            row.IsSelected = false;
            SelectedRows.Remove(row);
        }
        else
        {
            if (SingleSelectMode)
            {
                foreach (var other in SelectedRows.ToList())
                {
                    other.Quantity = 0;
                    other.IsSelected = false;
                }
                SelectedRows.Clear();
            }

            row.Quantity = 1;
            row.IsSelected = true;
            SelectedRows.Add(row);
        }
        OnPropertyChanged(nameof(HasSelectedRows));
        OnPropertyChanged(nameof(BudgetDisplay));
    }

    /// <summary>Un exemplaire de plus de cette tuile - le stepper reste affiché en permanence (même à
    /// Quantity == 0), donc "+" doit aussi pouvoir sélectionner la tuile en un seul geste (0 -&gt; 1), pas
    /// seulement l'incrémenter une fois déjà sélectionnée via Select. Pas de plafond ni de vérification de
    /// budget pour un achat normal, même logique "estimation live" que BudgetDisplay ; l'affordabilité
    /// réelle est vérifiée objet par objet au moment de l'achat (WarbandEditDialogViewModel/
    /// WarriorEditDialogViewModel.AddEquipment), qui s'arrête au premier objet trop cher. Une tuile Réserve
    /// (row.IsReserveRow), en revanche, EST plafonnée à ReserveAvailable (row.CanIncrement) - stock déjà
    /// possédé et limité, retour utilisateur 2026-09-21.</summary>
    private const long StepperTapGuardMs = 400;
    private EquipmentItemRow? _lastStepperRow;
    private long _lastStepperTick;

    private void MarkStepperTap(EquipmentItemRow row)
    {
        _lastStepperRow = row;
        _lastStepperTick = Environment.TickCount64;
    }

    [RelayCommand]
    private void IncrementQuantity(EquipmentItemRow row)
    {
        if (!row.CanIncrement) return;
        MarkStepperTap(row);
        row.Quantity++;
        if (row.Quantity == 1)
        {
            row.IsSelected = true;
            SelectedRows.Add(row);
            OnPropertyChanged(nameof(HasSelectedRows));
        }
        OnPropertyChanged(nameof(BudgetDisplay));
    }

    /// <summary>Symétrique d'IncrementQuantity - retomber à 0 désélectionne complètement la tuile (même
    /// état que si on n'avait jamais tapé dessus). Le bouton "-" reste affiché même à Quantity == 0 (voir
    /// EquipmentItemRow.CanDecrement, qui le grise plutôt que le masquer) - no-op si rien à retirer.</summary>
    [RelayCommand]
    private void DecrementQuantity(EquipmentItemRow row)
    {
        if (row.Quantity <= 0) return;
        MarkStepperTap(row);

        if (row.Quantity == 1)
        {
            row.Quantity = 0;
            row.IsSelected = false;
            SelectedRows.Remove(row);
            OnPropertyChanged(nameof(HasSelectedRows));
        }
        else
        {
            row.Quantity--;
        }
        OnPropertyChanged(nameof(BudgetDisplay));
    }

    [RelayCommand]
    private async Task SelectCategory()
    {
        var categories = Enum.GetValues<EquipmentCategory>();
        var options = new[] { Loc["LibFilterAll"] }.Concat(categories.Select(CategoryLabel)).ToArray();

        var index = await ShowActionSheetIndexAsync(Loc["LibFilterCategory"], options);
        if (index < 0) return;

        SelectedCategory = index == 0 ? null : categories[index - 1];
        RefreshSelectedCategoryLabel();
        ApplyFilter();
    }

    /// <summary>ApplyFilter reconstruit les tuiles : reporte sur les nouvelles la quantité de celles déjà cochées. Un
    /// objet peut avoir plusieurs tuiles (marché, réserve, matériau) : chacune retrouve la sienne.</summary>
    private void RestoreTicked(List<EquipmentItemRow> ticked)
    {
        foreach (var old in ticked)
        {
            var row = EquipmentItemGroups.AllRows.FirstOrDefault(r => r.Item.Id == old.Item.Id
                && r.IsReserveRow == old.IsReserveRow && r.MaterialRule?.Id == old.MaterialRule?.Id);
            if (row is null) continue;
            row.Quantity = old.Quantity;
            row.IsSelected = true;
            SelectedRows.Add(row);
        }
        OnPropertyChanged(nameof(HasSelectedRows));
        OnPropertyChanged(nameof(BudgetDisplay));
    }

    [RelayCommand]
    private async Task Create()
    {
        var newItem = new EquipmentItem();
        var dialogViewModel = new EquipmentItemEditDialogViewModel(newItem, Loc["EquipmentItemCreateTitle"], _warbandPicker, _warbandArchetypes, _specialRulePicker, _libraryService);
        if (await ShowFormAsync(new EquipmentItemEditForm(dialogViewModel)) != true) return;

        await _libraryService.SaveEquipmentItemAsync(newItem, LocalizationService.Instance.Language);
        _allItems.Add(newItem);
        if (IsSelectorMode) _createdHere.Add(newItem.Id);
        var ticked = SelectedRows.ToList();
        ApplyFilter();

        // Sélecteur : le « + » s'ajoute au choix en cours, comme si on avait tapé la nouvelle tuile.
        if (IsSelectorMode)
        {
            RestoreTicked(ticked);

            // AllRows : la nouvelle tuile peut être dans une page pas encore chargée (PagedGroupCollection).
            var row = EquipmentItemGroups.AllRows.FirstOrDefault(r => r.Item.Id == newItem.Id);
            if (row != null)
            {
                EquipmentItemGroups.EnsureLoaded(row);
                Select(row);
            }
        }
    }

    [RelayCommand]
    private async Task Edit()
    {
        if (SelectedRow is not { } row) return;

        var s = row.Item;
        var copy = new EquipmentItem
        {
            Id = s.Id,
            Name = s.Name,
            Category = s.Category,
            Cost = s.Cost,
            Rarity = s.Rarity,
            CostRandomMax = s.CostRandomMax,
            Description = s.Description,
            NameKey = s.NameKey,
            DescriptionKey = s.DescriptionKey,
            Source = s.Source,
            Publication = s.Publication,
            Grade = s.Grade,
            OfficialId = s.OfficialId,
            ImagePath = s.ImagePath,
            RestrictedToWarbandArchetypeIds = new List<int>(s.RestrictedToWarbandArchetypeIds),
            RestrictedToWarriorArchetypeIds = new List<int>(s.RestrictedToWarriorArchetypeIds),
            SpecialRules = new List<SpecialRule>(s.SpecialRules),
            IsFreeDagger = s.IsFreeDagger,
            Movement = s.Movement,
            WeaponSkill = s.WeaponSkill,
            BallisticSkill = s.BallisticSkill,
            Strength = s.Strength,
            Toughness = s.Toughness,
            Wounds = s.Wounds,
            Initiative = s.Initiative,
            Attacks = s.Attacks,
            Leadership = s.Leadership,
            GrantsSkillCategory = s.GrantsSkillCategory,
            GrantsSpecificSkillOfficialId = s.GrantsSpecificSkillOfficialId,
            GrantsRareItemSearchBonus = s.GrantsRareItemSearchBonus,
            IsSellable = s.IsSellable,
            GrantsBonusExplorationDice = s.GrantsBonusExplorationDice,
            RaisesCharacteristicMax = s.RaisesCharacteristicMax,
            IsUniqueArtefact = s.IsUniqueArtefact,
            IsExplorationOnly = s.IsExplorationOnly,
            SingleUse = SingleUseJson.Deserialize(SingleUseJson.Serialize(s.SingleUse)),
            NoEffectOnRaceIds = new List<int>(s.NoEffectOnRaceIds),
            LostAfterOutOfActionOn = s.LostAfterOutOfActionOn,
            LostAfterOutOfActionLeaderOnly = s.LostAfterOutOfActionLeaderOnly
        };

        var dialogViewModel = new EquipmentItemEditDialogViewModel(copy, Loc["EquipmentItemEditTitle"], _warbandPicker, _warbandArchetypes, _specialRulePicker, _libraryService);
        if (await ShowFormAsync(new EquipmentItemEditForm(dialogViewModel)) != true) return;

        await _libraryService.SaveEquipmentItemAsync(copy, LocalizationService.Instance.Language);
        await LoadData();
    }

    /// <summary>Partage de l'entrée sélectionnée (v2, lot 2), voir BaseViewModel.ShareCatalogEntryAsync.</summary>
    [RelayCommand]
    private Task Share() => SelectedRow is { } row
        ? ShareCatalogEntryAsync(typeof(MordheimLedgerApp.Core.Data.Entities.Library.EquipmentItemEntity), row.Item.Id, row.Item.Name)
        : Task.CompletedTask;

    [RelayCommand]
    private async Task Delete()
    {
        if (SelectedRow is not { } row) return;
        if (!await ConfirmDeleteAsync(row.Item.Name)) return;

        await _libraryService.DeleteEquipmentItemAsync(row.Item.Id);
        _allItems.Remove(row.Item);
        ApplyFilter();
    }

    /// <summary>Répète chaque EquipmentItem Quantity fois (ex. 2 épées longues sélectionnées -&gt; l'objet
    /// "Épée longue" apparaît 2 fois dans la liste retournée) - les deux appelants (WarbandEditDialogViewModel/
    /// WarriorEditDialogViewModel.AddEquipment) traitent déjà chaque entrée de la liste comme un achat
    /// indépendant (matériau propre, coût propre), donc aucun changement requis côté appelant pour que
    /// plusieurs exemplaires du même objet fonctionnent.</summary>
    [RelayCommand]
    private async Task ConfirmSelection()
    {
        var items = SelectedRows.SelectMany(r => Enumerable.Repeat(r.Item, r.Quantity)).ToList();
        await _pickerNavigation.ClosePickerAsync(items);
    }

    [RelayCommand]
    private async Task Cancel() => await _pickerNavigation.ClosePickerAsync(Array.Empty<EquipmentItem>());

    /// <summary>Read-only recap popup (tile info button). AllowConcurrentExecutions : voir
    /// WarbandArchetypeViewModel.ShowDetails - une seule commande partagée par toutes les tuiles, sinon
    /// elles se désactivent toutes ensemble tant qu'un dialog est ouvert. Matériau passé (2026-09-23,
    /// retour utilisateur - "dans le détail de l'arme on ait la chip de l'amélioration") pour qu'une
    /// tuile Réserve OU de variante matériau (ReserveMaterialRule/MaterialRule - mutuellement exclusifs,
    /// jamais posés ensemble) affiche la même chip matériau que partout ailleurs dans l'app plutôt que
    /// la fiche nue de l'objet, jusque-là ignorée par ce seul bouton "i" du picker.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ShowDetails(EquipmentItemRow row) => _detailDialogs.ShowEquipmentDetailDialogAsync(row.Item, row.ReserveMaterialRule ?? row.MaterialRule);
}

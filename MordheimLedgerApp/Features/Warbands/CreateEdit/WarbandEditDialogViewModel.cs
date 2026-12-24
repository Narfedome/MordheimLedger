using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Services;
using System.Collections.ObjectModel;
using System.Windows.Input;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Features.Warbands.CreateEdit
{
    /// <summary>6 étapes (Général/Guerriers/Équipement/Noms/Mercenaires/Noms) : Règles/Magie n'ont pas de
    /// sens ici - Item est un Warband (l'instance jouée), qui n'a pas sa propre copie de ces catalogues,
    /// elle référence ceux de son WarbandArchetype (consultables via ShowArchetypeDetail/le Codex).
    /// Général = Nom de la bande + choix de l'Archetype (ChipItemView, sélection unique obligatoire) ;
    /// Guerriers = un WarriorRecruitRow par type recrutable (WarriorRecruitListView : juste un compteur
    /// 0/MaxCount, pas de nom individuel ici) ; Équipement = achat par sous-groupe nommé pour les Hommes
    /// de main (HenchmanGroupDraft, même équipement au sein d'un groupe - livre des règles,
    /// SplitHenchmanGroupDraft pour en détacher un second) et par individu pour les Héros
    /// (WarriorNameSlot.Equipment, chacun peut différer) ; Noms (Héros/Hommes de main) = un champ par
    /// recrue Héros/groupe d'Hommes de main, une fois l'équipement connu - séparé de Guerriers/Équipement
    /// pour que le joueur nomme en connaissant déjà l'équipement de chacun (PopulateSuggestedNames reprend
    /// l'étiquette déjà numérotée à l'étape Équipement, voir WarriorNameSlot.ArchetypeLabel) ; Mercenaires
    /// = recrutement des Francs-Tireurs (gear fixe, aucun équipement à choisir) ; Noms (Francs-Tireurs) =
    /// leur propre étape de nommage, à la toute fin - séparée de la première étape Noms le 2026-09-01
    /// (retour utilisateur : "guerrier equipement noms, franc tireur nom") plutôt qu'une 3e section
    /// partagée avec les Héros/Hommes de main. Tout est aplati en vrais Warrior/WarriorEquipment seulement
    /// au Save - rien n'est persisté avant.</summary>
    public partial class WarbandEditDialogViewModel : DialogViewModel<bool>
    {

        /// <summary>Général/Guerriers/Équipement/Noms/Mercenaires/Noms - la 6e étape (noms des
        /// Francs-Tireurs) n'existe que si au moins un Franc-Tireur est engagé (2026-09-24, retour
        /// utilisateur - rien à nommer sinon). Un Franc-Tireur reste recrutable dès la toute première
        /// création (retour utilisateur antérieur, pas seulement en Mode Libre/bande déjà existante). En
        /// création pas à pas (IsWizardMode), une étape Récapitulatif de plus, toujours la dernière (même
        /// jour, retour utilisateur - relire la bande avant de l'enregistrer).</summary>
        private int StepCount => (HasRecruitedHiredSwords ? 6 : 5) + (IsWizardMode ? 1 : 0);

        private readonly IWarbandArchetypePickerService _warbandArchetypePicker;

        private readonly IWarbandService _warbandService;

        private readonly ILibraryReader _libraryService;

        private readonly IDetailDialogService _detailDialogs;

        private readonly IEquipmentPickerService _equipmentPicker;

        private readonly ISkillPickerService _skillPicker;

        private readonly ISpellPickerService _spellPicker;

        private readonly IInjuryPickerService _injuryPicker;

        private readonly IMutationPickerService _mutationPicker;

        private readonly IHiredSwordPickerService _hiredSwordPicker;

        private bool _recruitableLoaded;

        /// <summary>Guerriers déjà en base retirés cette session (decrement confirmé sous leur effectif
        /// d'origine, voir DecrementWarrior) - le slot correspondant quitte NameSlots/HenchmanGroupDrafts
        /// immédiatement, donc Save() ne le reverrait plus dans sa boucle normale ; cette liste est le
        /// seul endroit qui se souvient encore de la suppression à effectuer (avec remboursement) au
        /// moment d'Enregistrer. Vidée jamais explicitement : ne vit que le temps d'un Save() réussi
        /// (Close(true) juste après), et le ViewModel n'est pas réutilisé après.</summary>
        private readonly List<Warrior> _pendingFullDeletions = new();

        public bool IsWizardMode { get; }

        protected override bool CancelResult => false;

        /// <summary>Voir DialogViewModel.EditableState - les lignes de recrutement sont projetées sur leurs
        /// seules valeurs saisies (effectif, noms, XP, équipement/compétences/sorts par slot), pas
        /// sérialisées telles quelles (commandes, archétypes complets, état d'affichage...).</summary>
        protected override object? EditableState => new object?[]
        {
            Item, Archetype?.Id, IsExistingWarband, TreasuryOverride,
            RecruitRows.Select(r => new object?[]
            {
                r.Archetype.Id, r.Count,
                r.NameSlots.Select(s => new object?[] { s.Name, SlotState(s) }),
                r.HenchmanGroupDrafts.Select(g => new object?[] { g.Name, g.Count, SlotState(g) })
            }),
            HiredSwordRows.Select(h => new object?[] { h.HiredSword.Id, h.IsRecruited, h.Name, h.Loadout?.ChoiceIndex })
        };

        private static object?[] SlotState(RecruitSlot slot) =>
        [
            slot.Experience,
            slot.Equipment.Select(e => new object?[] { e.Item.Id, e.MaterialRule?.Id, e.BlessingRule?.Id, e.ExistingId }),
            slot.Skills.Select(s => s.Id),
            slot.Spells.Select(s => s.Id),
            slot.Mutations.Select(m => m.Id),
            slot.Injuries.Select(i => i.Id)
        ];

        /// <summary>Masque les boutons Ajouter/Retirer de la puce Archetype hors création (Item.Id != 0,
        /// donc IsWizardMode false) - changer l'archétype d'une bande déjà recrutée invaliderait tous les
        /// WarriorArchetypeId déjà liés à ses guerriers, ça n'a plus de sens une fois la bande créée. La
        /// puce elle-même (nom/récap) reste affichée et tapable (ShowArchetypeDetailCommand, inchangé).</summary>
        public ICommand? ArchetypeAddCommandOrNull => IsWizardMode ? AddArchetypeCommand : null;

        public ICommand? ArchetypeRemoveCommandOrNull => IsWizardMode ? RemoveArchetypeCommand : null;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(RosterCountDisplay))]
        [NotifyPropertyChangedFor(nameof(RemainingTreasuryDisplay))]
        [NotifyPropertyChangedFor(nameof(RosterStartingTreasury))]
        private WarbandArchetype? archetype;

        [ObservableProperty]
        private Warband item;

        [ObservableProperty]
        private string? nameError;

        [ObservableProperty]
        private string? archetypeError;

        [ObservableProperty]
        private string title;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsGeneralTab))]
        [NotifyPropertyChangedFor(nameof(IsWarriorsTab))]
        [NotifyPropertyChangedFor(nameof(IsEquipmentTab))]
        [NotifyPropertyChangedFor(nameof(IsWarriorNamesTab))]
        [NotifyPropertyChangedFor(nameof(IsMercenariesTab))]
        [NotifyPropertyChangedFor(nameof(IsHiredSwordNamesTab))]
        [NotifyPropertyChangedFor(nameof(IsRecapTab))]
        [NotifyPropertyChangedFor(nameof(RecapLines))]
        [NotifyPropertyChangedFor(nameof(RecapTitle))]
        [NotifyPropertyChangedFor(nameof(RecapRatingDisplay))]
        [NotifyPropertyChangedFor(nameof(RecapWyrdstoneDisplay))]
        [NotifyPropertyChangedFor(nameof(CanGoBack))]
        [NotifyPropertyChangedFor(nameof(IsLastStep))]
        [NotifyPropertyChangedFor(nameof(StepLabel))]
        [NotifyPropertyChangedFor(nameof(HeaderSubtitle))]
        [NotifyPropertyChangedFor(nameof(HeaderStepText))]
        [NotifyPropertyChangedFor(nameof(StepProgress))]
        [NotifyPropertyChangedFor(nameof(PrimaryButtonText))]
        [NotifyPropertyChangedFor(nameof(PrimaryButtonCommand))]
        [NotifyPropertyChangedFor(nameof(SecondaryButtonEnabled))]
        private int selectedTab;

        public bool IsGeneralTab => SelectedTab == 0;

        public bool IsWarriorsTab => SelectedTab == 1;

        public bool IsEquipmentTab => SelectedTab == 2;

        /// <summary>Juste après Équipement - nommage des Héros/groupes d'Hommes de main une fois leur
        /// équipement connu (voir PopulateSuggestedNames). Distincte de la 2e étape Noms plus bas
        /// (IsHiredSwordNamesTab, Francs-Tireurs) depuis le 2026-09-01 (retour utilisateur : "guerrier
        /// equipement noms, franc tireur nom") - auparavant une 3e section partagée de la même étape,
        /// après Mercenaires.</summary>
        private const int WarriorNamesTabIndex = 3;

        public bool IsWarriorNamesTab => SelectedTab == WarriorNamesTabIndex;

        /// <summary>Juste après Noms (Héros/Hommes de main) - engagement des Francs-Tireurs, séparé de
        /// Guerriers puisqu'un Franc-Tireur n'est ni un Héros ni un Homme de main du catalogue
        /// WarriorArchetype (aucun équipement/compétence à choisir, gear fixe - voir HiredSwordRecruitRow)
        /// et ne compte jamais dans MaxWarriors/MaxCount (RecruitmentRules.CanRecruitHiredSword).
        /// Disponible dès la toute première création de bande (retour utilisateur explicite - contrairement
        /// à une décision antérieure, pas réservé au Mode Libre/bande déjà existante).</summary>
        public bool IsMercenariesTab => SelectedTab == 4;

        /// <summary>Dernière étape - nommage des Francs-Tireurs recrutés à l'étape Mercenaires juste
        /// avant, dans sa propre étape depuis le 2026-09-01 (voir WarriorNamesTabIndex's own doc) plutôt
        /// que la 3e section de la même étape que les Héros/Hommes de main.</summary>
        private const int HiredSwordNamesTabIndex = 5;

        public bool IsHiredSwordNamesTab => SelectedTab == HiredSwordNamesTabIndex && HasRecruitedHiredSwords;

        /// <summary>Dernière étape en création pas à pas (voir StepCount) - 6e ou 7e selon qu'un Franc-Tireur
        /// est engagé : lecture seule de toute la bande avant Enregistrer (RecapLines).</summary>
        public bool IsRecapTab => IsWizardMode && SelectedTab == StepCount - 1;

        /// <summary>Mode assistant (IsWizardMode) uniquement : pilote Précédent/le libellé d'étape.</summary>
        public bool CanGoBack => SelectedTab > 0;

        public bool IsLastStep => SelectedTab == StepCount - 1;

        public string StepLabel => string.Format(Loc["LibStepLabel"], SelectedTab + 1, StepCount);

        // --- En-tête et pied de la page plein écran (FormPageLayout, voir WarbandEditForm) ----------------
        // Assistant : ✕ abandonne, Précédent / Suivant (Enregistrer à la dernière étape) dans le pied, nom de
        // l'étape en sous-titre. Modification d'une bande existante : Annuler / Enregistrer, nom de la bande.

        private string StepName => SelectedTab switch
        {
            0 => Loc["WarbandArchetypeTabGeneral"],
            1 => Loc["WarbandArchetypeTabWarriors"],
            2 => Loc["WarbandCreateTabEquipment"],
            WarriorNamesTabIndex => Loc["WarbandCreateTabNames"],
            4 => Loc["LibTabHiredSwords"],
            _ => IsRecapTab ? Loc["EndOfGameRecapHeading"] : Loc["WarbandCreateTabHiredSwordNames"],
        };

        public string HeaderSubtitle => IsWizardMode ? StepName : Item.Name;

        public string HeaderStepText => IsWizardMode ? StepLabel : string.Empty;

        public double StepProgress => IsWizardMode ? (SelectedTab + 1d) / StepCount : -1;

        public string PrimaryButtonText => !IsWizardMode || IsLastStep ? Loc["BtnSave"] : Loc["LibNext"];

        public ICommand PrimaryButtonCommand => !IsWizardMode || IsLastStep ? SaveCommand : NextCommand;

        public string SecondaryButtonText => IsWizardMode ? Loc["LibBack"] : Loc["BtnCancel"];

        public ICommand SecondaryButtonCommand => IsWizardMode ? BackCommand : CancelCommand;

        public bool SecondaryButtonEnabled => !IsWizardMode || CanGoBack;

        /// <summary>Une ligne par WarriorArchetype recrutable pour l'Archetype choisi - voir
        /// WarriorRecruitRow. Peuplée une fois par EnsureRecruitableArchetypesLoadedAsync, vidée/
        /// rechargée si l'Archetype change (AddArchetype/RemoveArchetype).</summary>
        [ObservableProperty]
        private ObservableCollection<WarriorRecruitRow> recruitRows = new();

        /// <summary>Sous-ensemble de RecruitRows effectivement recruté (Count > 0) - c'est la seule chose
        /// pertinente à afficher à l'étape Équipement, pas la liste complète des types disponibles.</summary>
        public IEnumerable<WarriorRecruitRow> RecruitedRows => RecruitRows.Where(r => r.Count > 0);

        /// <summary>Une ligne par HiredSword éligible à cet Archetype (RestrictedToWarbandArchetypeIds vide
        /// ou le contenant) - onglet Mercenaires. Peuplée par EnsureRecruitableArchetypesLoadedAsync, en
        /// parallèle de RecruitRows. Contrairement à RecruitRows, jamais réinitialisée par
        /// AddArchetype/RemoveArchetype (Franc-Tireur n'a pas de sens tant qu'aucun Archetype n'est choisi -
        /// _recruitableLoaded couvre déjà ce cas, voir EnsureRecruitableArchetypesLoadedAsync).</summary>
        [ObservableProperty]
        private ObservableCollection<HiredSwordRecruitRow> hiredSwordRows = new();

        /// <summary>Effectif total vérifié contre Archetype.MaxWarriors - Count contient déjà le roster
        /// existant (pré-rempli par EnsureRecruitableArchetypesLoadedAsync quand Item.Id != 0), pas
        /// besoin d'additionner un terme séparé.</summary>
        private int TotalWarriorCount => RecruitRows.Sum(r => r.Count);

        public string RosterCountDisplay
        {
            get
            {
                if (Archetype is null) return string.Empty;
                var total = TotalWarriorCount;
                var countText = Archetype.MaxWarriors is { } max ? $"{total}/{max}" : total.ToString();
                if (Archetype.MinWarriors is { } min) countText += $" ({string.Format(Loc["WarbandsRosterMinSuffix"], min)})";
                return countText;
            }
        }

        public string RemainingTreasuryDisplay
        {
            get
            {
                if (Archetype is null) return string.Empty;
                return string.Format(Loc["WarbandsRosterTreasuryRemaining"], RemainingTreasury);
            }
        }

        /// <summary>Dépenses de l'assistant de CRÉATION (coûts appliqués) : recrutement de chaque ligne, équipement de
        /// chaque sous-groupe d'Hommes de main (coût × effectif de CE sous-groupe) et de chaque Héros, mutations
        /// achetées, prime des Francs-Tireurs. Une bande déjà créée se modifie toujours en mode libre (correction, voir
        /// le constructeur) : rien n'y coûte ni n'y rapporte, la trésorerie y est une saisie libre (TreasuryOverride) -
        /// d'où plus aucun calcul de remboursement ici (supprimé le 2026-11-14 avec RefundRules).</summary>
        private int TotalSpent => RecruitRows.Sum(r => r.Count * r.Cost)
            + RecruitRows.SelectMany(r => r.HenchmanGroupDrafts).Sum(g => g.Equipment.Sum(e => e.Cost) * g.Count)
            + RecruitRows.SelectMany(r => r.NameSlots).Sum(s => s.Equipment.Sum(e => e.Cost))
            // Livre : "+ the cost of mutations" au recrutement.
            + RecruitRows.SelectMany(r => r.HenchmanGroupDrafts).Sum(g => MutationPricing.TotalCost(g.Mutations) * g.Count)
            + RecruitRows.SelectMany(r => r.NameSlots).Sum(s => MutationPricing.TotalCost(s.Mutations))
            + HiredSwordRows.Where(r => r.IsRecruited).Sum(r => r.Cost);

        /// <summary>Trésorerie de départ pour le calcul du "restant" : le trésor de départ de l'archétype (création ;
        /// en modification, le mode libre prime - voir RemainingTreasury).</summary>
        public int RosterStartingTreasury => Item.Id != 0 ? Item.Treasury : Archetype?.StartingTreasury ?? 0;

        /// <summary>En mode Libre, la trésorerie affichée reste fixée à ce que l'utilisateur a saisi
        /// (TreasuryOverride) - jamais décrémentée par les recrues/achats, contrairement au mode Coûts
        /// appliqués. Même calcul que Save() applique réellement à Item.Treasury.</summary>
        private int RemainingTreasury => RecruitmentRules.CalculateRemainingTreasury(RosterStartingTreasury, TotalSpent, IsExistingWarband, TreasuryOverride);

        [ObservableProperty]
        private string? warriorsError;

        /// <summary>Étape Équipement - mutation obligatoire manquante (voir ValidateEquipmentStep).</summary>
        [ObservableProperty]
        private string? equipmentError;

        [ObservableProperty]
        private string? namesError;

        /// <summary>Même principe que NamesError mais pour la 2e étape Noms (Francs-Tireurs, voir
        /// IsHiredSwordNamesTab) - une erreur propre, pas partagée avec NamesError, pour que chaque étape
        /// garde son propre message plutôt qu'un état résiduel de l'autre.</summary>
        [ObservableProperty]
        private string? hiredSwordNamesError;

        public WarbandEditDialogViewModel(Warband item, string title, IWarbandArchetypePickerService warbandArchetypePicker,
            IWarbandService warbandService, ILibraryReader libraryService, IDetailDialogService detailDialogs, IEquipmentPickerService equipmentPicker,
            ISkillPickerService skillPicker, ISpellPickerService spellPicker, IInjuryPickerService injuryPicker,
            IMutationPickerService mutationPicker, IHiredSwordPickerService hiredSwordPicker)
        {
            this.item = item;
            this.title = title;
            _warbandArchetypePicker = warbandArchetypePicker;
            _warbandService = warbandService;
            _libraryService = libraryService;
            _detailDialogs = detailDialogs;
            _equipmentPicker = equipmentPicker;
            _skillPicker = skillPicker;
            _spellPicker = spellPicker;
            _injuryPicker = injuryPicker;
            _mutationPicker = mutationPicker;
            _hiredSwordPicker = hiredSwordPicker;
            IsWizardMode = item.Id == 0;

            // Bande déjà créée (décision de l'utilisateur, 2026-11-14) : modifier = corriger. Le mode libre est imposé
            // (sa case est masquée) : recruter, équiper ou retirer ne coûte ni ne rend rien, et la trésorerie se saisit
            // librement. Les coûts ne s'appliquent qu'à la création et en Fin de partie. Champs générés renseignés
            // directement : OnIsExistingWarbandChanged afficherait l'aide du mode libre à l'ouverture.
            if (!IsWizardMode)
            {
                isExistingWarband = true;
                treasuryOverride = item.Treasury;
            }
        }

        [RelayCommand]
        private void ShowGeneralTab() => SelectedTab = 0;

        [RelayCommand]
        private async Task ShowWarriorsTab()
        {
            SelectedTab = 1;
            await EnsureRecruitableArchetypesLoadedAsync();
        }

        [RelayCommand]
        private async Task ShowEquipmentTab()
        {
            SelectedTab = 2;
            await EnsureRecruitableArchetypesLoadedAsync();
        }

        [RelayCommand]
        private async Task ShowWarriorNamesTab()
        {
            SelectedTab = WarriorNamesTabIndex;
            await EnsureRecruitableArchetypesLoadedAsync();
            PopulateSuggestedNames();
        }

        [RelayCommand]
        private async Task ShowMercenariesTab()
        {
            SelectedTab = 4;
            await EnsureRecruitableArchetypesLoadedAsync();
        }

        [RelayCommand]
        private async Task ShowHiredSwordNamesTab()
        {
            SelectedTab = HiredSwordNamesTabIndex;
            await EnsureRecruitableArchetypesLoadedAsync();
        }

        /// <summary>Sous-ensemble de HiredSwordRows effectivement recruté - alimente le ChipListView de
        /// l'étape Mercenaires ET la 3e section de l'étape Noms (voir WarbandEditDialog.xaml). Recalculée
        /// à chaque tap Add/Remove (voir UpdateRecruitability), même idiome que RecruitedRows.</summary>
        public IEnumerable<HiredSwordRecruitRow> RecruitedHiredSwordRows => HiredSwordRows.Where(r => r.IsRecruited);

        public bool HasRecruitedHiredSwords => RecruitedHiredSwordRows.Any();

        /// <summary>Mode assistant uniquement (bouton Suivant) - avance d'une étape, Général→Guerriers→
        /// Équipement→Noms→Mercenaires→Noms. Validé par étape : en quittant Général, bloque tant que
        /// Nom/Archetype ne sont pas renseignés ; en quittant Guerriers, bloque tant que
        /// ValidateWarriorsStep échoue (effectif minimum) ; en quittant la 1re étape Noms, bloque tant que
        /// ValidateWarriorNamesStep échoue - contrairement à une passe précédente (une seule étape Noms,
        /// toujours en dernier), celle-ci n'est plus la dernière étape donc a besoin de son propre garde-fou
        /// ici, pas seulement au Save(). La 2e étape Noms (Francs-Tireurs) reste sans garde-fou dans Next -
        /// elle EST la dernière étape, comme l'ancienne étape Noms unique, validée au Save().</summary>
        [RelayCommand]
        private async Task Next()
        {
            if (IsGeneralTab && !ValidateGeneralStep()) return;
            if (IsWarriorsTab && !ValidateWarriorsStep()) return;
            if (IsEquipmentTab && !ValidateEquipmentStep()) return;
            if (IsEquipmentTab) await WarnWeaponLimitsAsync();
            if (IsWarriorNamesTab && !ValidateWarriorNamesStep()) return;
            // Plus la dernière étape en création pas à pas (Récapitulatif après, voir StepCount) - validée ici
            // plutôt que seulement au Save.
            if (IsHiredSwordNamesTab && !ValidateHiredSwordNamesStep()) return;
            if (SelectedTab >= StepCount - 1) return;
            SelectedTab++;

            if (IsWarriorsTab || IsEquipmentTab || IsMercenariesTab) await EnsureRecruitableArchetypesLoadedAsync();
            if (IsWarriorNamesTab) PopulateSuggestedNames();
        }

        /// <summary>Mode assistant uniquement (bouton Précédent).</summary>
        [RelayCommand]
        private void Back()
        {
            if (SelectedTab > 0) SelectedTab--;
        }

        /// <summary>Synchronise un slot backé par un Warrior déjà en base (bande rouverte pour édition) -
        /// diff Équipement/Compétences/Sorts contre la baseline chargée à l'ouverture (voir RecruitSlot.
        /// BaselineEquipment/BaselineSkills/BaselineSpells) plutôt que de tout recréer : un pick sans
        /// ExistingId est un nouvel achat (AddWarriorEquipmentAsync), une entrée de baseline absente de la
        /// collection courante a été retirée (RemoveWarriorEquipmentAsync) - même identité d'objet pour
        /// Compétences/Sorts (voir RecruitSlot constructeur, Skills/Spells portent directement Item).</summary>
        /// <summary>Persiste un EquipmentPick sur un guerrier en base - matériau à l'insertion, bénédiction
        /// ensuite (AddWarriorEquipmentAsync n'a pas de paramètre bénédiction, même idiome que
        /// EndOfGamePageViewModel.Apply.Recruitment).</summary>
        private async Task AddPickAsync(int warriorId, EquipmentPick pick)
        {
            var carried = await _warbandService.AddWarriorEquipmentAsync(warriorId, pick.Item, materialRule: pick.MaterialRule);
            if (pick.BlessingRule is { } blessing)
                await _warbandService.SetWarriorEquipmentBlessingRuleAsync(carried.Id, blessing.Id);
        }

        private async Task SyncExistingSlotAsync(Warrior w, RecruitSlot slot, string name, int? newHeadCount)
        {
            var dirty = false;
            if (w.Name != name) { w.Name = name; dirty = true; }
            if (newHeadCount is { } headCount && w.HeadCount != headCount) { w.HeadCount = headCount; dirty = true; }
            if (IsExistingWarband && w.Experience != slot.Experience) { w.Experience = slot.Experience; dirty = true; }
            var profileEdited = IsExistingWarband && slot.Profile.IsModified;
            if (profileEdited) { slot.Profile.ApplyTo(w); dirty = true; }
            if (dirty) await _warbandService.SaveWarriorAsync(w);

            foreach (var pick in slot.Equipment.Where(p => p.ExistingId is null))
                await AddPickAsync(w.Id, pick);
            foreach (var baseline in slot.BaselineEquipment.Where(b => slot.Equipment.All(p => p.ExistingId != b.Id)))
                await _warbandService.RemoveWarriorEquipmentAsync(baseline.Id);

            foreach (var skill in slot.Skills.Where(s => slot.BaselineSkills.All(b => b.Item != s)))
                await _warbandService.AddWarriorSkillAsync(w.Id, skill);
            foreach (var baseline in slot.BaselineSkills.Where(b => !slot.Skills.Contains(b.Item)))
                await _warbandService.RemoveWarriorSkillAsync(baseline.Id);

            foreach (var spell in slot.Spells.Where(s => slot.BaselineSpells.All(b => b.Item != s)))
                await _warbandService.AddWarriorSpellAsync(w.Id, spell);
            foreach (var baseline in slot.BaselineSpells.Where(b => !slot.Spells.Contains(b.Item)))
                await _warbandService.RemoveWarriorSpellAsync(baseline.Id);

            foreach (var mutation in slot.Mutations.Where(m => slot.BaselineMutations.All(b => b.Item != m)))
                await _warbandService.AddWarriorMutationAsync(w.Id, mutation);
            foreach (var baseline in slot.BaselineMutations.Where(b => !slot.Mutations.Contains(b.Item)))
                await _warbandService.RemoveWarriorMutationAsync(baseline.Id);

            // Blessures (mode Bande existante) : ajoutées -> malus appliqué, retirées -> malus annulé.
            var addedInjuries = slot.Injuries.Where(i => slot.BaselineInjuries.All(b => b.Item != i)).ToList();
            var removedInjuries = slot.BaselineInjuries.Where(b => !slot.Injuries.Contains(b.Item)).ToList();
            foreach (var injury in addedInjuries)
                await _warbandService.AddWarriorInjuryAsync(w.Id, injury);
            foreach (var baseline in removedInjuries)
                await _warbandService.RemoveWarriorInjuryAsync(baseline.Id);
            // Profil recopié à la main : il contient déjà les malus des blessures, ne pas les réappliquer.
            if (profileEdited) return;
            var penaltiesChanged = ApplyInjuryPenalties(w, addedInjuries, direction: -1);
            penaltiesChanged |= ApplyInjuryPenalties(w, removedInjuries.Select(b => b.Item), direction: 1);
            if (penaltiesChanged) await _warbandService.SaveWarriorAsync(w);
        }

        /// <summary>Point d'écriture en base pour la bande, les NOUVELLES recrues de cette session
        /// (RecruitWarriorAsync) ET la synchronisation du roster déjà existant (SyncExistingSlotAsync) -
        /// unifiés dans le même Save() plutôt qu'un panier différé + une persistance immédiate séparée
        /// (retour utilisateur explicite : même wizard, tout différé jusqu'à Enregistrer, y compris les
        /// changements sur des guerriers déjà en base). Les suppressions confirmées pendant la session
        /// (DecrementWarrior sous l'effectif existant) ne s'exécutent qu'ici aussi (_pendingFullDeletions),
        /// avec leur remboursement.</summary>
        [RelayCommand]
        private async Task Save()
        {
            if (!ValidateGeneralStep())
            {
                SelectedTab = 0;
                return;
            }

            await EnsureRecruitableArchetypesLoadedAsync();
            if (!ValidateWarriorsStep())
            {
                SelectedTab = 1;
                return;
            }

            if (!ValidateEquipmentStep())
            {
                SelectedTab = 2;
                return;
            }
            // Hors assistant, pas de clic sur Suivant pour porter l'avertissement - voir WarnWeaponLimitsAsync.
            if (!IsWizardMode) await WarnWeaponLimitsAsync();

            PopulateSuggestedNames();
            if (!ValidateWarriorNamesStep())
            {
                SelectedTab = WarriorNamesTabIndex;
                return;
            }

            if (!ValidateHiredSwordNamesStep())
            {
                SelectedTab = HiredSwordNamesTabIndex;
                return;
            }

            // Une seule transaction : une erreur au milieu laissait une bande à moitié créée ou une trésorerie
            // fausse. En cas d'échec rien n'est écrit ; l'état en mémoire du formulaire (trésorerie, recrues) a
            // pu être modifié par SaveToDatabaseAsync, donc on ne le réenregistre pas : le formulaire se ferme
            // comme annulé et la fiche relit la base.
            try
            {
                await Loading.RunAsync(() => _warbandService.RunInTransactionAsync(SaveToDatabaseAsync));
            }
            catch (Exception ex)
            {
                Services.CrashLogger.LogException(nameof(WarbandEditDialogViewModel), ex);
                await ShowInfoAsync(Loc["ErrorTitle"], string.Format(Loc["WarbandSaveFailed"], ex.Message));
                Close(false);
                return;
            }

            Close(true);
        }

        /// <summary>Toutes les écritures de Save(), dans la transaction ouverte par lui.</summary>
        private async Task SaveToDatabaseAsync()
        {
            int warbandId;
            if (Item.Id == 0)
            {
                var created = await _warbandService.CreateWarbandAsync(Item.Name, Archetype!);
                warbandId = created.Id;
                created.Treasury = IsExistingWarband ? TreasuryOverride : Archetype!.StartingTreasury - TotalSpent;
                // Mode Libre uniquement (saisie de l'étape Général) - une bande neuve démarre sans pierre.
                created.WyrdstoneShards = IsExistingWarband ? Math.Max(0, Item.WyrdstoneShards) : 0;
                await _warbandService.SaveWarbandAsync(created);
            }
            else
            {
                warbandId = Item.Id;
                // Bande déjà créée : toujours en mode libre (voir le constructeur), la trésorerie est celle saisie.
                Item.Treasury = TreasuryOverride;
                Item.WyrdstoneShards = Math.Max(0, Item.WyrdstoneShards);
                await _warbandService.SaveWarbandAsync(Item);
            }

            foreach (var row in RecruitRows.Where(r => r.Count > 0))
            {
                if (row.IsHero)
                {
                    foreach (var slot in row.NameSlots)
                    {
                        if (slot.ExistingWarrior is { } existingHero)
                        {
                            await SyncExistingSlotAsync(existingHero, slot, slot.Name.Trim(), newHeadCount: null);
                            continue;
                        }

                        var warrior = await _warbandService.RecruitWarriorAsync(warbandId, row.Archetype, slot.Name.Trim());
                        foreach (var pick in slot.Equipment)
                            await AddPickAsync(warrior.Id, pick);
                        foreach (var skill in slot.Skills)
                            await _warbandService.AddWarriorSkillAsync(warrior.Id, skill);
                        foreach (var spell in slot.Spells)
                            await _warbandService.AddWarriorSpellAsync(warrior.Id, spell);
                        foreach (var mutation in slot.Mutations)
                            await _warbandService.AddWarriorMutationAsync(warrior.Id, mutation);
                        foreach (var injury in slot.Injuries)
                            await _warbandService.AddWarriorInjuryAsync(warrior.Id, injury);
                        // Profil recopié à la main (mode Bande existante) : il contient déjà les malus des
                        // blessures saisies, qui ne sont donc pas réappliqués par-dessus.
                        bool profileChanged;
                        if (IsExistingWarband && slot.Profile.IsModified)
                        {
                            slot.Profile.ApplyTo(warrior);
                            profileChanged = true;
                        }
                        else profileChanged = ApplyInjuryPenalties(warrior, slot.Injuries, direction: -1);
                        if (IsExistingWarband && slot.Experience != warrior.Experience)
                        {
                            warrior.Experience = slot.Experience;
                            profileChanged = true;
                        }
                        if (profileChanged) await _warbandService.SaveWarriorAsync(warrior);
                    }
                }
                else
                {
                    // Un seul Warrior par groupe (HeadCount = l'effectif) plutôt qu'une ligne par
                    // individu - le groupe est mécaniquement une seule entité (livre des règles :
                    // XP/équipement/compétences partagés par tout le groupe), voir Warrior.HeadCount.
                    foreach (var group in row.HenchmanGroupDrafts)
                    {
                        if (group.ExistingWarrior is { } existingGroup)
                        {
                            await SyncExistingSlotAsync(existingGroup, group, group.Name.Trim(), newHeadCount: group.Count);
                            continue;
                        }

                        var warrior = await _warbandService.RecruitWarriorAsync(warbandId, row.Archetype, group.Name.Trim(), headCount: group.Count);
                        foreach (var pick in group.Equipment)
                            await AddPickAsync(warrior.Id, pick);
                        foreach (var skill in group.Skills)
                            await _warbandService.AddWarriorSkillAsync(warrior.Id, skill);
                        foreach (var spell in group.Spells)
                            await _warbandService.AddWarriorSpellAsync(warrior.Id, spell);
                        foreach (var mutation in group.Mutations)
                            await _warbandService.AddWarriorMutationAsync(warrior.Id, mutation);
                        var groupChanged = false;
                        if (IsExistingWarband && group.Experience != warrior.Experience)
                        {
                            warrior.Experience = group.Experience;
                            groupChanged = true;
                        }
                        if (IsExistingWarband && group.Profile.IsModified)
                        {
                            group.Profile.ApplyTo(warrior);
                            groupChanged = true;
                        }
                        if (groupChanged) await _warbandService.SaveWarriorAsync(warrior);
                    }
                }
            }

            foreach (var warrior in _pendingFullDeletions)
                await _warbandService.DeleteWarriorAsync(warrior.Id);

            // Francs-Tireurs : équipement de départ (fixe + lot choisi, voir HiredSwordLoadouts) résolu contre le
            // catalogue une seule fois - seulement si au moins une NOUVELLE recrue en a besoin.
            var hiredSwordEquipmentCatalog = HiredSwordRows.Any(r => r.IsRecruited && r.ExistingWarrior is null)
                ? await _libraryService.GetEquipmentItemsAsync(LocalizationService.Instance.Language)
                : new List<EquipmentItem>();

            foreach (var row in HiredSwordRows)
            {
                if (row.IsRecruited)
                {
                    if (row.ExistingWarrior is { } existing)
                    {
                        var trimmedName = row.Name.Trim();
                        if (existing.Name != trimmedName)
                        {
                            existing.Name = trimmedName;
                            await _warbandService.SaveWarriorAsync(existing);
                        }
                    }
                    else
                    {
                        var startingEquipment = HiredSwordLoadouts.StartingEquipment(row.HiredSword, row.Loadout?.ChoiceIndex, hiredSwordEquipmentCatalog);
                        await _warbandService.RecruitHiredSwordAsync(warbandId, row.HiredSword, row.Name.Trim(), startingEquipment);
                    }
                }
                else if (row.ExistingWarrior is { } departed)
                {
                    await _warbandService.DeleteWarriorAsync(departed.Id);
                }
            }
        }
    }
}

using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.CreateEdit;

public partial class WarriorEditDialogViewModel : DialogViewModel<bool>
{
    private readonly Warband _warband;
    private readonly IWarbandService _warbandService;
    private readonly ILibraryReader _libraryService;
    private readonly IDetailDialogService _detailDialogs;
    private readonly IEquipmentPickerService _equipmentPicker;
    private readonly ISkillPickerService _skillPicker;
    private readonly IInjuryPickerService _injuryPicker;
    private readonly ISpellPickerService _spellPicker;
    private readonly IReadOnlyList<MagicSchool> _magicSchools;
    private readonly IMutationPickerService _mutationPicker;

    // Formulaire de CORRECTION (décision de l'utilisateur, 2026-11-14, maquette « Fiche guerrier : modifier ou
    // corriger ») : hors assistant de création et Fin de partie, rien ne coûte ni ne rapporte d'or. Ajouter un
    // objet ne débite pas la trésorerie, en retirer un ou supprimer le guerrier ne rembourse rien, un sort se
    // choisit librement (pas de jet). Les achats, ventes et progressions se jouent en Fin de partie.

    protected override bool CancelResult => false;

    /// <summary>Page légère (WarriorQuickEditForm) : le joueur a demandé « Corriger la fiche ». Nom et photo sont
    /// enregistrés comme par Enregistrer, puis l'appelant ouvre la correction complète (WarriorEditForm).</summary>
    public bool WantsCorrection { get; private set; }

    [RelayCommand]
    private void OpenCorrection()
    {
        WantsCorrection = true;
        SaveCommand.Execute(null);
    }

    /// <summary>Voir DialogViewModel.EditableState - seulement le profil (Item, Animal compris) et la
    /// saisie du Mouvement : Équipement/Compétences/Blessures/Sorts/Mutations sont déjà persistés au fil
    /// de l'eau (voir Equipment), rien à perdre de ce côté en annulant.</summary>
    protected override object? EditableState => new object?[] { Item, MovementInput, IsAddicted };

    /// <summary>Dépendant (objet à usage unique, ex. Ombre Cramoisie) : décocher la guérit - correction libre.</summary>
    public bool WasAddicted { get; }

    [ObservableProperty]
    private bool isAddicted;

    [ObservableProperty]
    private string addictionLabel = string.Empty;

    /// <summary>Masque le bouton "x" de retrait d'un objet d'équipement pour un Franc-Tireur (livre des
    /// règles, section Hired Swords : "A player cannot buy extra weapons or equipment for a Hired Sword,
    /// and he cannot sell the Hired Sword's weapons or equipment") - CanUseEquipment est déjà ce qui
    /// masque le bouton "+" (AddEquipmentCommand, IsVisible direct sur le bouton dans WarriorEditDialog.
    /// xaml) ; ChipView.RemoveCommand n'a pas d'équivalent IsVisible, donc même bascule ici en renvoyant
    /// null - ChipView masque son "x" quand RemoveCommand est null (voir ChipView.xaml). Guerrier normal :
    /// comportement inchangé (RemoveEquipmentCommand direct).</summary>
    public ICommand? RemoveEquipmentCommandOrNull => Item.CanUseEquipment ? RemoveEquipmentCommand : null;

    [ObservableProperty]
    private Warrior item;

    [ObservableProperty]
    private string title;

    /// <summary>Règles spéciales bande-entière + propres à l'archétype de ce guerrier, déjà fusionnées et
    /// dédupliquées par l'appelant (WarbandDetailViewModel.ToRow.mergedRules, transmis via
    /// WarriorRow.SpecialRules) - lecture seule ici (se changent depuis la Bibliothèque, pas depuis ce
    /// dialog), affichées dans l'onglet Profil au même titre que sur la carte guerrier
    /// (WarbandDetailPage.xaml).</summary>
    public IReadOnlyList<SpecialRule> SpecialRules { get; }

    /// <summary>Champ texte unique pour le Mouvement - accepte un nombre ("4") ou une surcharge libre
    /// ("2D6" pour les Squigs des cavernes), résolu vers Item.Movement/Item.MovementOverride au Save
    /// selon que ça parse comme int ou non - même mécanisme qu'à la Bibliothèque
    /// (WarriorArchetypeEditDialogViewModel.MovementInput), affiché directement dans la colonne M de
    /// StatRowView plutôt qu'un champ "Surcharge Mouvement" séparé en plus.</summary>
    [ObservableProperty]
    private string movementInput;

    /// <summary>Set when Delete succeeds - the caller (WarbandDetailViewModel.EditWarrior) checks this
    /// instead of trying to SaveWarriorAsync a warrior that no longer exists.</summary>
    public bool WasDeleted { get; private set; }

    /// <summary>Onglets Profil/Équipement/Compétences/Blessures/Sorts/Mutations - même pattern toggle
    /// (pas de vrai TabbedPage) que Roster/Historique sur WarbandDetailPage, adapté à 6 sections avec un
    /// index plutôt que des bools séparés (précédent local : CurrentStep/IsStepN de
    /// EndOfGamePageViewModel). Profil (Nom/XP/stats/Mouvement/Animal) sorti de la zone toujours
    /// visible au-dessus des onglets vers son propre onglet, par défaut - même précédent que l'onglet
    /// Profil de WarriorArchetypeEditDialog (Bibliothèque), pour désencombrer un dialog qui avait grossi
    /// jusqu'à empiler 5 champs fixes au-dessus de 5 onglets.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProfilTab))]
    [NotifyPropertyChangedFor(nameof(IsEquipmentTab))]
    [NotifyPropertyChangedFor(nameof(IsSkillsTab))]
    [NotifyPropertyChangedFor(nameof(IsInjuriesTab))]
    [NotifyPropertyChangedFor(nameof(IsSpellsTab))]
    [NotifyPropertyChangedFor(nameof(IsMutationsTab))]
    private int selectedTab;

    public bool IsProfilTab => SelectedTab == 0;
    public bool IsEquipmentTab => SelectedTab == 1;
    public bool IsSkillsTab => SelectedTab == 2;
    public bool IsInjuriesTab => SelectedTab == 3;
    public bool IsSpellsTab => SelectedTab == 4;
    public bool IsMutationsTab => SelectedTab == 5;

    /// <summary>Set by the caller (WarbandDetailViewModel.EditWarrior, which already looks up the
    /// warrior's WarriorArchetype) from WarriorArchetype.IsSpellcaster - gates the Sorts tab, hidden
    /// entirely for non-casters.</summary>
    public bool IsSpellcaster { get; }

    /// <summary>Set by the caller from WarriorArchetype.CanBuyMutations - gates the Mutations tab,
    /// hidden entirely for ordinary (non-Mutant/Possessed) archetypes.</summary>
    public bool IsMutant { get; }

    // --- Photo de la figurine (Warrior.PhotoPath) -------------------------------------------------------

    /// <summary>Photo enregistrée en base à l'ouverture - Item.PhotoPath, lui, suit les choix en cours et
    /// n'est persisté qu'à Enregistrer, comme le reste du profil. Les fichiers ne sont réconciliés qu'à la
    /// fermeture (voir FinalizePhoto) : celui-ci n'est supprimé que si l'édition est enregistrée.</summary>
    private readonly string? _savedPhotoPath;

    /// <summary>Chemin absolu de la photo courante pour l'aperçu, null = silhouette.</summary>
    public string? PhotoSource => WarriorPhotos.Store.GetExistingFullPath(Item.PhotoPath);
    public bool HasPhoto => PhotoSource is not null;
    public bool IsCaptureSupported => WarriorPhotos.IsCaptureSupported;
    public string CapturePhotoLabel => Loc[HasPhoto ? "WarriorPhotoRetake" : "WarriorPhotoTake"];

    /// <summary>Pas de "galerie" sur PC : sous Windows, c'est un simple choix de fichier image.</summary>
    public string PickPhotoLabel => Loc[DeviceInfo.Platform == DevicePlatform.WinUI ? "WarriorPhotoPickFile" : "WarriorPhotoPick"];

    [RelayCommand]
    private Task CapturePhoto() => PickPhotoAsync(capture: true);

    [RelayCommand]
    private Task PickPhoto() => PickPhotoAsync(capture: false);

    private async Task PickPhotoAsync(bool capture)
    {
        string? picked;
        try
        {
            picked = await WarriorPhotos.PickAsync(capture);
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or PermissionException or IOException)
        {
            await ShowInfoAsync(Loc["WarriorPhotoHeading"], Loc["WarriorPhotoError"]);
            return;
        }
        if (picked is null) return;
        SetPhoto(picked);
    }

    [RelayCommand]
    private void RemovePhoto() => SetPhoto(null);

    private void SetPhoto(string? photoPath)
    {
        // Une photo choisie pendant CETTE édition et déjà remplacée n'est plus référencée nulle part : on
        // l'efface tout de suite. Celle d'avant l'ouverture attend Enregistrer (voir FinalizePhoto).
        if (Item.PhotoPath != _savedPhotoPath) WarriorPhotos.Store.Delete(Item.PhotoPath);
        Item.PhotoPath = photoPath;
        OnPropertyChanged(nameof(PhotoSource));
        OnPropertyChanged(nameof(HasPhoto));
        OnPropertyChanged(nameof(CapturePhotoLabel));
    }

    /// <summary>Appelé par l'appelant une fois le dialog fermé (et le guerrier enregistré s'il y a lieu) :
    /// enregistré = l'ancienne photo est remplacée ou retirée, son fichier part ; annulé ou supprimé = la
    /// nouvelle photo choisie entre-temps n'est référencée par rien, son fichier part (pour une suppression,
    /// WarbandService.DeleteWarriorAsync a déjà effacé celle d'origine).</summary>
    public void FinalizePhoto(bool saved)
    {
        if (Item.PhotoPath == _savedPhotoPath) return;
        WarriorPhotos.Store.Delete(saved ? _savedPhotoPath : Item.PhotoPath);
    }

    [RelayCommand]
    private void ShowProfilTab() => SelectedTab = 0;

    [RelayCommand]
    private void ShowEquipmentTab() => SelectedTab = 1;

    [RelayCommand]
    private void ShowSkillsTab() => SelectedTab = 2;

    [RelayCommand]
    private void ShowInjuriesTab() => SelectedTab = 3;

    [RelayCommand]
    private void ShowSpellsTab() => SelectedTab = 4;

    [RelayCommand]
    private void ShowMutationsTab() => SelectedTab = 5;

    /// <summary>Équipement/Compétences/Blessures/Sorts/Mutations sont toutes persistées immédiatement
    /// (pas soumises à Enregistrer/Annuler) - regroupées ici depuis la carte guerrier (WarbandDetailPage,
    /// qui reste lecture seule pour ces listes) plutôt que gérées à deux endroits différents.</summary>
    public ObservableCollection<WarriorEquipment> Equipment { get; }

    private readonly HashSet<int> _initialEquipmentIds;

    /// <summary>Un Grimoire ajouté pendant cette correction : il n'a plus d'effet (son effet ne vaut qu'à l'acquisition,
    /// en Fin de partie) - simple message ambre.</summary>
    public bool HasSpentTomeWarning => Equipment.Any(e => !_initialEquipmentIds.Contains(e.Id) && Core.Rules.TomeOfMagicRules.IsSpentTome(e.Item.OfficialId));
    public ObservableCollection<WarriorSkill> Skills { get; }
    public ObservableCollection<WarriorInjury> Injuries { get; }
    public ObservableCollection<WarriorSpell> Spells { get; }
    public ObservableCollection<WarriorMutation> Mutations { get; }

    public WarriorEditDialogViewModel(Warrior item, string title, Warband warband, IWarbandService warbandService,
        ILibraryReader libraryService, IDetailDialogService detailDialogs, IEquipmentPickerService equipmentPicker, ISkillPickerService skillPicker,
        IInjuryPickerService injuryPicker, ISpellPickerService spellPicker, bool isSpellcaster, IReadOnlyList<MagicSchool> magicSchools,
        IMutationPickerService mutationPicker, bool isMutant, IReadOnlyList<SpecialRule> specialRules)
    {
        this.item = item;
        this.title = title;
        _warband = warband;
        _warbandService = warbandService;
        _libraryService = libraryService;
        WasAddicted = isAddicted = item.AddictedToEquipmentItemId is not null;
        if (item.AddictedToEquipmentItemId is { } drugId) _ = LoadAddictionLabelAsync(drugId);
        _detailDialogs = detailDialogs;
        _equipmentPicker = equipmentPicker;
        _skillPicker = skillPicker;
        _injuryPicker = injuryPicker;
        _spellPicker = spellPicker;
        IsSpellcaster = isSpellcaster;
        _magicSchools = magicSchools;
        _mutationPicker = mutationPicker;
        IsMutant = isMutant;
        SpecialRules = specialRules;
        movementInput = item.MovementOverride ?? item.Movement.ToString();
        _savedPhotoPath = item.PhotoPath;

        Equipment = new ObservableCollection<WarriorEquipment>(item.Equipment);
        _initialEquipmentIds = item.Equipment.Select(e => e.Id).ToHashSet();
        Equipment.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSpentTomeWarning));
        Skills = new ObservableCollection<WarriorSkill>(item.Skills);
        Injuries = new ObservableCollection<WarriorInjury>(item.Injuries);
        Spells = new ObservableCollection<WarriorSpell>(item.Spells);
        Mutations = new ObservableCollection<WarriorMutation>(item.Mutations);
    }

    /// <summary>Le guerrier tel qu'il est en cours d'édition (compétences de la fiche comprises, même pas encore
    /// enregistrées) pour les règles qui en dépendent : ouvertures d'équipement, prérequis de compétence.</summary>
    private Warrior CurrentWarriorForRules() => new()
    {
        Id = Item.Id,
        Name = Item.Name,
        IsHero = Item.IsHero,
        IsLeader = Item.IsLeader,
        WarriorArchetypeId = Item.WarriorArchetypeId,
        Skills = Skills.ToList(),
        Equipment = Equipment.ToList(),
    };

    [RelayCommand]
    private async Task AddEquipment()
    {
        // Correction : rien n'est débité, donc pas de budget dans le sélecteur (availableGold null le masque).
        var items = await _equipmentPicker.PickEquipmentAsync(_warband.WarbandArchetypeId, Item.EquipmentListId, Item.WarriorArchetypeId, availableGold: null,
            unitCount: 1,
            alreadyHasFreeDagger: Equipment.Any(e => e.Item.IsFreeDagger), forWarrior: CurrentWarriorForRules());

        // Même dialog que la création libre du wizard (MaterialPickerDialogViewModel) : matériau exclusif
        // (corps à corps) + bénédiction cumulable (toute arme), un seul écran. Tout normal / tap à
        // l'extérieur = ni l'un ni l'autre, voir MaterialPickerDialogViewModel.ResolveChoices.
        var choices = await MaterialPickerDialogViewModel.BuildChoicesAsync(_libraryService, items, Equipment.Any(e => e.Item.IsFreeDagger));
        bool? confirmed = null;
        if (choices.Count > 0)
            confirmed = await ShowDialogAsync(new MaterialPickerDialog(new MaterialPickerDialogViewModel(choices, _detailDialogs)));
        var resolved = MaterialPickerDialogViewModel.ResolveChoices(items, choices, confirmed);

        for (var i = 0; i < items.Count; i++)
        {
            var equipmentItem = items[i];
            var (materialRule, blessingRule) = resolved[i];
            var carried = await _warbandService.AddWarriorEquipmentAsync(Item.Id, equipmentItem, materialRule: materialRule);
            if (blessingRule is not null)
            {
                await _warbandService.SetWarriorEquipmentBlessingRuleAsync(carried.Id, blessingRule.Id);
                carried.BlessingRule = blessingRule;
            }
            Equipment.Add(carried);
        }

        // Avertissement non-bloquant (2 armes de corps à corps / 2 armes de tir différentes max par
        // guerrier) - voir WeaponLimits/WarbandEditDialogViewModel.AddEquipment pour la même logique côté
        // wizard de création.
        if (WeaponLimits.ExceedsLimits(Equipment.Select(e => e.Item)))
            await ShowInfoAsync(Loc["WarbandsWeaponLimitWarningTitle"], string.Format(Loc["WarbandsWeaponLimitWarningMessage"], Item.Name));
    }

    [RelayCommand]
    private async Task RemoveEquipment(WarriorEquipment carried)
    {
        await _warbandService.RemoveWarriorEquipmentAsync(carried.Id);
        Equipment.Remove(carried);
    }

    /// <summary>Même recap qu'à l'étape Équipement du wizard de création (WarbandEditDialogViewModel.
    /// ShowEquipmentDetail) - inclut le matériau choisi (Gromril/Ithilmar...) dans la liste de règles
    /// spéciales affichée, pas seulement l'abréviation "(G)" du chip.</summary>
    [RelayCommand]
    private Task ShowEquipmentDetail(WarriorEquipment carried) =>
        _detailDialogs.ShowEquipmentDetailDialogAsync(carried.Item, carried.MaterialRule, carried.FoundValueOverride, carried.BlessingRule);

    // SkillEligibility.EffectiveAllowedCategories plutôt que Item.AllowedSkillCategories brut : certains
    // objets déjà portés élargissent les listes accessibles (ex. Carnet de l'Alchimiste -> Érudition,
    // voir EquipmentItem.GrantsSkillCategory) - même besoin que PickAdvanceSkill du wizard Fin de
    // Partie, ce guerrier peut tout aussi bien gagner une compétence ici, hors wizard.
    [RelayCommand]
    private async Task AddSkill()
    {
        // Ids officiels -> ids en base : le picker travaille sur les ids de son propre catalogue.
        var extraSkillOfficialIds = SkillEligibility.EffectiveExtraSkillOfficialIds(Item);
        var extraSkillIds = extraSkillOfficialIds.Count == 0 ? null : (await _libraryService.GetSkillsAsync(LocalizationService.Instance.Language))
            .Where(s => s.OfficialId is not null && extraSkillOfficialIds.Contains(s.OfficialId)).Select(s => s.Id).ToList();

        var skills = await _skillPicker.PickSkillAsync(_warband.WarbandArchetypeId, Item.WarriorArchetypeId,
            SkillEligibility.EffectiveAllowedCategories(Item), extraSkillIds,
            forWarrior: CurrentWarriorForRules(), forWarriorIsSpellcaster: IsSpellcaster);
        foreach (var skill in skills)
        {
            var learned = await _warbandService.AddWarriorSkillAsync(Item.Id, skill);
            Skills.Add(learned);
        }
    }

    [RelayCommand]
    private async Task RemoveSkill(WarriorSkill learned)
    {
        await _warbandService.RemoveWarriorSkillAsync(learned.Id);
        Skills.Remove(learned);
    }

    [RelayCommand]
    private Task ShowSkillDetail(WarriorSkill learned) => _detailDialogs.ShowSkillDetailDialogAsync(learned.Item);

    [RelayCommand]
    private async Task AddInjury()
    {
        var injuries = await _injuryPicker.PickInjuriesAsync();
        foreach (var injury in injuries)
        {
            var tracked = await _warbandService.AddWarriorInjuryAsync(Item.Id, injury);
            Injuries.Add(tracked);
        }
    }

    [RelayCommand]
    private async Task RemoveInjury(WarriorInjury tracked)
    {
        await _warbandService.RemoveWarriorInjuryAsync(tracked.Id);
        Injuries.Remove(tracked);
    }

    [RelayCommand]
    private Task ShowInjuryDetail(WarriorInjury tracked) => _detailDialogs.ShowInjuryDetailDialogAsync(tracked.Item);

    /// <summary>Correction : choix libre parmi les écoles de la bande (on recopie un sort déjà obtenu, le jet
    /// 1D6 de l'apprentissage se fait en Fin de partie ou à la création).</summary>
    [RelayCommand]
    private async Task AddSpell()
    {
        var spells = await _spellPicker.PickSpellsAsync(_magicSchools.Select(s => s.Id).ToList());
        foreach (var spell in spells)
        {
            var learned = await _warbandService.AddWarriorSpellAsync(Item.Id, spell);
            Spells.Add(learned);
        }
    }

    [RelayCommand]
    private async Task RemoveSpell(WarriorSpell learned)
    {
        await _warbandService.RemoveWarriorSpellAsync(learned.Id);
        Spells.Remove(learned);
    }

    [RelayCommand]
    private Task ShowSpellDetail(WarriorSpell learned) => _detailDialogs.ShowSpellDetailDialogAsync(learned.Item);

    [RelayCommand]
    private async Task AddMutation()
    {
        var mutations = await _mutationPicker.PickMutationsAsync(_warband.WarbandArchetypeId);
        foreach (var mutation in mutations)
        {
            var bought = await _warbandService.AddWarriorMutationAsync(Item.Id, mutation);
            Mutations.Add(bought);
        }
    }

    [RelayCommand]
    private async Task RemoveMutation(WarriorMutation bought)
    {
        await _warbandService.RemoveWarriorMutationAsync(bought.Id);
        Mutations.Remove(bought);
    }

    [RelayCommand]
    private Task ShowMutationDetail(WarriorMutation bought) => _detailDialogs.ShowMutationDetailDialogAsync(bought.Item);

    /// <summary>Animal n'est pas un onglet ni une liste : c'est un simple champ 0..1 sur Item.Animal,
    /// soumis comme les stats au bouton Enregistrer/Annuler (pas de persistance immédiate ni de méthode
    /// de service dédiée - SaveWarriorAsync côté appelant écrit WarriorEntity.AnimalId). Réutilise le
    /// picker d'équipement partagé, verrouillé sur EquipmentCategory.Animal, plutôt qu'un picker dédié -
    /// une monture est juste un EquipmentItem de cette catégorie. Pas de budget passé (availableGold
    /// omis) : le choix d'une monture n'est pas traité comme un achat ici, même comportement qu'avant.</summary>
    [RelayCommand]
    private async Task SelectAnimal()
    {
        var animals = await _equipmentPicker.PickEquipmentAsync(_warband.WarbandArchetypeId, lockedCategory: EquipmentCategory.Animal);
        if (animals.Count > 0)
        {
            Item.Animal = animals[^1]; // le dernier coché, donc celui que le « + » du sélecteur vient de créer
            // Item lui-même (Warrior) n'implémente pas INotifyPropertyChanged - Animal est modifié en
            // place sur la même instance, donc les liaisons "Item.Animal.Name" ne se rafraîchiraient pas
            // sans ce signal explicite sur la propriété racine.
            OnPropertyChanged(nameof(Item));
        }
    }

    [RelayCommand]
    private void ClearAnimal()
    {
        Item.Animal = null;
        OnPropertyChanged(nameof(Item));
    }

    [RelayCommand]
    private Task ShowAnimalDetail() => Item.Animal is null ? Task.CompletedTask : _detailDialogs.ShowEquipmentDetailDialogAsync(Item.Animal);

    [RelayCommand]
    private async Task Delete()
    {
        // Message dédié (pas ConfirmDeleteAsync générique) : c'est une correction, sans remboursement - la mort d'un
        // guerrier se joue en Fin de partie.
        var name = Item.IsHero ? Item.Name : $"{Item.Name} (× {Math.Max(1, Item.HeadCount)})";
        if (!await ConfirmAsync(Loc["WarriorRemoveTitle"], string.Format(Loc["WarriorDeleteConfirm"], name),
                Loc["WarriorRemoveAction"], Loc["BtnCancel"], destructive: true))
            return;

        await _warbandService.DeleteWarriorAsync(Item.Id);
        WasDeleted = true;
        Close(true);
    }

    [RelayCommand]
    private Task ShowSpecialRuleDetail(SpecialRule rule) => _detailDialogs.ShowSpecialRuleDetailDialogAsync(rule);

    private async Task LoadAddictionLabelAsync(int drugId)
    {
        var drug = (await _libraryService.GetEquipmentItemsAsync(LocalizationService.Instance.Language)).FirstOrDefault(e => e.Id == drugId);
        AddictionLabel = string.Format(Loc["WarriorAddictedCheckbox"], drug?.Name ?? "?");
    }

    [RelayCommand]
    private void Save()
    {
        if (int.TryParse(MovementInput, out var movement))
        {
            Item.Movement = movement;
            Item.MovementOverride = null;
        }
        else
        {
            Item.MovementOverride = MovementInput;
        }
        if (!IsAddicted) Item.AddictedToEquipmentItemId = null;

        Close(true);
    }
}

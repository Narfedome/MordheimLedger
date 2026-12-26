using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Library.HiredSwords.CreateEdit;

/// <summary>One checkbox row of the "Compétences autorisées" block - no existing reusable control
/// covers this fixed 6-entry list (see WarriorArchetypeEditDialog.xaml, which has the same model field
/// but no editor UI for it), so a small per-dialog helper class is enough.</summary>
public partial class SkillCategoryOption : ObservableObject
{
    public SkillCategory Category { get; }
    public string Label { get; }

    [ObservableProperty]
    private bool isChecked;

    public SkillCategoryOption(SkillCategory category, string label, bool isChecked)
    {
        Category = category;
        Label = label;
        this.isChecked = isChecked;
    }
}

/// <summary>Un lot d'équipement au choix en cours d'édition (voir HiredSword.StartingEquipmentChoices) : ses objets, doublons
/// permis (deux Épées = deux puces).</summary>
public partial class StartingEquipmentChoiceEditRow : ObservableObject
{
    [ObservableProperty]
    private string title = string.Empty;

    public ObservableCollection<EquipmentItem> Items { get; }

    public StartingEquipmentChoiceEditRow(IEnumerable<EquipmentItem> items) => Items = new ObservableCollection<EquipmentItem>(items);

    [RelayCommand]
    private void RemoveItem(EquipmentItem equipmentItem) => Items.Remove(equipmentItem);
}

public partial class HiredSwordEditDialogViewModel : DialogViewModel<bool>
{
    private readonly IEquipmentPickerService _equipmentPicker;
    private readonly ISpecialRulePickerService _specialRulePicker;
    private readonly IMagicSchoolPickerService _magicSchoolPicker;
    private readonly IDetailDialogService _detailDialogs;
    private readonly ILibraryReader _libraryService;

    protected override bool CancelResult => false;

    protected override object? EditableState => new object?[] { Item, MovementInput, SkillCategoryOptions.Where(o => o.IsChecked).Select(o => o.Category), StartingEquipment.Select(e => e.Id), StartingEquipmentChoices.Select(c => c.Items.Select(e => e.Id)), WarbandRestriction.SelectedIds, SpecialRules.Select(r => r.Id), MagicSchools.Select(s => s.Id) };

    [ObservableProperty]
    private HiredSword item;

    [ObservableProperty]
    private string title;

    /// <summary>Null = pas d'erreur. Texte affiché sous le champ Nom - même mécanisme que
    /// WarbandArchetypeEditDialogViewModel.NameError.</summary>
    [ObservableProperty]
    private string? nameError;

    /// <summary>Mouvement en édition - toujours un entier ici (pas d'équivalent MovementOverride pour
    /// HiredSword), même idiome que WarriorArchetypeEditDialogViewModel.MovementInput en plus simple.</summary>
    [ObservableProperty]
    private string movementInput;

    /// <summary>Une case par SkillCategory - repliées dans Item.AllowedSkillCategories au Save().</summary>
    public ObservableCollection<SkillCategoryOption> SkillCategoryOptions { get; }

    /// <summary>Équipement de départ fixe (ex. Franc-Tireur : Morgenstern/Casque/Gantelet à pointes) -
    /// édité en mémoire ici, recopié sur Item.StartingEquipmentIds à la sauvegarde, même principe que
    /// EquipmentListEditDialogViewModel.Items.</summary>
    public ObservableCollection<EquipmentItem> StartingEquipment { get; }

    /// <summary>Lots au choix, en plus de StartingEquipment (Garde du Corps Ogre : deux Gourdins, deux Épées...) - recopiés
    /// sur Item.StartingEquipmentChoices à la sauvegarde.</summary>
    public ObservableCollection<StartingEquipmentChoiceEditRow> StartingEquipmentChoices { get; }

    public bool HasNoStartingEquipmentChoices => StartingEquipmentChoices.Count == 0;

    /// <summary>Édité en mémoire ici, recopié sur Item.RestrictedToWarbandArchetypeIds à la sauvegarde -
    /// même Include/Exclude editor que SkillEditDialogViewModel.WarbandRestriction.</summary>
    public WarbandRestrictionEditor WarbandRestriction { get; }

    /// <summary>Règles spéciales propres à ce Franc-Tireur (ex. Tueur de Troll : Deathwish/Hard to Kill)
    /// - édité en mémoire ici, recopié sur Item.SpecialRules à la sauvegarde, même principe que
    /// WarriorArchetypeEditDialogViewModel.SpecialRules.</summary>
    public ObservableCollection<SpecialRule> SpecialRules { get; }

    /// <summary>0 ou 1 élément (jamais plus - voir HiredSword.MagicSchoolId, un simple FK) - un
    /// ChipListView normal (liste) plutôt qu'un Picker dédié, pour rester cohérent avec Équipement de
    /// départ/Règles spéciales ci-dessus. AddMagicSchool remplace l'entrée existante au lieu d'empiler
    /// (voir sa doc).</summary>
    public ObservableCollection<MagicSchool> MagicSchools { get; }

    /// <summary>Race du personnage (objets « Sans effet sur ») - voir RaceRules.</summary>
    public RaceChoice Race { get; }

    /// <summary>Source de l'entrée (publication + grade), voir PublicationChoice.</summary>
    public PublicationChoice Publication { get; }

    public HiredSwordEditDialogViewModel(HiredSword item, string title, IWarbandArchetypePickerService warbandPicker,
        IEquipmentPickerService equipmentPicker, ISpecialRulePickerService specialRulePicker, IMagicSchoolPickerService magicSchoolPicker,
        IDetailDialogService detailDialogs, ILibraryReader libraryService, IReadOnlyList<WarbandArchetype> allWarbandArchetypes,
        IReadOnlyList<EquipmentItem> initialStartingEquipment, IReadOnlyList<IReadOnlyList<EquipmentItem>> initialStartingEquipmentChoices)
    {
        this.item = item;
        this.title = title;
        Publication = new PublicationChoice(item, libraryService);
        _equipmentPicker = equipmentPicker;
        _specialRulePicker = specialRulePicker;
        _magicSchoolPicker = magicSchoolPicker;
        _detailDialogs = detailDialogs;
        _libraryService = libraryService;
        movementInput = item.Movement.ToString();

        SkillCategoryOptions = new ObservableCollection<SkillCategoryOption>(
            Enum.GetValues<SkillCategory>().Select(c =>
                new SkillCategoryOption(c, Loc[$"SkillCategory{c}"], item.AllowedSkillCategories.Contains(c))));

        StartingEquipment = new ObservableCollection<EquipmentItem>(initialStartingEquipment);
        StartingEquipmentChoices = new ObservableCollection<StartingEquipmentChoiceEditRow>(
            initialStartingEquipmentChoices.Select(choice => new StartingEquipmentChoiceEditRow(choice)));
        StartingEquipmentChoices.CollectionChanged += (_, _) =>
        {
            NumberStartingEquipmentChoices();
            OnPropertyChanged(nameof(HasNoStartingEquipmentChoices));
        };
        NumberStartingEquipmentChoices();
        WarbandRestriction = new WarbandRestrictionEditor(item.RestrictedToWarbandArchetypeIds, allWarbandArchetypes, warbandPicker);
        SpecialRules = new ObservableCollection<SpecialRule>(item.SpecialRules);
        MagicSchools = new ObservableCollection<MagicSchool>(item.MagicSchool is { } school ? new[] { school } : Array.Empty<MagicSchool>());
        Race = new RaceChoice(item.RaceId, Loc["RaceUnspecified"], libraryService, id => Item.RaceId = id);
    }

    [RelayCommand]
    private async Task AddStartingEquipment()
    {
        // warbandArchetypeId: 0 - aucune bande réelle n'est concernée par l'équipement de départ d'un
        // Franc-Tireur (jamais recruté), ce qui limite le picker aux objets communs/non-restreints -
        // suffisant pour Morgenstern/Casque/Gantelet à pointes, tous non-restreints.
        // Un objet déjà présent s'ajoute une fois de plus (deux Épées), comme dans les lots.
        foreach (var equipmentItem in await _equipmentPicker.PickEquipmentAsync(warbandArchetypeId: 0))
            StartingEquipment.Add(equipmentItem);
    }

    [RelayCommand]
    private Task ShowStartingEquipmentDetail(EquipmentItem equipmentItem) => _detailDialogs.ShowEquipmentDetailDialogAsync(equipmentItem);

    [RelayCommand]
    private void RemoveStartingEquipment(EquipmentItem equipmentItem) => StartingEquipment.Remove(equipmentItem);

    [RelayCommand]
    private void AddStartingEquipmentChoice() => StartingEquipmentChoices.Add(new StartingEquipmentChoiceEditRow([]));

    [RelayCommand]
    private void RemoveStartingEquipmentChoice(StartingEquipmentChoiceEditRow choice) => StartingEquipmentChoices.Remove(choice);

    /// <summary>Même sélecteur que l'équipement fixe ; un objet déjà dans le lot s'y ajoute une fois de plus (deux Épées).</summary>
    [RelayCommand]
    private async Task AddToStartingEquipmentChoice(StartingEquipmentChoiceEditRow choice)
    {
        foreach (var equipmentItem in await _equipmentPicker.PickEquipmentAsync(warbandArchetypeId: 0))
            choice.Items.Add(equipmentItem);
    }

    private void NumberStartingEquipmentChoices()
    {
        for (var i = 0; i < StartingEquipmentChoices.Count; i++)
            StartingEquipmentChoices[i].Title = string.Format(Loc["HiredSwordStartingEquipmentChoiceTitle"], i + 1);
    }

    // Catalogue non filtré (null) - même choix que les callers EquipmentItem, une règle propre à un
    // Franc-Tireur (ex. "Deathwish") n'est attachée qu'à HiredSwordSpecialRuleEntity, jamais à
    // WarriorArchetypeSpecialRuleEntity, donc SpecialRuleFilterKind.Warrior la masquerait à tort.
    [RelayCommand]
    private async Task AddSpecialRule()
    {
        var picked = await _specialRulePicker.PickSpecialRulesAsync();
        foreach (var rule in picked)
        {
            if (SpecialRules.Any(r => r.Id == rule.Id)) continue;
            SpecialRules.Add(rule);
        }
    }

    [RelayCommand]
    private Task ShowSpecialRuleDetail(SpecialRule rule) => _detailDialogs.ShowSpecialRuleDetailDialogAsync(rule);

    [RelayCommand]
    private void RemoveSpecialRule(SpecialRule rule) => SpecialRules.Remove(rule);

    /// <summary>Remplace l'entrée existante plutôt que d'empiler (un seul FK, voir MagicSchools) - même
    /// picker multi-sélection que partout ailleurs (IMagicSchoolPickerService), seul le premier résultat
    /// est retenu.</summary>
    [RelayCommand]
    private async Task AddMagicSchool()
    {
        var picked = await _magicSchoolPicker.PickMagicSchoolsAsync();
        // Un seul élément retenu : le dernier coché, donc celui que le « + » du sélecteur vient de créer.
        if (picked.LastOrDefault() is not { } school) return;

        MagicSchools.Clear();
        MagicSchools.Add(school);
    }

    /// <summary>Recap complet (Nom+Description+table de sorts) plutôt que le popup Nom+Description seul -
    /// même appel que WarbandArchetypeEditDialogViewModel.ShowMagicSchoolDetail (le surcharge 3 args de
    /// ShowChipDetailAsync, réservée aux chips École de magie).</summary>
    [RelayCommand]
    private async Task ShowMagicSchoolDetail(MagicSchool school)
    {
        var language = LocalizationService.Instance.Language;
        var spells = (await _libraryService.GetSpellsAsync(language)).Where(s => s.MagicSchoolId == school.Id).ToList();
        await ShowChipDetailAsync(school.Name, school.Description, spells);
    }

    [RelayCommand]
    private void RemoveMagicSchool(MagicSchool school) => MagicSchools.Remove(school);

    private bool ValidateRequiredFields()
    {
        if (string.IsNullOrWhiteSpace(Item.Name))
        {
            NameError = Loc["LibFieldRequired"];
            return false;
        }
        NameError = null;
        return true;
    }

    [RelayCommand]
    private void Save()
    {
        if (!ValidateRequiredFields()) return;

        if (int.TryParse(MovementInput, out var movement)) Item.Movement = movement;
        Item.AllowedSkillCategories = SkillCategoryOptions.Where(o => o.IsChecked).Select(o => o.Category).ToList();
        Item.StartingEquipmentIds = StartingEquipment.Select(e => e.Id).ToList();
        // Un lot vide est écarté à l'enregistrement (LibraryService.SaveHiredSwordAsync).
        Item.StartingEquipmentChoices = StartingEquipmentChoices.Select(c => c.Items.Select(e => e.Id).ToList()).ToList();
        Item.RestrictedToWarbandArchetypeIds = WarbandRestriction.SelectedIds;
        Item.SpecialRules = SpecialRules.ToList();
        Item.MagicSchool = MagicSchools.FirstOrDefault();
        Item.MagicSchoolId = Item.MagicSchool?.Id;
        Close(true);
    }
}

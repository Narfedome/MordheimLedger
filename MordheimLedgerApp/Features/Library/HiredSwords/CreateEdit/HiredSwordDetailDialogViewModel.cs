using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Services;
using MordheimLedgerApp.Presentation.Components;

namespace MordheimLedgerApp.Features.Library.HiredSwords.CreateEdit;

/// <summary>Un lot au choix du récap, montré en une seule puce (« Épée + Hache », « Gourdin x2 ») : Name et Category sont lus
/// par ChipView, l'icône est celle du premier objet. Choix du 2026-12-18 sur maquette (une puce par lot).</summary>
public sealed record StartingEquipmentChoiceDisplay(List<EquipmentQuantityChip> Equipment)
{
    public string Name => string.Join(" + ", Equipment.Select(chip => chip.Name));
    public EquipmentCategory Category => Equipment[0].Category;
}

/// <summary>Read-only recap of HiredSwordEditDialog.</summary>
public partial class HiredSwordDetailDialogViewModel : ReadOnlyDialogViewModel
{
    public HiredSword Item { get; }

    /// <summary>Same reason StatRowView.MovementText needs an explicit string - HiredSword has no
    /// MovementOverride concept (unlike WarriorArchetype), so this is just Item.Movement as text.</summary>
    public string MovementDisplay => Item.Movement.ToString();

    public string AllowedSkillCategoriesText => Item.AllowedSkillCategories.Count == 0
        ? Loc["HiredSwordNoAllowedSkillCategories"]
        : string.Join(", ", Item.AllowedSkillCategories.Select(c => Loc[$"SkillCategory{c}"]));

    /// <summary>0 ou 1 élément (voir HiredSword.MagicSchoolId) - ChipListView masque toute la section
    /// (header inclus) si vide, aucun élément à montrer pour un Franc-Tireur qui n'est pas lanceur de
    /// sorts (l'immense majorité).</summary>
    public List<MagicSchool> MagicSchools => Item.MagicSchool is { } school ? new List<MagicSchool> { school } : new List<MagicSchool>();

    /// <summary>Already resolved by the caller (DetailDialogService.ShowHiredSwordDetailDialogAsync) - one
    /// chip per distinct id, a duplicate id folds into a single "x2" chip (see EquipmentQuantityChip),
    /// same treatment as DramatisPersonaDetailDialogViewModel.StartingEquipment.</summary>
    public List<EquipmentQuantityChip> StartingEquipment { get; }

    /// <summary>Lots au choix (HiredSword.StartingEquipmentChoices), listés sous l'équipement de départ - vide pour presque
    /// tous les Francs-Tireurs, la section est alors masquée.</summary>
    public List<StartingEquipmentChoiceDisplay> StartingEquipmentChoices { get; }

    public bool HasStartingEquipmentChoices => StartingEquipmentChoices.Count > 0;

    /// <summary>Collapsed to its complement against allWarbandArchetypes when it covers more than half
    /// the catalog - see WarbandRestrictionDisplay.</summary>
    public List<WarbandArchetype> RestrictedWarbands { get; }
    public string RestrictedWarbandsHeaderText { get; }

    /// <summary>Sorts de l'école du Franc-Tireur (si lanceur de sorts) - déjà résolus par l'appelant
    /// (DetailDialogService.ShowHiredSwordDetailDialogAsync), même principe que StartingEquipment.
    /// Vide pour l'immense majorité des Francs-Tireurs (pas de MagicSchool). Passé à ShowChipDetailAsync
    /// (surcharge 3 args) plutôt que Nom+Description seul - même appel que WarbandArchetypeDetailDialog/
    /// EditDialogViewModel.ShowMagicSchoolDetail.</summary>
    private readonly List<Spell> _magicSchoolSpells;
    private readonly IDetailDialogService _detailDialogs;

    public HiredSwordDetailDialogViewModel(HiredSword item, List<EquipmentQuantityChip> startingEquipment,
        List<StartingEquipmentChoiceDisplay> startingEquipmentChoices, List<WarbandArchetype> restrictedWarbands, List<WarbandArchetype> allWarbandArchetypes, List<Spell> magicSchoolSpells,
        IDetailDialogService detailDialogs)
    {
        Item = item;
        Title = item.Name;
        StartingEquipment = startingEquipment;
        StartingEquipmentChoices = startingEquipmentChoices;
        RestrictedWarbands = WarbandRestrictionDisplay.DisplayedFor(restrictedWarbands, allWarbandArchetypes);
        RestrictedWarbandsHeaderText = WarbandRestrictionDisplay.HeaderTextFor(restrictedWarbands, allWarbandArchetypes);
        _magicSchoolSpells = magicSchoolSpells;
        _detailDialogs = detailDialogs;
    }

    /// <summary>Recap complet (coût/rareté/restrictions/règles spéciales cliquables), pas le popup
    /// Nom+Description générique - même appel qu'EquipmentListDetailDialogViewModel.ShowItemDetail, le
    /// seul autre endroit qui montre des chips EquipmentItem dans un recap en lecture seule. Contrairement
    /// aux chips "restriction" (bandes/écoles) qui restent sur le popup générique, un objet d'équipement a
    /// des attributs propres qu'un simple Nom+Description ne montre pas.</summary>
    [RelayCommand]
    private Task ShowStartingEquipmentDetail(EquipmentQuantityChip chip) => _detailDialogs.ShowEquipmentDetailDialogAsync(chip.Item);

    /// <summary>Un lot d'un seul objet (Gourdin x2) ouvre directement sa fiche ; un lot mélangé (Épée + Hache) ouvre une fiche
    /// à un onglet par objet.</summary>
    [RelayCommand]
    private Task ShowStartingEquipmentChoiceDetail(StartingEquipmentChoiceDisplay choice) =>
        choice.Equipment.Count == 1
            ? _detailDialogs.ShowEquipmentDetailDialogAsync(choice.Equipment[0].Item)
            : _detailDialogs.ShowEquipmentLotDetailDialogAsync(choice.Name, choice.Equipment.Select(chip => chip.Item).ToList());

    [RelayCommand]
    private Task ShowWarbandDetail(WarbandArchetype warband) => ShowChipDetailAsync(warband.Name, warband.Description);

    [RelayCommand]
    private Task ShowSpecialRuleDetail(SpecialRule rule) => ShowChipDetailAsync(rule.Name, rule.Description);

    [RelayCommand]
    private Task ShowMagicSchoolDetail(MagicSchool school) => ShowChipDetailAsync(school.Name, school.Description, _magicSchoolSpells);
}

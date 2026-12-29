using MordheimLedgerApp.Components;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Features.Warbands.CreateEdit;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Dialogs de la Fin de partie dans l'appli. L'indicateur de chargement est celui de la page (même instance,
/// voir l'enregistrement d'EndOfGamePage dans MauiProgram) : la page lie son voile dessus.</summary>
public sealed class MauiEndOfGameDialogs(LoadingService loading, IEquipmentPickerService equipmentPicker, IDetailDialogService detailDialogs,
    ISkillPickerService skillPicker, ISpellPickerService spellPicker, ILibraryReader library, IHiredSwordPickerService hiredSwordPicker,
    IDramatisPersonaPickerService dramatisPersonaPicker, ISellEquipmentPickerService sellEquipmentPicker, IMutationPickerService mutationPicker)
    : IEndOfGameDialogs
{
    public Task ShowInfoAsync(string title, string message)
    {
        var loc = LocalizationService.Instance;
        return DialogStack.Instance.PushAsync(new ConfirmDialog(new ConfirmDialogViewModel(title, message, loc["DialogOk"], null)),
            BaseViewModel.CurrentPage);
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirmLabel, string cancelLabel, bool destructive) =>
        await DialogStack.Instance.PushAsync(new ConfirmDialog(new ConfirmDialogViewModel(title, message, confirmLabel, cancelLabel, destructive)),
            BaseViewModel.CurrentPage) is true;

    public Task RunWithLoadingAsync(Func<Task> work) => loading.RunAsync(work);

    /// <summary>La vue de l'étape se construit d'un bloc sur le thread d'interface : le premier délai laisse une image à l'indicateur pour se
    /// peindre avant, le second laisse la vue se mesurer avant de le masquer.</summary>
    public Task RunStepChangeAsync(Action change) => loading.RunAsync(async () =>
    {
        await Task.Delay(16);
        change();
        await Task.Delay(16);
    });

    public Task CloseAsync() => Shell.Current.GoToAsync("..");

    /// <summary>Rappel « Soutenir le projet » (Core.Services.SupportReminder) : la 3e Fin de partie enregistrée, puis rarement.</summary>
    public async Task GameSavedAsync()
    {
        if (!SupportReminderService.GameCompleted()) return;
        var choice = await DialogStack.Instance.PushAsync(new SupportReminderDialog(new SupportReminderDialogViewModel()), BaseViewModel.CurrentPage);
        SupportReminderService.Answer(choice);
    }

    public Task<IReadOnlyList<EquipmentItem>> PickEquipmentAsync(int warbandArchetypeId, bool allowCreate, bool unrestricted) =>
        equipmentPicker.PickEquipmentAsync(warbandArchetypeId, allowCreate: allowCreate, unrestricted: unrestricted);

    public Task<IReadOnlyList<EquipmentItem>> PickEquipmentAsync(int warbandArchetypeId, int availableGold, bool commonOnly, bool allowCreate,
        bool alreadyHasFreeDagger, IReadOnlyList<EquipmentCarrier> carriers) =>
        equipmentPicker.PickEquipmentAsync(warbandArchetypeId, availableGold: availableGold, commonOnly: commonOnly, allowCreate: allowCreate,
            alreadyHasFreeDagger: alreadyHasFreeDagger, carriers: carriers);

    public Task<IReadOnlyList<EquipmentItem>> PickRecruitEquipmentAsync(int warbandArchetypeId, int? equipmentListId, int warriorArchetypeId,
        int availableGold, int unitCount, bool alreadyHasFreeDagger, IReadOnlyDictionary<int, (int Quantity, SpecialRule? MaterialRule)> reserveQuantities) =>
        equipmentPicker.PickEquipmentAsync(warbandArchetypeId, equipmentListId, warriorArchetypeId, availableGold, unitCount, alreadyHasFreeDagger,
            commonOnly: true, reserveQuantities: reserveQuantities, allowCreate: false);

    public Task<IReadOnlyList<Mutation>> PickMutationsAsync(int warbandArchetypeId, int availableGold, int unitCount, IReadOnlyList<Mutation> owned) =>
        mutationPicker.PickMutationsAsync(warbandArchetypeId, availableGold, unitCount, owned);

    public Task ShowMutationDetailAsync(Mutation mutation) => detailDialogs.ShowMutationDetailDialogAsync(mutation);

    /// <summary>Les lignes de recrutement n'ont que le résumé du type : relu en entier. Sans listes d'équipement chargées, la fiche
    /// n'en nomme aucune.</summary>
    public async Task ShowWarriorArchetypeDetailAsync(int warriorArchetypeId)
    {
        var language = LocalizationService.Instance.Language;
        WarriorArchetype? archetype = null;
        await loading.RunAsync(async () => archetype = await Task.Run(() => library.GetWarriorArchetypeAsync(warriorArchetypeId, language)));
        if (archetype is not null) await ShowWarriorArchetypeDetailAsync(archetype);
    }

    public Task ShowWarriorArchetypeDetailAsync(WarriorArchetype archetype) =>
        detailDialogs.ShowWarriorArchetypeDetailDialogAsync(archetype, Array.Empty<NamedRef>());

    public Task ShowWarriorDetailAsync(Warrior warrior, string archetypeName, IReadOnlyList<SpecialRuleChip> specialRules,
        IReadOnlyList<WarriorEquipment> equipment) =>
        detailDialogs.ShowWarriorDetailDialogAsync(warrior, archetypeName, specialRules, equipment);

    public Task ShowSpecialRuleDetailAsync(SpecialRule rule) => detailDialogs.ShowSpecialRuleDetailDialogAsync(rule);

    public Task ShowSkillDetailAsync(Skill skill) => detailDialogs.ShowSkillDetailDialogAsync(skill);

    public Task ShowSpellDetailAsync(Spell spell) => detailDialogs.ShowSpellDetailDialogAsync(spell);

    public Task ShowWarbandArchetypeDetailAsync(WarbandArchetype archetype) => detailDialogs.ShowWarbandArchetypeDetailDialogAsync(archetype);

    public Task ShowHiredSwordDetailAsync(HiredSword hiredSword) => detailDialogs.ShowHiredSwordDetailDialogAsync(hiredSword);

    public Task<IReadOnlyList<SellableEquipmentCandidate>> PickSaleAsync(IReadOnlyList<SellableEquipmentCandidate> candidates) =>
        sellEquipmentPicker.PickSaleAsync(candidates);

    public async Task<IReadOnlyList<MaterialChoice>?> PickMaterialsAsync(IReadOnlyList<MaterialChoice> choices)
    {
        var confirmed = await DialogStack.Instance.PushAsync(new MaterialPickerDialog(new MaterialPickerDialogViewModel(choices, detailDialogs)),
            BaseViewModel.CurrentPage);
        return confirmed == true ? choices : null;
    }

    public Task<int> ShowActionSheetAsync(string title, IReadOnlyList<string> options) =>
        DialogStack.Instance.PushAsync(new ActionSheetDialog(new ActionSheetDialogViewModel(title, options.ToArray(),
            LocalizationService.Instance["BtnCancel"])), BaseViewModel.CurrentPage);

    public Task ShowEquipmentDetailAsync(EquipmentItem item, SpecialRule? materialRule) =>
        detailDialogs.ShowEquipmentDetailDialogAsync(item, materialRule);

    public Task ShowEquipmentDetailAsync(EquipmentItem item, SpecialRule? materialRule, int? foundValueOverride, SpecialRule? blessingRule) =>
        detailDialogs.ShowEquipmentDetailDialogAsync(item, materialRule, foundValueOverride, blessingRule);

    public Task<string?> ShowPromptAsync(string title, string message, string initialValue)
    {
        var loc = LocalizationService.Instance;
        return DialogStack.Instance.PushAsync(new PromptDialog(new PromptDialogViewModel(title, message, string.Empty, initialValue,
            loc["DialogYes"], loc["DialogNo"])), BaseViewModel.CurrentPage);
    }

    public Task<(EquipmentItem Item, SpecialRule? MaterialRule)?> PickRareEquipmentAsync(int warbandArchetypeId,
        HashSet<int> allowedEquipmentListItemIds, int availableGold) =>
        equipmentPicker.PickRareEquipmentAsync(warbandArchetypeId, allowedEquipmentListItemIds, availableGold);

    public Task<DramatisPersona?> PickDramatisPersonaAsync(int? warbandArchetypeId, IReadOnlyCollection<int>? excludedDramatisPersonaIds) =>
        dramatisPersonaPicker.PickDramatisPersonaAsync(warbandArchetypeId, excludedDramatisPersonaIds);

    public Task ShowDramatisPersonaDetailAsync(DramatisPersona persona, bool asPair) => asPair
        ? detailDialogs.ShowDramatisPersonaPairDetailDialogAsync(persona)
        : detailDialogs.ShowDramatisPersonaDetailDialogAsync(persona);

    public Task<HiredSwordLoadoutPick?> ChooseHiredSwordLoadoutAsync(HiredSword hiredSword, IReadOnlyCollection<EquipmentItem> catalogue,
        int? currentChoiceIndex) =>
        HiredSwordLoadoutChooser.ChooseAsync(hiredSword, catalogue, currentChoiceIndex, (title, options) =>
            DialogStack.Instance.PushAsync(new ActionSheetDialog(new ActionSheetDialogViewModel(title, options,
                LocalizationService.Instance["BtnCancel"])), BaseViewModel.CurrentPage));

    public Task<HiredSword?> PickHiredSwordAsync(int? warbandArchetypeId, IReadOnlyList<int>? excludedHiredSwordIds) =>
        hiredSwordPicker.PickHiredSwordAsync(warbandArchetypeId, excludedHiredSwordIds);

    public Task<IReadOnlyList<Skill>> PickSkillAsync(int warbandArchetypeId, int? warriorArchetypeId = null,
        IReadOnlyList<SkillCategory>? allowedCategories = null, IReadOnlyList<int>? extraAllowedSkillIds = null, bool singleSelect = false,
        Warrior? forWarrior = null, bool forWarriorIsSpellcaster = false, IReadOnlyCollection<int>? excludedSkillIds = null) =>
        skillPicker.PickSkillAsync(warbandArchetypeId, warriorArchetypeId, allowedCategories, extraAllowedSkillIds, singleSelect,
            forWarrior, forWarriorIsSpellcaster, excludedSkillIds);

    public Task<IReadOnlyList<Spell>> PickSpellsAsync(IReadOnlyList<int> allowedMagicSchoolIds) => spellPicker.PickSpellsAsync(allowedMagicSchoolIds);

    public Task<Spell?> RollSpellAsync(IReadOnlyList<MagicSchool> schools, IReadOnlyCollection<int> knownSpellIds, bool allowDuplicate) =>
        DialogStack.Instance.PushAsync(new SpellRollDialog(new SpellRollDialogViewModel(schools.ToList(), library, detailDialogs, knownSpellIds,
            allowDuplicate)), BaseViewModel.CurrentPage);
}

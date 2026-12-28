using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Ce qu'un résultat d'Exploration accorde et que le joueur choisit : Héros envoyé (La Fosse), branche au choix
/// d'un résultat conditionné par la bande, Hommes de main offerts, prisonnier équipé, arme bénie, XP répartie, Franc-Tireur
/// offert. Les choix qui visent « un de vos Héros » ne proposent que des Héros, promus compris.</summary>
public sealed partial class ExplorationStepsViewModel
{
    /// <summary>Remet à vide ce que le joueur a choisi pour un résultat ou une branche précédents.</summary>
    private void ResetGrants()
    {
        ResetBranchDependentInput();
        // Franc-Tireur offert : un choix fait sur un jet précédent ne reste pas validé pour un jet qui ne le déclenche plus.
        SelectedFreeHiredSword = null;
        FreeHiredSwordError = null;
    }

    // --- Héros envoyé (La Fosse) ---------------------------------------------------------------------------------------
    // Le joueur expose un Héros AVANT de connaître le sous-jet, sans caractéristique comparée. Optionnel (« si vous le
    // souhaitez ») : ne rien choisir laisse le sous-jet caché (ShowExplorationSubRoll).

    public bool ShowSentHeroPicker => TriggeredExplorationResult?.RequiresSentHero == true;

    public List<WarriorOutcomeRow> SentHeroEligibleHeroes => ExplorationEligibleHeroes;

    /// <summary>« Passer son chemin » en premier, sélectionné par défaut : ne rien choisir est une réponse complète.</summary>
    public List<SentHeroOption> SentHeroOptions =>
        new List<SentHeroOption> { new(Loc["EndOfGamePassByOption"], null) }
            .Concat(SentHeroEligibleHeroes.Select(h => new SentHeroOption(h.Name, h)))
            .ToList();

    public sealed record SentHeroOption(string DisplayName, WarriorOutcomeRow? Hero);

    private SentHeroOption? selectedSentHeroOption;

    /// <summary>Même garde que SelectedStatTestHeroOption : toute valeur absente des options est ignorée.</summary>
    public SentHeroOption? SelectedSentHeroOption
    {
        get => selectedSentHeroOption;
        set
        {
            if (value is null || !SentHeroOptions.Contains(value)) return;
            if (!SetProperty(ref selectedSentHeroOption, value)) return;
            SentHero = value.Hero;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowExplorationSubRoll))]
    private WarriorOutcomeRow? sentHero;

    /// <summary>Héros dévoré par La Fosse (ExplorationOutcome.CausesDeath), marqué Mort à Terminer.</summary>
    public WarriorOutcomeRow? PitDevouredHero => ResolvedExplorationOutcome?.CausesDeath == true ? SentHero : null;

    private readonly HashSet<WarriorOutcomeRow> _watchedPromotedRows = new();

    /// <summary>Un Héros promu est apparu ou a disparu (promotion refusée en revenant en arrière) : le disparu n'est plus
    /// envoyé ni testé, l'XP répartie d'un promu est suivie, et les listes de Héros sont relues.</summary>
    public void PromotedHeroesChanged(WarriorOutcomeRow? removed)
    {
        if (removed is not null)
        {
            if (SentHero == removed) SelectedSentHeroOption = SentHeroOptions[0];
            if (StatTestHero == removed) SelectedStatTestHeroOption = StatTestHeroOptions[0];
            if (_watchedPromotedRows.Remove(removed)) removed.PropertyChanged -= OnHeroRowChanged;
        }
        foreach (var row in Roster.PromotedHeroRows.Where(r => r != removed && _watchedPromotedRows.Add(r)))
            row.PropertyChanged += OnHeroRowChanged;
        OnPropertyChanged(nameof(SurvivingHeroCount));
        OnPropertyChanged(nameof(ExplorationDiceCount));
        OnPropertyChanged(nameof(SentHeroOptions));
        OnPropertyChanged(nameof(SentHeroEligibleHeroes));
        OnPropertyChanged(nameof(StatTestHeroOptions));
        OnPropertyChanged(nameof(StatTestEligibleHeroes));
        OnPropertyChanged(nameof(DistributedExperienceEligibleHeroes));
        OnPropertyChanged(nameof(DistributedExperienceRemaining));
    }

    // --- Branche au choix d'un résultat conditionné par la bande (Traînard, Prisonniers, Sanctuaire, Cimetière) --------
    // Toutes les branches sont proposées, celle du livre pour cette bande pré-cochée ; une autre reste possible, signalée
    // par un message ambre (WarbandBranchWarning), jamais bloquant (2026-10-24, validé sur maquette).

    public sealed record ExplorationBranchOption(ExplorationOutcome Outcome, string Text);

    [ObservableProperty]
    private List<ExplorationBranchOption> warbandBranchOptions = new();

    private ExplorationBranchOption? selectedWarbandBranch;

    /// <summary>Même garde que SelectedSentHeroOption. Changer de branche repart d'une saisie vierge pour tout ce qui en
    /// dépend avant d'appliquer la nouvelle.</summary>
    public ExplorationBranchOption? SelectedWarbandBranch
    {
        get => selectedWarbandBranch;
        set
        {
            if (value is null || !WarbandBranchOptions.Contains(value)) return;
            if (!SetProperty(ref selectedWarbandBranch, value)) return;

            ResetBranchDependentInput();
            ApplyResolvedOutcome(value.Outcome);
            OnPropertyChanged(nameof(WarbandBranchWarning));
            OnPropertyChanged(nameof(HasWarbandBranchWarning));
            if (value.Outcome.GrantsFreeHenchmanArchetypeOfficialId is { } henchmanId && ResolvedFreeHenchman is null)
                _ = LoadFreeHenchmanFromOtherWarbandAsync(henchmanId);
        }
    }

    /// <summary>Null tant que la branche cochée est celle du livre pour cette bande. Sinon : les bandes à qui le livre la
    /// réserve, ou pour la branche « toutes les autres bandes » le rappel que cette bande a sa propre option.</summary>
    public string? WarbandBranchWarning
    {
        get
        {
            if (TriggeredExplorationResult is not { } result || SelectedWarbandBranch is not { } branch) return null;
            if (!ExplorationOutcomeResolver.IsOutsideWarbandRestriction(result, branch.Outcome, _catalog.WarbandArchetypeOfficialId)) return null;

            var reservedTo = branch.Outcome.RestrictedToWarbandArchetypeOfficialIds;
            if (reservedTo.Count == 0) return Loc["EndOfGameBranchOtherWarbandsWarning"];
            var names = reservedTo.Select(id => _catalog.WarbandArchetypeNamesByOfficialId.GetValueOrDefault(id, id));
            return string.Format(Loc["EndOfGameBranchReservedWarning"], string.Join(", ", names));
        }
    }

    public bool HasWarbandBranchWarning => WarbandBranchWarning is not null;

    /// <summary>Tap sur le texte d'une branche (Label frère du RadioButton).</summary>
    [RelayCommand]
    private void SelectWarbandBranch(ExplorationBranchOption option) => SelectedWarbandBranch = option;

    /// <summary>Ce qui dépend de la branche (les dés, le résultat déclenché et le Héros envoyé ne changent pas).</summary>
    private void ResetBranchDependentInput()
    {
        ClearAmounts();
        DistributedExperienceTotal = string.Empty;
        DistributedExperienceError = null;
        foreach (var hero in AllOutcomeRows)
        {
            hero.DistributedExplorationExperience = 0;
            hero.LeaderExplorationExperience = 0;
        }
        SelectedEquippedHenchmanGroupOption = EquippedHenchmanGroupOptions[0];
        EquippedHenchmanError = null;
        SelectedWeaponBlessingOption = WeaponBlessingOptions[0];
    }

    /// <summary>Le Zombie offert appartient aux Morts-Vivants : une autre bande qui choisit cette branche ne l'a pas dans son
    /// catalogue. Cherché à la demande plutôt qu'à l'ouverture (tout le catalogue de guerriers pour un cas rare).</summary>
    private async Task LoadFreeHenchmanFromOtherWarbandAsync(string henchmanOfficialId)
    {
        if (_otherWarbandHenchmenByOfficialId.ContainsKey(henchmanOfficialId)) return;
        var archetype = await _catalog.FindWarriorArchetypeAsync(henchmanOfficialId, Loc.Language);
        if (archetype is null) return;
        _otherWarbandHenchmenByOfficialId[henchmanOfficialId] = archetype;
        OnPropertyChanged(nameof(ResolvedFreeHenchman));
    }

    private readonly Dictionary<string, WarriorArchetype> _otherWarbandHenchmenByOfficialId = new();

    // --- Hommes de main offerts (Traînard, Prisonniers) ----------------------------------------------------------------

    /// <summary>Type offert par la branche (Zombie), affiché en puce tapable comme un objet trouvé.</summary>
    public WarriorArchetype? ResolvedFreeHenchman => ResolvedExplorationOutcome?.GrantsFreeHenchmanArchetypeOfficialId is { } id
        ? _catalog.WarriorArchetypesByOfficialId.GetValueOrDefault(id) ?? _otherWarbandHenchmenByOfficialId.GetValueOrDefault(id) : null;

    /// <summary>Hommes de main gratuits qui rejoignent la bande (0 tant que le jet de quantité n'est pas saisi) - repris
    /// partout où l'assistant compte l'effectif d'après-partie.</summary>
    public int ExplorationFreeHenchmanCount =>
        ResolvedFreeHenchman is not null && int.TryParse(ExplorationItemQuantity, out var quantity) && quantity > 0 ? quantity : 0;

    /// <summary>Groupe existant qu'un prisonnier équipé rejoint (+1) - null sans choix ou sans cette branche.</summary>
    public WarriorOutcomeRow? ExplorationEquippedHenchmanGroup =>
        HasOptionalEquippedHenchmanGrant ? SelectedEquippedHenchmanGroupOption?.Group : null;

    /// <summary>Têtes ajoutées à un type de guerrier par l'Exploration (plafonds MaxCount du recrutement).</summary>
    public int ExplorationJoinedCountForArchetype(int warriorArchetypeId) =>
        (ResolvedFreeHenchman?.Id == warriorArchetypeId ? ExplorationFreeHenchmanCount : 0)
        + (ExplorationEquippedHenchmanGroup?.Warrior.WarriorArchetypeId == warriorArchetypeId ? 1 : 0);

    public int ExplorationJoinedHeadCount => ExplorationFreeHenchmanCount + (ExplorationEquippedHenchmanGroup is null ? 0 : 1);

    // --- Prisonnier équipé (Prisonniers, « autres bandes ») ------------------------------------------------------------
    // Rejoint un groupe d'Hommes de main RÉEL de la bande, gratuitement ; seul l'équipement actuel du groupe, répliqué, est
    // payé. « Ne pas recruter » par défaut ; Suivant bloqué si le solde passerait négatif.

    public bool HasOptionalEquippedHenchmanGrant => ResolvedExplorationOutcome?.GrantsOptionalEquippedHenchman == true;

    public sealed record EquippedHenchmanGroupOption(string DisplayName, WarriorOutcomeRow? Group, int EquipmentCost);

    public List<EquippedHenchmanGroupOption> EquippedHenchmanGroupOptions =>
        new List<EquippedHenchmanGroupOption> { new(Loc["EndOfGameDoNotRecruitOption"], null, 0) }
            .Concat(_rows.Where(r => !r.IsHero && !r.IsDeadFromInjuries).Select(r =>
                new EquippedHenchmanGroupOption($"{r.ArchetypeName} (x{r.HeadCount}) — {EquippedHenchmanGroupCost(r)} {Loc["LibGoldCrownsAbbr"]}", r, EquippedHenchmanGroupCost(r))))
            .ToList();

    /// <summary>Tout l'équipement d'une figurine : la quantité d'une ligne vaut pour une figurine.</summary>
    private static int EquippedHenchmanGroupCost(WarriorOutcomeRow group) =>
        group.Warrior.Equipment.Sum(e => e.Quantity * EquipmentPricing.CalculateCost(e.Item.Cost, e.MaterialRule?.CostMultiplier, isFree: false));

    private EquippedHenchmanGroupOption? selectedEquippedHenchmanGroupOption;

    /// <summary>Même garde que SelectedSentHeroOption. Son coût dispute la trésorerie unique de l'assistant.</summary>
    public EquippedHenchmanGroupOption? SelectedEquippedHenchmanGroupOption
    {
        get => selectedEquippedHenchmanGroupOption;
        set
        {
            if (value is null || !EquippedHenchmanGroupOptions.Contains(value)) return;
            if (!SetProperty(ref selectedEquippedHenchmanGroupOption, value)) return;

            OnPropertyChanged(nameof(ShowEquippedHenchmanTreasury));
            if (value.Group is not null) EquippedHenchmanError = null;
            Session.NotifyDecisionsChanged();
        }
    }

    [ObservableProperty]
    private string? equippedHenchmanError;

    /// <summary>Masqué tant que « Ne pas recruter » reste choisi.</summary>
    public bool ShowEquippedHenchmanTreasury => SelectedEquippedHenchmanGroupOption?.Group is not null;

    /// <summary>Le solde unique de l'assistant, coût du prisonnier équipé déjà retranché ; négatif = Suivant bloqué.</summary>
    public int EquippedHenchmanTreasuryAfter => Session.Draft(DraftStage.Final).Treasury;

    public bool CanAffordEquippedHenchman => SelectedEquippedHenchmanGroupOption?.Group is null || Session.Draft(DraftStage.Final).Treasury >= 0;

    /// <summary>Le solde de l'assistant a changé (une décision d'une autre étape).</summary>
    public void RefreshTreasury()
    {
        OnPropertyChanged(nameof(EquippedHenchmanTreasuryAfter));
        OnPropertyChanged(nameof(CanAffordEquippedHenchman));
    }

    // --- Bénédiction d'arme (Sanctuaire) -------------------------------------------------------------------------------
    // Une arme déjà portée par un Héros vivant (jamais un groupe, jamais la réserve) reçoit la règle « Arme bénie ».

    public bool HasWeaponBlessingGrant => ResolvedExplorationOutcome?.GrantsWeaponBlessing == true;

    public sealed record WeaponBlessingOption(string DisplayName, WarriorOutcomeRow? Hero, WarriorEquipment? Equipment);

    public List<WeaponBlessingOption> WeaponBlessingOptions =>
        new List<WeaponBlessingOption> { new(Loc["EndOfGameDoNotBlessOption"], null, null) }
            .Concat(_rows.Where(r => r.IsHero && !r.IsDeadFromInjuries)
                .SelectMany(hero => hero.Warrior.Equipment
                    .Where(e => e.Item.Category is EquipmentCategory.MeleeWeapon or EquipmentCategory.MissileWeapon or EquipmentCategory.BlackPowderWeapon)
                    .Select(e => new WeaponBlessingOption($"{hero.Name} — {e.NameDisplay}", hero, e))))
            .ToList();

    private WeaponBlessingOption? selectedWeaponBlessingOption;

    /// <summary>Même garde que SelectedSentHeroOption.</summary>
    public WeaponBlessingOption? SelectedWeaponBlessingOption
    {
        get => selectedWeaponBlessingOption;
        set
        {
            if (value is null || !WeaponBlessingOptions.Contains(value)) return;
            if (!SetProperty(ref selectedWeaponBlessingOption, value)) return;
            OnPropertyChanged(nameof(BlessedWeaponPreview));
        }
    }

    /// <summary>Aperçu jamais persisté de l'arme choisie une fois bénie (« Épée (G, B) »).</summary>
    public WarriorEquipment? BlessedWeaponPreview => SelectedWeaponBlessingOption?.Equipment is { } equipment
        ? new WarriorEquipment
        {
            Item = equipment.Item,
            MaterialRule = equipment.MaterialRule,
            BlessingRule = _catalog.SpecialRulesByOfficialId.GetValueOrDefault(OfficialIds.BlessedWeaponRule),
            Quantity = equipment.Quantity
        }
        : null;

    // --- Expérience répartie entre les Héros (Prisonniers, Possédés) ---------------------------------------------------
    // Le total est le jet du joueur ; seule la répartition entre Héros est un choix libre.

    public bool HasDistributedHeroExperienceGrant => ResolvedExplorationOutcome?.GrantsDistributedHeroExperienceFormula is not null;

    public List<WarriorOutcomeRow> DistributedExperienceEligibleHeroes => ExplorationEligibleHeroes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DistributedExperienceRemaining))]
    private string distributedExperienceTotal = string.Empty;

    [ObservableProperty]
    private string? distributedExperienceError;

    partial void OnDistributedExperienceTotalChanged(string value) { if (!string.IsNullOrWhiteSpace(value)) DistributedExperienceError = null; }

    /// <summary>Null tant que le total n'est pas un nombre, distinct de 0 (entièrement réparti).</summary>
    public int? DistributedExperienceRemaining => int.TryParse(DistributedExperienceTotal, out var total)
        ? total - DistributedExperienceEligibleHeroes.Sum(h => h.DistributedExplorationExperience)
        : null;

    [RelayCommand]
    private void AutoRollDistributedExperience()
    {
        if (DiceFormula.TryRoll(ResolvedExplorationOutcome?.GrantsDistributedHeroExperienceFormula) is { } roll)
            DistributedExperienceTotal = roll.ToString();
    }

    [RelayCommand]
    private void IncrementDistributedExperience(WarriorOutcomeRow hero)
    {
        if (DistributedExperienceRemaining is > 0) hero.DistributedExplorationExperience++;
    }

    [RelayCommand]
    private void DecrementDistributedExperience(WarriorOutcomeRow hero)
    {
        if (hero.DistributedExplorationExperience > 0) hero.DistributedExplorationExperience--;
    }

    // --- Franc-Tireur offert (Une Faveur Rendue) -----------------------------------------------------------------------
    // Gratuit pour la prochaine bataille (solde prépayée à Terminer). Le sélecteur montre tout le catalogue ; un choix
    // réservé à d'autres bandes est signalé en ambre (FreeHiredSwordWarning).

    public bool HasFreeHiredSwordGrant => ResolvedExplorationOutcome?.GrantsFreeHiredSword == true;

    /// <summary>Faux si la bande n'a aucun Franc-Tireur éligible : aucun choix exigé (impossible).</summary>
    public bool HasEligibleFreeHiredSwords => Roster.EligibleHiredSwords.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FreeHiredSwordChipItems))]
    [NotifyPropertyChangedFor(nameof(FreeHiredSwordWarning))]
    [NotifyPropertyChangedFor(nameof(HasFreeHiredSwordWarning))]
    [NotifyPropertyChangedFor(nameof(FreeHiredSword))]
    private HiredSword? selectedFreeHiredSword;

    /// <summary>Le Franc-Tireur offert retenu : seulement si la branche résolue l'accorde.</summary>
    public HiredSword? FreeHiredSword => HasFreeHiredSwordGrant ? SelectedFreeHiredSword : null;

    public string? FreeHiredSwordWarning =>
        SelectedFreeHiredSword is { RestrictedToWarbandArchetypeIds.Count: > 0 } hiredSword
        && !hiredSword.RestrictedToWarbandArchetypeIds.Contains(_warband?.WarbandArchetypeId ?? 0)
            ? Loc["EndOfGameFreeHiredSwordOutsideWarning"]
            : null;

    public bool HasFreeHiredSwordWarning => FreeHiredSwordWarning is not null;

    partial void OnSelectedFreeHiredSwordChanged(HiredSword? value)
    {
        FreeHiredSwordError = null;
        _roster?.FreeHiredSwordChanged(value?.Id);
        if (value is null) FreeHiredSwordLoadout = null;
    }

    /// <summary>0 ou 1 élément, pour la liste de puces de l'étape.</summary>
    public List<HiredSword> FreeHiredSwordChipItems => SelectedFreeHiredSword is { } h ? new List<HiredSword> { h } : new List<HiredSword>();

    [ObservableProperty]
    private string? freeHiredSwordError;

    /// <summary>Sélection unique, sans les types déjà engagés ni celui choisi (payant) à l'étape Francs-Tireurs.</summary>
    [RelayCommand]
    private async Task AddFreeHiredSword()
    {
        var excludedIds = _rows.Where(r => r.Warrior.IsHiredSword)
            .Select(r => r.Warrior.HiredSwordId!.Value).ToList();
        if (Roster.HiredSwordChosenForHire is { } alreadyChosenElsewhere) excludedIds.Add(alreadyChosenElsewhere.Id);

        var hiredSword = await Dialogs.PickHiredSwordAsync(null, excludedIds);
        if (hiredSword is null) return;
        // Lot d'équipement au choix (Ogre, Tueur de Trolls) : ✕ = pas de Franc-Tireur choisi.
        var loadout = await Dialogs.ChooseHiredSwordLoadoutAsync(hiredSword, _catalog.EquipmentCatalogue, null);
        if (loadout is null) return;

        FreeHiredSwordLoadout = loadout;
        SelectedFreeHiredSword = hiredSword;
    }

    /// <summary>Lot d'équipement du Franc-Tireur offert (s'il en a).</summary>
    [ObservableProperty]
    private HiredSwordLoadoutPick? freeHiredSwordLoadout;

    /// <summary>« Changer l'équipement » : rouvre le choix du lot ; ✕ garde l'actuel.</summary>
    [RelayCommand]
    private async Task ChangeFreeHiredSwordLoadout()
    {
        if (SelectedFreeHiredSword is not { } hiredSword) return;
        var loadout = await Dialogs.ChooseHiredSwordLoadoutAsync(hiredSword, _catalog.EquipmentCatalogue, FreeHiredSwordLoadout?.ChoiceIndex);
        if (loadout is not null && SelectedFreeHiredSword == hiredSword) FreeHiredSwordLoadout = loadout;
    }

    [RelayCommand]
    private void RemoveFreeHiredSword(HiredSword hiredSword) => SelectedFreeHiredSword = null;
}

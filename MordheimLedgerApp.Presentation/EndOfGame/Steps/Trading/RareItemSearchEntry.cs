using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Effects;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>La recherche d'un Héros à l'étape Objets rares (livre p. 145 : « roll 2D6 and compare the result to the number
/// stated... You may also only make one roll for each Hero »), puis sa carte d'achat. Un Héros cherche un objet rare ou un
/// personnage spécial (p. 146), jamais les deux, et rien ne l'y oblige. Trouver n'achète rien : l'étape Achat décide
/// (<see cref="WantsToBuy"/>, <see cref="WantsToRecruit"/>).</summary>
public partial class RareItemSearchEntry : ObservableObject
{
    private readonly ILocalizer _loc;

    /// <summary>La réserve a encore l'objet que le personnage accepte, sans compter ceux promis par d'autres cartes.</summary>
    private readonly Func<RareItemSearchEntry, bool> _isPaymentItemLeft;

    public RareItemSearchEntry(WarriorOutcomeRow hero, ILocalizer loc, Func<RareItemSearchEntry, bool> isPaymentItemLeft)
    {
        Hero = hero;
        _loc = loc;
        _isPaymentItemLeft = isPaymentItemLeft;
        CharacterInitiative = hero.Warrior.Initiative;
    }

    public WarriorOutcomeRow Hero { get; }
    public string HeroName => Hero.Name;

    /// <summary>Faux = objet rare, vrai = personnage spécial (« Heroes who are looking for a special character cannot look
    /// for rare items »). En changer efface la recherche des deux côtés.</summary>
    [ObservableProperty]
    private bool isSearchingForCharacter;

    partial void OnIsSearchingForCharacterChanged(bool value)
    {
        SelectedItem = null;
        SelectedCharacter = null;
    }

    /// <summary>Chaque moitié du sélecteur Objet/Personnage demande son mode, elle ne bascule pas.</summary>
    [RelayCommand]
    private void SetSearchMode(bool searchingForCharacter) => IsSearchingForCharacter = searchingForCharacter;

    // --- Objet rare --------------------------------------------------------------------------------------------------

    /// <summary>Objet recherché, null si le Héros ne cherche rien. En choisir un autre efface matériau, jets et achat.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedItem))]
    [NotifyPropertyChangedFor(nameof(SelectedItemDisplayName))]
    [NotifyPropertyChangedFor(nameof(EffectiveRarity))]
    [NotifyPropertyChangedFor(nameof(RarityDisplay))]
    [NotifyPropertyChangedFor(nameof(HasRarity))]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    [NotifyPropertyChangedFor(nameof(IsSuccess))]
    [NotifyPropertyChangedFor(nameof(HasVariablePrice))]
    [NotifyPropertyChangedFor(nameof(CostDisplay))]
    [NotifyPropertyChangedFor(nameof(EffectiveCost))]
    [NotifyPropertyChangedFor(nameof(IsPurchased))]
    [NotifyPropertyChangedFor(nameof(ResultDisplay))]
    private EquipmentItem? selectedItem;

    partial void OnSelectedItemChanged(EquipmentItem? value)
    {
        SelectedMaterial = null;
        Roll = string.Empty;
        RollError = null;
        WantsToBuy = true;
        PriceRoll = string.Empty;
        PriceRollError = null;
    }

    /// <summary>Gromril ou Ithilmar pris sur la tuile du sélecteur : une arme commune devient rare, à la rareté du
    /// matériau (<see cref="EffectiveRarity"/>). Suit l'objet dans la réserve.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EffectiveRarity))]
    [NotifyPropertyChangedFor(nameof(RarityDisplay))]
    [NotifyPropertyChangedFor(nameof(HasRarity))]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    [NotifyPropertyChangedFor(nameof(IsSuccess))]
    [NotifyPropertyChangedFor(nameof(CostDisplay))]
    [NotifyPropertyChangedFor(nameof(EffectiveCost))]
    [NotifyPropertyChangedFor(nameof(IsPurchased))]
    [NotifyPropertyChangedFor(nameof(ResultDisplay))]
    [NotifyPropertyChangedFor(nameof(SelectedItemDisplayName))]
    private SpecialRule? selectedMaterial;

    /// <summary>Total des 2D6 saisi, sans le bonus.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalRoll))]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    [NotifyPropertyChangedFor(nameof(IsSuccess))]
    [NotifyPropertyChangedFor(nameof(IsPurchased))]
    [NotifyPropertyChangedFor(nameof(ResultDisplay))]
    [NotifyPropertyChangedFor(nameof(RollBreakdown))]
    [NotifyPropertyChangedFor(nameof(HasRollBreakdown))]
    private string roll = string.Empty;

    [ObservableProperty]
    private string? rollError;

    partial void OnRollChanged(string value) { if (!string.IsNullOrWhiteSpace(value)) RollError = null; }

    /// <summary>Bonus détectés (Débrouillard, gemmes du Bijoutier...), pré-cochés et décochables. Avant l'ouverture de
    /// l'étape, le bonus est celui des objets portés (RareItemSearchBonus).</summary>
    public ObservableCollection<EffectToggle> BonusToggles { get; } = new();
    public bool HasBonusEffects { get; private set; }
    public bool HasBonusToggles => BonusToggles.Count > 0;

    /// <summary>Relit les bonus à chaque ouverture de l'étape. Un bonus déjà vu garde la case du joueur, sauf si sa
    /// condition a changé depuis.</summary>
    public void SetBonusEffects(IEnumerable<ActiveEffect> effects)
    {
        HasBonusEffects = true;
        var previousOn = BonusToggles.ToDictionary(t => t.Effect.Key, t => (t.IsOn, t.Effect.ConditionMet));
        foreach (var old in BonusToggles) old.Changed -= NotifyBonusChanged;
        BonusToggles.Clear();
        foreach (var effect in effects)
        {
            var amount = EffectValues.ParseAmount(effect.Effect.Value);
            var toggle = new EffectToggle(effect, amount, EffectValues.FormatModifier(amount), _loc);
            if (previousOn.TryGetValue(effect.Key, out var was) && was.ConditionMet == effect.ConditionMet) toggle.IsOn = was.IsOn;
            toggle.Changed += NotifyBonusChanged;
            BonusToggles.Add(toggle);
        }
        OnPropertyChanged(nameof(HasBonusToggles));
        NotifyBonusChanged();
    }

    /// <summary>Modificateur libre (situation, règle maison...) : ce que les effets ne modélisent pas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FreeModifierDisplay))]
    private int freeModifier;

    partial void OnFreeModifierChanged(int value) => NotifyBonusChanged();

    public string FreeModifierDisplay => EffectValues.FormatModifier(FreeModifier);

    [RelayCommand]
    private void IncrementFreeModifier() => FreeModifier = Math.Min(FreeModifier + 1, 12);

    [RelayCommand]
    private void DecrementFreeModifier() => FreeModifier = Math.Max(FreeModifier - 1, -12);

    public int Bonus => HasBonusEffects
        ? BonusToggles.Where(t => t.IsOn).Sum(t => t.Amount) + FreeModifier
        : RareItemSearchBonus.EffectiveBonus(Hero.Warrior);

    public bool HasBonus => Bonus != 0;

    /// <summary>« 8 + 3 = 11 » sous le jet quand un bonus s'y ajoute.</summary>
    public string? RollBreakdown => int.TryParse(Roll, out var roll) && Bonus != 0
        ? $"{roll} {(Bonus > 0 ? "+" : "−")} {Math.Abs(Bonus)} = {roll + Bonus}"
        : null;

    public bool HasRollBreakdown => RollBreakdown is not null;

    private void NotifyBonusChanged()
    {
        OnPropertyChanged(nameof(Bonus));
        OnPropertyChanged(nameof(HasBonus));
        OnPropertyChanged(nameof(BonusDisplay));
        OnPropertyChanged(nameof(TotalRoll));
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(IsSuccess));
        OnPropertyChanged(nameof(IsFound));
        OnPropertyChanged(nameof(IsPurchased));
        OnPropertyChanged(nameof(ResultDisplay));
        OnPropertyChanged(nameof(RollBreakdown));
        OnPropertyChanged(nameof(HasRollBreakdown));
    }

    public string BonusDisplay => string.Format(_loc["EndOfGameRareItemBonusFormat"], Bonus);

    public bool HasSelectedItem => SelectedItem is not null;

    /// <summary>« Épée (G) » quand un matériau a été pris sur la tuile, sinon le nom de l'objet.</summary>
    public string? SelectedItemDisplayName => SelectedItem is null ? null
        : SelectedMaterial?.Abbreviation is { Length: > 0 } abbr ? $"{SelectedItem.Name} ({abbr})" : SelectedItem.Name;

    /// <summary>La plus haute rareté de l'objet et de son matériau (Gromril 11, Ithilmar 9). Null pour un objet commun sans
    /// matériau : rien à chercher.</summary>
    public int? EffectiveRarity => (SelectedItem?.Rarity, SelectedMaterial?.Rarity) switch
    {
        ({ } itemRarity, { } materialRarity) => Math.Max(itemRarity, materialRarity),
        ({ } itemRarity, null) => itemRarity,
        (null, { } materialRarity) => materialRarity,
        _ => null
    };

    public bool HasRarity => EffectiveRarity is not null;

    public string RarityDisplay => EffectiveRarity is { } r ? string.Format(_loc["EndOfGameRareItemRarityFormat"], r) : string.Empty;

    public int? TotalRoll => int.TryParse(Roll, out var r) ? r + Bonus : null;

    public bool HasResult => EffectiveRarity is not null && TotalRoll is not null;

    /// <summary>« If the roll is equal or greater, the item is available. »</summary>
    public bool IsSuccess => Hero.CanSearchRareItems && HasResult && TotalRoll >= EffectiveRarity;

    public string ResultDisplay => !HasResult
        ? string.Empty
        : string.Format(_loc[IsSuccess ? "EndOfGameRareItemSuccessFormat" : "EndOfGameRareItemFailureFormat"], TotalRoll);

    // --- Achat de l'objet --------------------------------------------------------------------------------------------

    /// <summary>Lignes Marchandage de la carte d'achat, une par Héros qui l'a.</summary>
    public ObservableCollection<HaggleRow> HaggleRows { get; } = new();
    public bool HasHaggleRows => HaggleRows.Count > 0;
    public void NotifyHaggleRowsChanged() => OnPropertyChanged(nameof(HasHaggleRows));

    /// <summary>Prix à supplément aléatoire (« 10 gc + 1D6 »).</summary>
    public bool HasVariablePrice => SelectedItem?.CostRandomMax is not null;

    /// <summary>Part fixe du prix, matériau compris ; le supplément s'y ajoute sans être multiplié.</summary>
    public int? BaseCost => SelectedItem is null ? null : EquipmentPricing.CalculateCost(SelectedItem.Cost, SelectedMaterial?.CostMultiplier, isFree: false);

    /// <summary>Le prix, ou l'invitation à jeter le supplément tant qu'il manque.</summary>
    public string CostDisplay => !HasVariablePrice
        ? (BaseCost is { } fixedCost ? string.Format(_loc["EndOfGameRareItemFixedCostFormat"], fixedCost) : string.Empty)
        : EffectiveCost is { } resolvedCost
            ? string.Format(_loc["EndOfGameRareItemFixedCostFormat"], resolvedCost)
            : _loc["EndOfGameRareItemRollPricePrompt"];

    /// <summary>Supplément de prix saisi, vide tant qu'il n'est pas jeté.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PriceSupplement))]
    [NotifyPropertyChangedFor(nameof(EffectiveCost))]
    [NotifyPropertyChangedFor(nameof(CostDisplay))]
    [NotifyPropertyChangedFor(nameof(IsPurchased))]
    private string priceRoll = string.Empty;

    [ObservableProperty]
    private string? priceRollError;

    partial void OnPriceRollChanged(string value) { if (!string.IsNullOrWhiteSpace(value)) PriceRollError = null; }

    /// <summary>0 pour un prix fixe, null pour un supplément pas encore jeté.</summary>
    public int? PriceSupplement => !HasVariablePrice ? 0 : (int.TryParse(PriceRoll, out var r) ? r : null);

    /// <summary>Prix total, null tant que le supplément n'est pas jeté.</summary>
    public int? EffectiveCost => BaseCost is { } b && PriceSupplement is { } s ? b + s : null;

    /// <summary>« Acheter », coché d'office et décochable : une trouvaille n'est jamais achetée d'office.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPurchased))]
    private bool wantsToBuy = true;

    /// <summary>Trouvé, « Acheter » coché et prix connu : l'objet est payé et rejoint la réserve.</summary>
    public bool IsPurchased => IsSuccess && WantsToBuy && EffectiveCost.HasValue;

    // --- Personnage spécial (livre p. 146, « Looking for special characters ») ---------------------------------------

    /// <summary>Personnage recherché, null si aucun. En choisir un autre efface le jet et le mode de paiement.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedCharacter))]
    [NotifyPropertyChangedFor(nameof(HasCharacterResult))]
    [NotifyPropertyChangedFor(nameof(IsCharacterFound))]
    [NotifyPropertyChangedFor(nameof(CharacterResultDisplay))]
    [NotifyPropertyChangedFor(nameof(HasHireCost))]
    [NotifyPropertyChangedFor(nameof(HireCostDisplay))]
    [NotifyPropertyChangedFor(nameof(HasAlternativePaymentOption))]
    [NotifyPropertyChangedFor(nameof(AlternativePaymentItemLabel))]
    [NotifyPropertyChangedFor(nameof(IsPayingWithAlternativeItem))]
    [NotifyPropertyChangedFor(nameof(HasWyrdstoneCost))]
    [NotifyPropertyChangedFor(nameof(EffectiveWyrdstoneCostForShards))]
    [NotifyPropertyChangedFor(nameof(HasEngagementCost))]
    [NotifyPropertyChangedFor(nameof(EngagementCostDisplay))]
    [NotifyPropertyChangedFor(nameof(SelectedCharacterDisplayName))]
    private DramatisPersona? selectedCharacter;

    partial void OnSelectedCharacterChanged(DramatisPersona? value)
    {
        CharacterRoll = string.Empty;
        CharacterRollError = null;
        WantsToPayWithAlternativeItem = false;
    }

    public bool HasSelectedCharacter => SelectedCharacter is not null;

    /// <summary>« Marquand Volker &amp; Ulli Leitpold » pour un duo ; null sinon (la puce lit alors le nom).</summary>
    public string? SelectedCharacterDisplayName => SelectedCharacter?.PairedWithDramatisPersona is { } partner
        ? $"{SelectedCharacter.Name} & {partner.Name}"
        : null;

    /// <summary>1D6 saisi, comparé à la seule Initiative : aucun bonus de recherche.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CharacterTotalRoll))]
    [NotifyPropertyChangedFor(nameof(HasCharacterResult))]
    [NotifyPropertyChangedFor(nameof(IsCharacterFound))]
    [NotifyPropertyChangedFor(nameof(CharacterResultDisplay))]
    private string characterRoll = string.Empty;

    [ObservableProperty]
    private string? characterRollError;

    partial void OnCharacterRollChanged(string value) { if (!string.IsNullOrWhiteSpace(value)) CharacterRollError = null; }

    /// <summary>L'Initiative à l'ouverture : une progression ou une Blessure de cette Fin de partie, écrite avant les
    /// recherches, ne change pas leur résultat.</summary>
    public int CharacterInitiative { get; }

    public string CharacterInitiativeDisplay => string.Format(_loc["EndOfGameRareItemCharacterInitiativeFormat"], CharacterInitiative);

    public int? CharacterTotalRoll => int.TryParse(CharacterRoll, out var r) ? r : null;

    public bool HasCharacterResult => HasSelectedCharacter && CharacterTotalRoll is not null;

    /// <summary>« If any of the searchers rolls under his Initiative he has located the special character » : strictement
    /// sous l'Initiative. L'écart de Valeur exigé par certains (Bertha) se juge au début de la partie suivante.</summary>
    public bool IsCharacterFound => Hero.CanSearchRareItems && HasCharacterResult && CharacterTotalRoll < CharacterInitiative;

    public string CharacterResultDisplay => !HasCharacterResult
        ? string.Empty
        : string.Format(_loc[IsCharacterFound ? "EndOfGameRareItemSuccessFormat" : "EndOfGameRareItemFailureFormat"], CharacterTotalRoll);

    [RelayCommand]
    private void AutoRollCharacter() => CharacterRoll = Random.Shared.Next(1, 7).ToString();

    /// <summary>« Recruter », coché d'office et décochable.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRecruited))]
    private bool wantsToRecruit = true;

    public bool IsRecruited => IsCharacterFound && WantsToRecruit;

    /// <summary>La recherche a abouti, dans son mode : elle a une carte à l'étape Achat.</summary>
    public bool IsFound => IsSearchingForCharacter ? IsCharacterFound : IsSuccess;

    // --- Frais d'engagement ------------------------------------------------------------------------------------------

    /// <summary>Frais en or : un personnage seul, ou un duo pour un seul prix (« 30 Couronnes d'Or pour les deux »), dont
    /// l'autre moitié est recrutée sans frais de plus.</summary>
    public bool HasHireCost => SelectedCharacter is { HireCost: not null } and { FeeKind: DramatisPersonaHireFeeKind.Gold or DramatisPersonaHireFeeKind.Pair };

    /// <summary>« Gratuit » quand le personnage est payé en objet.</summary>
    public string HireCostDisplay => !HasHireCost
        ? string.Empty
        : IsPayingWithAlternativeItem
            ? _loc["EndOfGameCharacterHireCostFree"]
            : string.Format(_loc["EndOfGameRareItemFixedCostFormat"], SelectedCharacter!.HireCost!.Value);

    /// <summary>Nicodemus : « he has no interest in gold... must be paid a wyrdstone shard when he joins the warband ».</summary>
    public bool HasWyrdstoneCost => SelectedCharacter?.FeeKind == DramatisPersonaHireFeeKind.Wyrdstone;

    public int EffectiveWyrdstoneCostForShards => HasWyrdstoneCost ? 1 : 0;

    public bool HasEngagementCost => HasHireCost || HasWyrdstoneCost;

    public string EngagementCostDisplay => HasWyrdstoneCost ? _loc["EndOfGameCharacterWyrdstoneCostValue"] : HireCostDisplay;

    /// <summary>Le personnage accepte un objet à la place de l'or (Johann, l'Ombre cramoisie), et la bande en a un qui n'est
    /// pas promis à un autre.</summary>
    public bool HasAlternativePaymentOption => AcceptsAlternativePayment && _isPaymentItemLeft(this);

    public bool AcceptsAlternativePayment => HasHireCost && SelectedCharacter!.AlternativePaymentItemId is not null;

    public string AlternativePaymentItemLabel => HasAlternativePaymentOption
        ? string.Format(_loc["EndOfGameCharacterAlternativePaymentFormat"], SelectedCharacter!.AlternativePaymentItem!.Name)
        : string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPayingWithAlternativeItem))]
    [NotifyPropertyChangedFor(nameof(HireCostDisplay))]
    [NotifyPropertyChangedFor(nameof(EngagementCostDisplay))]
    private bool wantsToPayWithAlternativeItem;

    public bool IsPayingWithAlternativeItem => HasAlternativePaymentOption && WantsToPayWithAlternativeItem;

    /// <summary>Une autre carte a pu prendre l'objet, ou le rendre.</summary>
    public void NotifyPaymentChanged()
    {
        OnPropertyChanged(nameof(HasAlternativePaymentOption));
        OnPropertyChanged(nameof(AlternativePaymentItemLabel));
        OnPropertyChanged(nameof(IsPayingWithAlternativeItem));
        OnPropertyChanged(nameof(HireCostDisplay));
        OnPropertyChanged(nameof(EngagementCostDisplay));
    }
}

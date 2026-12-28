using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Objets rares (livre, étape 6, p. 145) et personnages spéciaux (étape 7, p. 146) : une recherche facultative par
/// Héros resté debout, puis une carte d'achat par recherche réussie. Ni Homme de main ni Dramatis Persona ne
/// cherche.</summary>
public sealed partial class TradingStepsViewModel
{
    /// <summary>Une recherche par Héros engagé, puis par Héros promu. Celle d'un Héros mis hors de combat reste ici,
    /// masquée par la vue : il peut encore redevenir actif en revenant en arrière.</summary>
    public ObservableCollection<RareItemSearchEntry> RareItemSearchEntries { get; } = new();

    /// <summary>L'étape existe : « Warriors taken out of action during the last battle may not look for rare items ».</summary>
    public bool HasEligibleHeroesForRareItems => _rows.Any(r => CanSearch(r) && r.CanSearchRareItems) || _roster.HasPromotedHeroes;

    private static bool CanSearch(WarriorOutcomeRow row) => row.Warrior.IsHero && !row.Warrior.IsDramatisPersona;

    private void LoadRareItemSearches()
    {
        foreach (var hero in _rows.Where(CanSearch)) AddSearch(hero);
    }

    /// <summary>Un Héros promu fait sa recherche, comme les autres.</summary>
    public void AddSearch(WarriorOutcomeRow hero)
    {
        var search = new RareItemSearchEntry(hero, Loc, IsPaymentItemLeft);
        search.PropertyChanged += OnSearchChanged;
        RareItemSearchEntries.Add(search);
    }

    /// <summary>Promotion annulée ou refaite : la recherche de ce Héros disparaît avec lui.</summary>
    public void RemoveSearch(WarriorOutcomeRow hero)
    {
        if (RareItemSearchEntries.FirstOrDefault(s => s.Hero == hero) is not { } search) return;
        search.PropertyChanged -= OnSearchChanged;
        RareItemSearchEntries.Remove(search);
        if (!search.IsFound) return;
        OnPropertyChanged(nameof(RareItemsWithResults));
        PurchasesChanged();
    }

    private void OnSearchChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(RareItemSearchEntry.IsSearchingForCharacter):
                OnPropertyChanged(nameof(RareItemsWithResults));
                break;
            case nameof(RareItemSearchEntry.IsSuccess) or nameof(RareItemSearchEntry.IsCharacterFound):
                OnPropertyChanged(nameof(RareItemsWithResults));
                PurchasesChanged();
                break;
            case nameof(RareItemSearchEntry.WantsToBuy) or nameof(RareItemSearchEntry.PriceRoll) or nameof(RareItemSearchEntry.WantsToRecruit)
                or nameof(RareItemSearchEntry.WantsToPayWithAlternativeItem):
                PurchasesChanged();
                break;
        }
    }

    /// <summary>Un achat ou un engagement a changé : le solde de tout l'assistant, puis les pierres.</summary>
    private void PurchasesChanged()
    {
        Session.NotifyDecisionsChanged();
        OnPropertyChanged(nameof(RareItemPurchaseTotalCost));
        OnPropertyChanged(nameof(HasWyrdstoneCostEntries));
        OnPropertyChanged(nameof(RareItemPurchaseTotalWyrdstoneCost));
        OnPropertyChanged(nameof(RareItemPurchaseRemainingWyrdstoneShards));
        OnPropertyChanged(nameof(RareItemPurchaseRemainingWyrdstoneShardsDisplay));
        OnPropertyChanged(nameof(IsRareItemPurchaseWyrdstoneBlocked));
    }

    // --- Recherche (StepKind.RareItems) ------------------------------------------------------------------------------

    /// <summary>Étape Objets rares ouverte : les bonus de recherche de chaque Héros sont relus.</summary>
    public void PrepareRareItemsStep()
    {
        foreach (var entry in RareItemSearchEntries)
            entry.SetBonusEffects(RuleEffectResolver.For(EffectMoment.RareItemSearch, _roster.SubjectFor(entry.Hero))
                .Where(e => e.Effect.Kind == EffectKind.Modifier));
    }

    /// <summary>Un seul objet à chercher, parmi les listes d'équipement de tous les types de guerriers de la bande : il
    /// rejoint la réserve, pas forcément le Héros qui cherche.</summary>
    [RelayCommand]
    private async Task SelectRareItem(RareItemSearchEntry entry)
    {
        var listItemIds = new HashSet<int>();
        foreach (var listId in _catalog.EquipmentListIdsByArchetypeId.Values.OfType<int>().Distinct())
            listItemIds.UnionWith(await _catalog.GetListItemIdsAsync(listId));

        var picked = await Dialogs.PickRareEquipmentAsync(_catalog.WarbandArchetypeId, listItemIds, RemainingTreasury);
        if (picked is not { } result) return;

        // L'objet d'abord : le changer efface le matériau.
        entry.SelectedItem = result.Item;
        entry.SelectedMaterial = result.MaterialRule;
    }

    [RelayCommand]
    private Task ShowRareItemDetail(RareItemSearchEntry entry) =>
        entry.SelectedItem is { } item ? Dialogs.ShowEquipmentDetailAsync(item, entry.SelectedMaterial) : Task.CompletedTask;

    [RelayCommand]
    private void ClearRareItem(RareItemSearchEntry entry) => entry.SelectedItem = null;

    [RelayCommand]
    private void AutoRollRareItem(RareItemSearchEntry entry) => entry.Roll = (Random.Shared.Next(1, 7) + Random.Shared.Next(1, 7)).ToString();

    /// <summary>Un personnage que la bande peut engager, sans ceux qui viennent de la quitter (Aenur, Ulli et Marquand : pas
    /// avant une bataille sans eux).</summary>
    [RelayCommand]
    private async Task SelectCharacter(RareItemSearchEntry entry)
    {
        if (await Dialogs.PickDramatisPersonaAsync(_catalog.WarbandArchetypeId, _catalog.CooldownPersonaIds) is { } picked)
            entry.SelectedCharacter = picked;
    }

    [RelayCommand]
    private Task ShowCharacterDetail(DramatisPersona character) =>
        Dialogs.ShowDramatisPersonaDetailAsync(character, asPair: character.PairedWithDramatisPersona is not null);

    [RelayCommand]
    private void ClearCharacter(RareItemSearchEntry entry) => entry.SelectedCharacter = null;

    /// <summary>Un jet par recherche commencée ; un Héros qui ne cherche rien ne bloque pas.</summary>
    private bool ValidateRareItemsStep()
    {
        var valid = true;
        foreach (var entry in RareItemSearchEntries.Where(e => e.Hero.CanSearchRareItems))
        {
            if (entry.IsSearchingForCharacter && entry.HasSelectedCharacter)
                valid &= Require(entry.CharacterTotalRoll is null, () => entry.CharacterRollError = Loc["EndOfGameRollRequired"]);
            else if (!entry.IsSearchingForCharacter && entry.HasRarity)
                valid &= Require(entry.TotalRoll is null, () => entry.RollError = Loc["EndOfGameRollRequired"]);
        }
        return valid;
    }

    // --- Achat (StepKind.RareItemPurchase) ---------------------------------------------------------------------------

    /// <summary>Recherches réussies, objets et personnages : les cartes de l'étape Achat.</summary>
    public List<RareItemSearchEntry> RareItemsWithResults => RareItemSearchEntries.Where(e => e.IsFound).ToList();

    [RelayCommand]
    private void AutoRollRarePrice(RareItemSearchEntry entry) => entry.PriceRoll = entry.PriceDice?.Roll(Random.Shared).ToString() ?? string.Empty;

    /// <summary>Or des objets cochés « Acheter » et des personnages recrutés. Un prix variable pas encore jeté ne compte
    /// pas : l'étape est bloquée jusqu'au jet.</summary>
    public int RareItemPurchaseTotalCost
    {
        get
        {
            var paidWithItem = AlternativePaymentLines();
            return RareItemsWithResults.Where(e => e.WantsToBuy).Sum(e => e.EffectiveCost ?? 0)
                + RareItemsWithResults.Where(e => e is { IsRecruited: true, HasHireCost: true } && !paidWithItem.ContainsKey(e))
                    .Sum(e => e.SelectedCharacter!.HireCost!.Value);
        }
    }

    /// <summary>Le solde de tout l'assistant, pas celui de cette seule étape.</summary>
    public int RemainingTreasury => Session.Draft(DraftStage.Final).Treasury;

    public string RemainingTreasuryDisplay => string.Format(Loc["EndOfGameRareItemTreasuryFormat"], RemainingTreasury);

    /// <summary>Solde négatif : Suivant est bloqué, au joueur de décocher un achat.</summary>
    public bool IsTreasuryBlocked => RemainingTreasury < 0;

    /// <summary>Un personnage payé en pierre magique est trouvé : la vue affiche le stock restant.</summary>
    public bool HasWyrdstoneCostEntries => RareItemsWithResults.Any(e => e.HasWyrdstoneCost);

    public int RareItemPurchaseTotalWyrdstoneCost => RareItemsWithResults.Where(e => e.IsRecruited).Sum(e => e.EffectiveWyrdstoneCostForShards);

    /// <summary>Pierres après l'Exploration et leur vente, moins celles que cette étape dépense (elles ne quittent le
    /// brouillon qu'au stade suivant).</summary>
    public int RareItemPurchaseRemainingWyrdstoneShards => Session.Draft(DraftStage.AfterExploration).Wyrdstone - RareItemPurchaseTotalWyrdstoneCost;

    public string RareItemPurchaseRemainingWyrdstoneShardsDisplay =>
        string.Format(Loc["EndOfGameWyrdstoneShardsRemainingFormat"], RareItemPurchaseRemainingWyrdstoneShards);

    public bool IsRareItemPurchaseWyrdstoneBlocked => RareItemPurchaseRemainingWyrdstoneShards < 0;

    private bool ValidateRareItemPurchaseStep()
    {
        var valid = true;
        foreach (var entry in RareItemsWithResults.Where(e => e.WantsToBuy && e.HasVariablePrice))
            valid &= Require(entry.PriceSupplement is null, () => entry.PriceRollError = Loc["EndOfGameRollRequired"]);
        return valid && !IsTreasuryBlocked && !IsRareItemPurchaseWyrdstoneBlocked;
    }

    /// <summary>Ce personnage est recruté dans cette Fin de partie.</summary>
    public bool IsPersonaRecruited(int personaId) => RareItemSearchEntries.Any(e => e.IsRecruited && e.SelectedCharacter?.Id == personaId);

    // --- Brouillon ---------------------------------------------------------------------------------------------------

    private void ContributePersonaPayments(WarbandDraft draft)
    {
        foreach (var line in AlternativePaymentLines().Values)
            draft.Reserve.RemoveSource(line.SourceId!.Value);
        draft.Wyrdstone -= RareItemPurchaseTotalWyrdstoneCost;
    }

    /// <summary>Personnages engagés, comme l'écrit PostBattleTradingService : chacun avec son équipement de départ, suivi de
    /// son partenaire de duo.</summary>
    private void ContributeRecruitedPersonae(WarbandDraft draft)
    {
        var personae = RareItemSearchEntries.Where(e => e.IsRecruited).Select(e => e.SelectedCharacter!)
            .SelectMany(p => p.PairedWithDramatisPersona is { } partner ? new[] { p, partner } : [p]);
        draft.Warriors.AddRange(personae.Select((persona, index) => WarriorDraft.From(persona.ToWarrior(persona.Name)) with
        {
            WarriorId = CreatedWarriorDraftIds.DramatisPersona(index),
            SkillIds = persona.Skills.Select(s => s.Id).ToList(),
            Equipment = persona.StartingEquipmentIds.Where(id => _catalog.Equipment.Any(e => e.Id == id))
                .GroupBy(id => id).Select(g => (g.Key, (int?)null, g.Count())).ToList(),
        }));
    }

    private void ContributeReserveItems(WarbandDraft draft)
    {
        foreach (var entry in RareItemSearchEntries.Where(e => e.IsPurchased))
            draft.Reserve.Add(entry.SelectedItem!, entry.SelectedMaterial, 1, ReserveLineOrigin.RarePurchase);
    }

    /// <summary>Ligne de la réserve d'avant la partie cédée par chaque personnage payé en objet : une pile entière, la
    /// première de l'objet qui n'est pas déjà cédée à un autre.</summary>
    private Dictionary<RareItemSearchEntry, ReserveLine> AlternativePaymentLines()
    {
        var result = new Dictionary<RareItemSearchEntry, ReserveLine>();
        foreach (var entry in RareItemSearchEntries.Where(e => e is { IsRecruited: true, AcceptsAlternativePayment: true, WantsToPayWithAlternativeItem: true }))
            if (PaymentLineLeftFor(entry, result) is { } line)
                result[entry] = line;
        return result;
    }

    private ReserveLine? PaymentLineLeftFor(RareItemSearchEntry entry, Dictionary<RareItemSearchEntry, ReserveLine> promised) =>
        Session.Opening.Reserve.FirstOrDefault(l => l.Item.Id == entry.SelectedCharacter!.AlternativePaymentItemId && !promised.ContainsValue(l));

    private bool IsPaymentItemLeft(RareItemSearchEntry entry)
    {
        var promised = AlternativePaymentLines();
        return promised.ContainsKey(entry) || PaymentLineLeftFor(entry, promised) is not null;
    }
}

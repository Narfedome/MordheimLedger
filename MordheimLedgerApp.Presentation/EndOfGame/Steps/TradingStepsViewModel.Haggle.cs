using System.Collections.ObjectModel;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Marchandage (livre p. 122) : une réduction par Héros qui l'a, une fois par après-bataille, sur n'importe quel
/// achat - objet rare trouvé, achat pour la réserve, équipement d'une recrue. La placer ailleurs la déplace. Une réduction
/// dont l'achat a disparu est ignorée, pas effacée : elle revient avec lui.</summary>
public sealed partial class TradingStepsViewModel : IHaggleHost
{
    private readonly OncePerPostBattleLedger _haggleLedger = new();
    private readonly List<HaggleUsage> _haggleUsages = [];
    private readonly List<HaggleRow> _haggleRows = [];

    /// <summary>Identifiant de chaque achat visé, attribué une fois : il ne change pas quand un autre achat apparaît ou
    /// disparaît.</summary>
    private readonly Dictionary<object, string> _spotIds = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, object> _purchases = new();

    /// <summary>Jet de chaque réduction, gardé même si son Héros disparaît le temps d'un retour en arrière.</summary>
    private readonly Dictionary<string, string> _haggleRolls = new();

    /// <summary>État des guerriers et recherches pour lesquels les lignes ont été construites.</summary>
    private (string Warriors, List<RareItemSearchEntry> Searches)? _haggleRowsBuiltFor;

    /// <summary>Lignes de l'étape Achat/Vente ; celles d'un objet rare sont sur sa carte (RareItemSearchEntry.HaggleRows).</summary>
    public ObservableCollection<HaggleRow> ReserveHaggleRows { get; } = new();

    /// <summary>Lignes des étapes de recrutement.</summary>
    public ObservableCollection<HaggleRow> RecruitHaggleRows { get; } = new();

    /// <summary>Sans achat à réduire, les lignes n'auraient aucun bouton : elles ne sont pas affichées.</summary>
    public bool HasReserveHaggleRows => ReserveHaggleRows.Count > 0 && SpotsFor(_roster.ReservePurchases).Count > 0;
    public bool HasRecruitHaggleRows => RecruitHaggleRows.Count > 0 && SpotsFor(_roster.RecruitPurchases).Count > 0;

    /// <summary>Étape d'achat ouverte : construit les lignes. Elles ne sont reconstruites que si l'état des guerriers ou les
    /// recherches ont changé entre-temps ; chaque réduction garde alors son jet et son achat.</summary>
    public void PrepareHaggle()
    {
        var warriors = WarriorOutcomeRow.StateSignature(_rows);
        if (_haggleRowsBuiltFor is { } built && built.Warriors == warriors && built.Searches.SequenceEqual(RareItemSearchEntries)) return;
        _haggleRowsBuiltFor = (warriors, RareItemSearchEntries.ToList());

        _haggleUsages.Clear();
        _haggleRows.Clear();
        ReserveHaggleRows.Clear();
        RecruitHaggleRows.Clear();
        foreach (var entry in RareItemSearchEntries) entry.HaggleRows.Clear();

        var heroes = _rows.Where(r => r.Warrior.IsHero && !r.IsDead && !r.IsFullyDismissed).Select(_roster.SubjectFor);
        foreach (var effect in RuleEffectResolver.For(EffectMoment.Purchase, heroes).Where(e => e.Effect.Kind == EffectKind.Discount))
        {
            var usage = new HaggleUsage(effect) { Roll = _haggleRolls.GetValueOrDefault(effect.Key, string.Empty) };
            usage.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(HaggleUsage.Roll)) return;
                _haggleRolls[effect.Key] = usage.Roll;
                Session.NotifyDecisionsChanged();
            };
            _haggleUsages.Add(usage);

            foreach (var entry in RareItemSearchEntries)
                AddHaggleRow(entry.HaggleRows, usage, () => SpotsFor([entry]));
            AddHaggleRow(ReserveHaggleRows, usage, () => SpotsFor(_roster.ReservePurchases));
            AddHaggleRow(RecruitHaggleRows, usage, () => SpotsFor(_roster.RecruitPurchases));
        }

        foreach (var entry in RareItemSearchEntries) entry.NotifyHaggleRowsChanged();
        Session.NotifyDecisionsChanged();
    }

    /// <summary>Un achat qui porte déjà la réduction d'un autre Héros n'est pas proposé ; celle d'un Héros mort ne compte
    /// pas.</summary>
    private void AddHaggleRow(ObservableCollection<HaggleRow> into, HaggleUsage usage, Func<IReadOnlyList<PurchaseSpot>> spots)
    {
        var row = new HaggleRow(usage, this,
            () => spots().Where(spot => !_haggleUsages.Any(other => other != usage && _haggleLedger.UsedAt(other.Effect.Key) == spot.Id)).ToList(), Loc);
        into.Add(row);
        _haggleRows.Add(row);
    }

    private void RefreshHaggleRows()
    {
        foreach (var row in _haggleRows) row.Refresh();
        OnPropertyChanged(nameof(HasReserveHaggleRows));
        OnPropertyChanged(nameof(HasRecruitHaggleRows));
    }

    private IReadOnlyList<PurchaseSpot> SpotsFor(IEnumerable<object> purchases) =>
        purchases.Select(SpotOf).OfType<PurchaseSpot>().ToList();

    /// <summary>L'achat tel qu'il est maintenant ; null s'il n'en est plus un (objet rare décoché, achat retiré, équipement de
    /// recrue servi par la réserve).</summary>
    private PurchaseSpot? SpotOf(object purchase) => purchase switch
    {
        RareItemSearchEntry { IsPurchased: true } entry when RareItemSearchEntries.Contains(entry) =>
            new PurchaseSpot(SpotIdOf(entry), Loc["HaggleStepRareItems"], entry.SelectedItemDisplayName!, entry.EffectiveCost!.Value),
        EquipmentPick pick when _roster.ReservePurchases.Contains(pick) =>
            pick.Cost > 0 ? new PurchaseSpot(SpotIdOf(pick), Loc["HaggleStepTrading"], pick.Name, pick.Cost) : null,
        EquipmentPick pick when _roster.RecruitPurchases.Contains(pick) && _roster.RecruitPurchaseCost(pick) is > 0 and var cost =>
            new PurchaseSpot(SpotIdOf(pick), Loc["HaggleStepRecruitment"], pick.Name, cost),
        _ => null,
    };

    private string SpotIdOf(object purchase)
    {
        if (_spotIds.TryGetValue(purchase, out var id)) return id;
        id = $"purchase:{_spotIds.Count + 1}";
        _spotIds[purchase] = id;
        _purchases[id] = purchase;
        return id;
    }

    public PurchaseSpot? SpotWhereUsed(HaggleUsage usage) =>
        _haggleLedger.UsedAt(usage.Effect.Key) is { } id ? SpotOf(_purchases[id]) : null;

    /// <summary>Place la réduction sur un de ces achats, au choix du joueur s'il y en a plusieurs.</summary>
    public async Task UseAsync(HaggleUsage usage, IReadOnlyList<PurchaseSpot> candidates)
    {
        if (candidates.Count == 0) return;
        var spot = candidates[0];
        if (candidates.Count > 1)
        {
            var index = await Dialogs.ShowActionSheetAsync(Loc["HagglePickPurchaseTitle"],
                candidates.Select(c => string.Format(Loc["HagglePurchaseOption"], c.ItemName, c.Price)).ToList());
            if (index < 0 || index >= candidates.Count) return;
            spot = candidates[index];
        }
        // Celle d'un Héros mort y est encore, pour le cas où il reviendrait : l'achat garde la dernière placée.
        _haggleLedger.ReleaseLocation(spot.Id);
        _haggleLedger.Use(usage.Effect.Key, spot.Id);
        Session.NotifyDecisionsChanged();
    }

    public void Release(HaggleUsage usage)
    {
        if (_haggleLedger.UsedAt(usage.Effect.Key) is { } id) _haggleLedger.Release(usage.Effect.Key, id);
        Session.NotifyDecisionsChanged();
    }

    public void RollDiscount(HaggleUsage usage)
    {
        try
        {
            usage.Roll = DiceFormula.Roll(usage.Formula).ToString();
        }
        catch (FormatException)
        {
            // Formule illisible, saisie dans le Codex : le joueur tape le résultat lui-même.
        }
    }

    private IEnumerable<(PurchaseSpot Spot, int Saved)> PlacedDiscounts()
    {
        foreach (var usage in _haggleUsages)
            if (SpotWhereUsed(usage) is { } spot)
                yield return (spot, spot.Price - usage.DiscountedPrice(spot.Price));
    }

    /// <summary>Total des économies, ajouté au solde final : les étapes d'achat retranchent toujours le plein tarif.</summary>
    private int HaggleSavings => PlacedDiscounts().Sum(d => d.Saved);

    /// <summary>Économies à écrire, à figer avant la première étape d'enregistrement (SaveContext.HaggleSavings).</summary>
    public IReadOnlyList<HaggleSaving> CurrentHaggleSavings() =>
        PlacedDiscounts().Where(d => d.Saved > 0).Select(d => new HaggleSaving(d.Spot.ItemName, d.Saved)).ToList();

    /// <summary>Économie sur cet objet rare ; 0 si aucune réduction n'y est placée.</summary>
    public int HaggleSavingsOn(RareItemSearchEntry entry) => SavingsOn([entry]);

    /// <summary>Économie sur les achats pour la réserve : le total de l'étape l'affiche net.</summary>
    public int ReserveHaggleSavings => SavingsOn(_roster.ReservePurchases);

    private int SavingsOn(IEnumerable<object> purchases)
    {
        var ids = SpotsFor(purchases).Select(s => s.Id).ToHashSet();
        return PlacedDiscounts().Where(d => ids.Contains(d.Spot.Id)).Sum(d => d.Saved);
    }
}

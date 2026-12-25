using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Vente de pierre magique (StepKind.WyrdstoneSale, livre, étape 4) : une vente par Fin de partie, jamais
/// obligatoire (« should » du livre, retour utilisateur 2026-09-03), au barème de Core.Rules.WyrdstoneSaleTable. Le stock
/// vendable réunit celui d'avant la partie, les pierres du scénario et celles de l'Exploration (retour utilisateur
/// 2026-08-28 : la pierre tout juste trouvée est vendable dans la même séance).</summary>
public sealed partial class ExplorationStepsViewModel
{
    private int _chosenShardsToSell;

    /// <summary>Pierres vendues : le choix du joueur, limité au stock. Un choix fait avant de revenir en arrière et de
    /// trouver moins de pierres est ignoré sans être effacé : il revient si le stock revient.</summary>
    public int ShardsToSell => Math.Clamp(_chosenShardsToSell, 0, Math.Max(0, MaxShardsToSell));

    /// <summary>Quelque chose est vendu : ligne du récapitulatif.</summary>
    public bool HasWyrdstoneSale => ShardsToSell > 0;

    /// <summary>Stock d'avant la partie, pierres du scénario (brouillon AfterInjuries) et pierres de l'Exploration. L'étape
    /// n'existe que s'il y a quelque chose à vendre.</summary>
    public int MaxShardsToSell => Session.Draft(DraftStage.AfterInjuries).Wyrdstone + FoundWyrdstoneShards;

    /// <summary>Pierres gagnées pendant cette Fin de partie, scénario et Exploration.</summary>
    public int FoundThisGameWyrdstoneShards => MaxShardsToSell - Session.Opening.Wyrdstone;

    public bool HasFoundThisGameWyrdstone => FoundThisGameWyrdstoneShards > 0;

    public string FoundThisGameWyrdstoneDisplay => string.Format(Loc["EndOfGameWyrdstoneFoundThisGameFormat"], FoundThisGameWyrdstoneShards);

    public bool HasExistingWyrdstoneStock => Session.Opening.Wyrdstone > 0;

    public string ExistingWyrdstoneStockDisplay => string.Format(Loc["EndOfGameWyrdstoneExistingStockFormat"], Session.Opening.Wyrdstone);

    /// <summary>Effectif au moment de la vente, colonne du barème : les morts des Blessures et de la Fosse n'y sont plus, le
    /// meneur qui meurt ensuite en duel (« Une Poignée d'Or ») y est encore. Un promu est compté avec son
    /// groupe. Francs-Tireurs exclus (livre, « Recruiting Hired
    /// Swords » : ils n'affectent pas l'or de la vente).</summary>
    private int SaleWarriorCount =>
        _rows.Where(r => !r.Warrior.IsHiredSword && !r.IsDeadBeforeDuel).Sum(r => r.HeadCount - r.FigureDeathCount)
        - (_roster?.PromotedHeroRows.Count(r => r.IsDeadBeforeDuel) ?? 0);

    public int WyrdstoneSaleValue => WyrdstoneSaleTable.GetNetGold(ShardsToSell, SaleWarriorCount);

    public string WyrdstoneSaleValueDisplay => string.Format(Loc["EndOfGameWyrdstoneSaleValueFormat"], ShardsToSell, WyrdstoneSaleValue);

    /// <summary>Un effectif de chaque tranche du barème, pour en afficher les colonnes.</summary>
    private static readonly int[] RepresentativeWarriorCounts = [1, 4, 7, 10, 13, 16];

    /// <summary>Barème complet en repère sous l'aperçu du gain, la case de la vente mise en évidence.</summary>
    public List<WyrdstoneSaleTableRow> WyrdstoneSaleTableRows => Enumerable.Range(1, 8).Select(shards =>
    {
        var values = RepresentativeWarriorCounts.Select(w => WyrdstoneSaleTable.GetNetGold(shards, w)).ToList();
        var isSelectedRow = ShardsToSell > 0 && shards == Math.Min(ShardsToSell, 8);
        return new WyrdstoneSaleTableRow
        {
            ShardsLabel = shards == 8 ? "8+" : shards.ToString(),
            Bucket1 = values[0],
            Bucket2 = values[1],
            Bucket3 = values[2],
            Bucket4 = values[3],
            Bucket5 = values[4],
            Bucket6 = values[5],
            HighlightedBucketNumber = isSelectedRow ? WyrdstoneSaleTable.GetWarriorCountBucketIndex(SaleWarriorCount) : 0,
        };
    }).ToList();

    [RelayCommand]
    private void IncrementShardsToSell() => ChooseShardsToSell(Math.Min(MaxShardsToSell, ShardsToSell + 1));

    [RelayCommand]
    private void DecrementShardsToSell() => ChooseShardsToSell(Math.Max(0, ShardsToSell - 1));

    /// <summary>L'or de la vente dispute la trésorerie unique de l'assistant : le solde de la page se relit.</summary>
    private void ChooseShardsToSell(int shards)
    {
        if (shards == ShardsToSell) return;
        _chosenShardsToSell = shards;
        RefreshWyrdstoneSale();
        Session.NotifyDecisionsChanged();
    }

    /// <summary>Le stock ou l'effectif a changé (dés d'Exploration, scénario, morts) : la vue de la vente, mise en cache, et
    /// le récapitulatif se relisent. Appelée aussi par l'assistant, à chaque changement d'étape et de pierres du scénario.</summary>
    public void RefreshWyrdstoneSale()
    {
        OnPropertyChanged(nameof(FoundThisGameWyrdstoneShards));
        OnPropertyChanged(nameof(HasFoundThisGameWyrdstone));
        OnPropertyChanged(nameof(FoundThisGameWyrdstoneDisplay));
        OnPropertyChanged(nameof(MaxShardsToSell));
        OnPropertyChanged(nameof(ShardsToSell));
        OnPropertyChanged(nameof(HasWyrdstoneSale));
        OnPropertyChanged(nameof(WyrdstoneSaleValue));
        OnPropertyChanged(nameof(WyrdstoneSaleValueDisplay));
        OnPropertyChanged(nameof(WyrdstoneSaleTableRows));
    }
}

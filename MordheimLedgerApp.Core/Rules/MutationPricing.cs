using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Core.Rules;

/// <summary>Prix des mutations d'une figurine, toutes bandes confondues (Mutants et Possédés, Impurs de la
/// Kermesse...). Livre : la première est achetée au prix indiqué, la deuxième et les suivantes coûtent le double.</summary>
public static class MutationPricing
{
    /// <summary>Les mutations s'achètent toutes au recrutement, dans l'ordre que le joueur veut : la plus chère compte
    /// comme la première. Le total ne dépend donc pas de l'ordre des puces, ni d'un retrait suivi d'un ajout.</summary>
    public static int TotalCost(IEnumerable<Mutation> mutations)
    {
        var costs = mutations.Select(m => m.Cost).ToList();
        return costs.Count == 0 ? 0 : 2 * costs.Sum() - costs.Max();
    }

    /// <summary>Ce que coûtent les mutations ajoutées à une figurine qui en a déjà choisi d'autres.</summary>
    public static int AddedCost(IReadOnlyCollection<Mutation> owned, IEnumerable<Mutation> added) =>
        TotalCost(owned.Concat(added)) - TotalCost(owned);
}

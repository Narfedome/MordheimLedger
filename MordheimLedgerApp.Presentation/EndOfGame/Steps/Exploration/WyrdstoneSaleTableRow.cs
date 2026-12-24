namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;

/// <summary>Une ligne du barème affiché sous la vente de pierre magique (ExplorationStepsViewModel.WyrdstoneSaleTableRows) :
/// BucketN reprend les 6 tranches d'effectif de Core.Rules.WyrdstoneSaleTable (1-3/4-6/7-9/10-12/13-15/16+), dans l'ordre.
/// HighlightedBucketNumber (0 = aucune, sinon 1-6) désigne la seule case qui s'applique : les pierres vendues (cette ligne)
/// et l'effectif de la bande (cette colonne) - retour utilisateur 2026-08-28, « juste la case de valeur concernée ».</summary>
public sealed class WyrdstoneSaleTableRow
{
    public required string ShardsLabel { get; init; }
    public required int Bucket1 { get; init; }
    public required int Bucket2 { get; init; }
    public required int Bucket3 { get; init; }
    public required int Bucket4 { get; init; }
    public required int Bucket5 { get; init; }
    public required int Bucket6 { get; init; }
    public int HighlightedBucketNumber { get; init; }
}

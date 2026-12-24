using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

namespace MordheimLedgerApp.Presentation.EndOfGame.Save;

/// <summary>Ce que les étapes d'enregistrement partagent : la langue de l'Historique, ses phrases dans l'ordre où les
/// étapes les écrivent, et le brouillon final, figé avant la première étape (les écritures mutent des guerriers dont il
/// dépend).</summary>
public sealed class SaveContext
{
    public required string Language { get; init; }

    public required WarbandDraft FinalDraft { get; init; }

    /// <summary>Économies du Marchandage, figées comme le brouillon : les écritures modifient les achats dont elles
    /// dépendent.</summary>
    public IReadOnlyList<HaggleSaving> HaggleSavings { get; init; } = [];

    public List<string> Sentences { get; } = new();
}

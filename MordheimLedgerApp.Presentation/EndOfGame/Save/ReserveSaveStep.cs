using MordheimLedgerApp.Core.Services;

namespace MordheimLedgerApp.Presentation.EndOfGame.Save;

/// <summary>Seule écriture de la réserve de la Fin de partie : l'instantané d'ouverture comparé à la réserve du
/// brouillon final (ligne d'origine inchangée, réduite ou disparue ; ligne nouvelle créée), calcul fait par
/// <see cref="IPostBattleTradingService.ApplyReserveAsync"/>.</summary>
public static class ReserveSaveStep
{
    public static SaveStep Create(IPostBattleTradingService trading, WarbandSnapshot opening) =>
        new(SaveStepName.Reserve, context => trading.ApplyReserveAsync(opening.WarbandId,
            opening.Reserve.Select(ToStashLine).ToList(), context.FinalDraft.Reserve.Lines.Select(ToStashLine).ToList()));

    private static StashLine ToStashLine(ReserveLine line) =>
        new(line.SourceId, line.Item, line.MaterialRule, line.Quantity, line.FoundValueOverride);
}

using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Services;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Instantané d'ouverture de la Fin de partie : la bande telle qu'elle est en base, jamais muté. Point de départ
/// de chaque brouillon (<see cref="EndOfGameSession.Draft"/>).</summary>
public sealed record WarbandSnapshot(int WarbandId, int Treasury, int Wyrdstone, IReadOnlyList<ReserveLine> Reserve)
{
    /// <summary>Guerriers de la bande tels qu'en base, Actifs et autres.</summary>
    public IReadOnlyList<WarriorDraft> Warriors { get; init; } = [];

    /// <summary>Relit la bande en base. Une ligne PreExisting par ligne WarbandEquipment réelle, jamais fusionnées entre
    /// elles (chacune garde son SourceId réel), moins les objets à usage unique pris dans la réserve au début de partie :
    /// déjà consommés, ni vendables ni réallouables, et la réserve réécrite à Terminer ne les ressuscite pas.</summary>
    public static async Task<WarbandSnapshot> LoadAsync(IWarbandService warbands, int warbandId, string language)
    {
        var warband = await warbands.GetWarbandAsync(warbandId)
            ?? throw new InvalidOperationException($"Bande {warbandId} introuvable.");
        var inventory = await warbands.GetWarbandEquipmentAsync(warbandId, language);
        var gameItemUses = warband.GameInProgress ? await warbands.GetGameItemUsesAsync(warbandId) : new List<GameItemUse>();
        var reserve = SingleUseReserve.WithoutTaken(inventory, gameItemUses)
            .Select(w => new ReserveLine(w.Item, w.MaterialRule, w.Quantity, ReserveLineOrigin.PreExisting, w.Id, w.FoundValueOverride))
            .ToList();
        var warriors = await warbands.GetWarriorsAsync(warbandId, language);
        return new WarbandSnapshot(warband.Id, warband.Treasury, warband.WyrdstoneShards, reserve)
        {
            Warriors = warriors.Select(WarriorDraft.From).ToList(),
        };
    }
}

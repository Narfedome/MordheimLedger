using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Équipement des recrues servi par la réserve. <see cref="EquipmentPick.FromReserve"/> n'est qu'une intention, posée
/// au choix de l'objet : si la réserve ne le couvre plus (retour en arrière jusqu'à la Vente), la recrue n'y prend rien et
/// l'objet redevient un achat.</summary>
public static class RecruitPicks
{
    /// <summary>Retire de <paramref name="reserve"/> les choix qui en viennent, dans l'ordre, chacun pour toutes ses figurines ou
    /// pas du tout. Rend ceux réellement servis.</summary>
    public static HashSet<EquipmentPick> TakeFromReserve(ReserveCollection reserve, IEnumerable<(EquipmentPick Pick, int Models)> picks)
    {
        var served = new HashSet<EquipmentPick>();
        foreach (var (pick, models) in picks.Where(p => p.Pick.FromReserve))
        {
            if (reserve.TotalQuantity(pick.Item.Id, pick.MaterialRule?.Id) < models) continue;
            reserve.ConsumeUpTo(pick.Item.Id, pick.MaterialRule?.Id, models);
            served.Add(pick);
        }
        return served;
    }

    /// <summary>Prix d'un exemplaire : celui du choix, plein tarif si la réserve ne le sert plus.</summary>
    public static int Cost(EquipmentPick pick, IReadOnlySet<EquipmentPick> served) =>
        pick.FromReserve && !served.Contains(pick)
            ? EquipmentPricing.CalculateCost(pick.Item.Cost, pick.MaterialRule?.CostMultiplier, isFree: false)
            : pick.Cost;
}

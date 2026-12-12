namespace MordheimLedgerApp.Core.Rules;

/// <summary>Solde d'une solde ou d'un défraiement à l'étape Francs-Tireurs / Dramatis Personae : seule une solde payée en or
/// compte (une solde refusée ne coûte rien, un défraiement en pierre magique se paie dans une autre devise).</summary>
public readonly record struct UpkeepLine(int Cost, bool WillPay, bool IsWyrdstone = false);

/// <summary>Ce que la Fin de partie a décidé, étape par étape, et qui touche l'or de la bande.</summary>
public sealed record PostBattleTreasuryInput
{
    /// <summary>Trésorerie d'avant la partie plus les gains de celle-ci (Exploration, scénario, vente de pierre…).</summary>
    public int TreasuryWithGains { get; init; }
    public int EquippedHenchmenCost { get; init; }
    public int RareItemsCost { get; init; }
    public int NewHiredSwordHireCost { get; init; }
    public IReadOnlyList<UpkeepLine> HiredSwordUpkeep { get; init; } = [];
    public IReadOnlyList<UpkeepLine> DramatisPersonaUpkeep { get; init; } = [];
    public int HeroRecruitsCost { get; init; }
    public int HeroEquipmentCost { get; init; }
    public int HenchmanRecruitmentCost { get; init; }
    public int ReservePurchasesCost { get; init; }
    public int SalesIncome { get; init; }

    /// <summary>Réduction obtenue par Marchandage, rendue à la bande.</summary>
    public int HaggleSavings { get; init; }

    /// <summary>Or réellement versé pour « Une Poignée d'Or » (une dette réglée par saisie ou duel ne coûte pas d'or).</summary>
    public int FistfulOfCrownsPaid { get; init; }
}

/// <summary>Un seul solde d'or pour toute la Fin de partie (retour utilisateur du 2026-09-03) : l'ordre des étapes ne compte
/// pas, seulement ce qui a été décidé. Sorti du wizard (plan Clean Code, lot 6) pour être testé.</summary>
public static class PostBattleTreasury
{
    /// <summary>Solde avant « Une Poignée d'Or » : c'est lui qui décide ce que ces paiements peuvent régler en or.</summary>
    public static int BeforeFistfulOfCrowns(PostBattleTreasuryInput input) =>
        input.TreasuryWithGains
        - input.EquippedHenchmenCost
        - input.RareItemsCost
        - input.NewHiredSwordHireCost
        - PaidInGold(input.HiredSwordUpkeep)
        - PaidInGold(input.DramatisPersonaUpkeep)
        - input.HeroRecruitsCost
        - input.HeroEquipmentCost
        - input.HenchmanRecruitmentCost
        - input.ReservePurchasesCost
        + input.SalesIncome
        + input.HaggleSavings;

    /// <summary>Solde final projeté ; négatif = une étape dépense plus que la bande n'a (Suivant bloqué).</summary>
    public static int Remaining(PostBattleTreasuryInput input) => BeforeFistfulOfCrowns(input) - input.FistfulOfCrownsPaid;

    public static bool IsBlocked(PostBattleTreasuryInput input) => Remaining(input) < 0;

    private static int PaidInGold(IEnumerable<UpkeepLine> lines) => lines.Where(l => l.WillPay && !l.IsWyrdstone).Sum(l => l.Cost);
}

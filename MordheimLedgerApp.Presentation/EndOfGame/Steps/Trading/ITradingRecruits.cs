using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

/// <summary>Ce que le groupe Commerce lit du groupe Recrutement, pour Réallouer et le Marchandage.</summary>
public interface ITradingRecruits
{
    /// <summary>Héros recrutés pendant cette Fin de partie, dans l'ordre affiché.</summary>
    IReadOnlyList<WarriorNameSlot> RecruitedHeroes { get; }

    /// <summary>Équipement choisi pour les recrues, Héros puis groupes d'Hommes de main.</summary>
    IEnumerable<EquipmentPick> RecruitPurchases { get; }

    /// <summary>Prix actuel d'un de ces équipements, pour une figurine : 0 s'il est servi par la réserve.</summary>
    int RecruitPurchaseCost(EquipmentPick pick);
}

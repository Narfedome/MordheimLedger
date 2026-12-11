using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;

/// <summary>Catalogue lu par les Mercenaires, dans la langue de l'ouverture : chargé par la page avec le reste de la Fin
/// de partie.</summary>
/// <param name="HiredSwords">Tous les Francs-Tireurs, sans filtre (solde d'un Franc-Tireur engagé dont la restriction a
/// changé depuis).</param>
/// <param name="DramatisPersonae">Tous les Dramatis Personae, sans filtre.</param>
/// <param name="FistfulOfCrownsRuleId">Règle « Une Poignée d'Or », null si elle n'existe pas.</param>
/// <param name="DramatisPersonaStartingEquipment">Équipement de départ de chaque Dramatis Persona, pour le duel.</param>
/// <param name="Equipment">Équipement, pour l'équipement de départ d'un Franc-Tireur engagé.</param>
public sealed record MercenaryCatalog(
    IReadOnlyList<HiredSword> HiredSwords,
    IReadOnlyList<DramatisPersona> DramatisPersonae,
    int? FistfulOfCrownsRuleId,
    IReadOnlyDictionary<int, List<EquipmentQuantityChip>> DramatisPersonaStartingEquipment,
    IReadOnlyList<EquipmentItem> Equipment)
{
    public static MercenaryCatalog Empty { get; } = new([], [], null, new Dictionary<int, List<EquipmentQuantityChip>>(), []);
}

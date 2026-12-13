using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;

/// <summary>Ce que lit le groupe Résultat, dans la langue de l'ouverture : chargé par la page avec le reste de la Fin de
/// partie.</summary>
/// <param name="Equipment">Équipement, pour les objets à usage unique.</param>
/// <param name="SpecialRules">Règles spéciales : matériaux des récompenses de scénario, règles gagnées des tables de
/// conséquences.</param>
/// <param name="GameItemUses">Objets pris au début de partie (vide si la partie n'a pas été lancée).</param>
public sealed record ResultCatalog(
    IReadOnlyList<EquipmentItem> Equipment,
    IReadOnlyList<SpecialRule> SpecialRules,
    IReadOnlyList<GameItemUse> GameItemUses)
{
    public static ResultCatalog Empty { get; } = new([], [], []);
}

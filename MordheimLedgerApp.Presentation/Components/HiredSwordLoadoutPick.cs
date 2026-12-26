using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Presentation.Components;

/// <summary>Équipement de départ retenu à l'engagement d'un Franc-Tireur : le lot choisi (ChoiceIndex, null s'il n'a pas de
/// lots) et l'équipement complet qui en résulte (fixe + lot) en puces « x2 » - voir Core.Rules.HiredSwordLoadouts et
/// IEndOfGameDialogs.ChooseHiredSwordLoadoutAsync et BaseViewModel.ChooseHiredSwordLoadoutAsync.</summary>
public sealed record HiredSwordLoadoutPick(int? ChoiceIndex, List<EquipmentQuantityChip> Equipment)
{
    /// <summary>Vrai s'il y avait un lot à choisir : la ligne d'équipement et son bouton « Changer » ne s'affichent que là.</summary>
    public bool HasChoice => ChoiceIndex is not null;

    public static HiredSwordLoadoutPick For(HiredSword hiredSword, int? choiceIndex, IReadOnlyCollection<EquipmentItem> catalogue)
    {
        var equipment = HiredSwordLoadouts.StartingEquipment(hiredSword, choiceIndex, catalogue);
        return new HiredSwordLoadoutPick(HiredSwordLoadouts.EffectiveChoiceIndex(hiredSword, choiceIndex),
            EquipmentQuantityChip.GroupFrom(equipment.Select(e => e.Id), equipment));
    }

    /// <summary>Libellé d'une liste d'ids (« Gourdin x2 », « Épée, Hache ») ; un id absent du catalogue est ignoré.</summary>
    public static string Label(IEnumerable<int> ids, IReadOnlyCollection<EquipmentItem> catalogue)
    {
        var items = HiredSwordLoadouts.Resolve(ids, catalogue);
        return string.Join(", ", EquipmentQuantityChip.GroupFrom(items.Select(e => e.Id), items).Select(c => c.Name));
    }
}

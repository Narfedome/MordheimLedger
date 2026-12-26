using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Presentation.Components;

/// <summary>Choix de matériau et de bénédiction d'un lot d'armes (dialog des matériaux) : construction des choix proposés,
/// puis lecture de ce qui a été retenu pour chaque objet.</summary>
public static class MaterialChoices
{
    /// <summary>Une MaterialChoice par arme de items ayant au moins une option, dans leur ordre (relues via
    /// <see cref="Resolve"/>). La première dague gratuite n'est éligible qu'une fois, qu'elle soit déjà portée
    /// (alreadyHasFreeDagger) ou plus tôt dans ce même lot. Liste vide = rien à demander, pas de dialog.
    /// La bénédiction ("Blessed Weapon") est repérée par son id officiel (OfficialIds.BlessedWeaponRule) parmi
    /// specialRules puis sortie des matériaux exclusifs. allowBlessing: false masque la case Bénie (récompenses de
    /// scénario en Fin de Partie : l'objet rejoint la réserve, qui ne conserve pas la bénédiction).</summary>
    public static List<MaterialChoice> Build(IEnumerable<EquipmentItem> items, IReadOnlyList<SpecialRule> specialRules,
        bool alreadyHasFreeDagger, bool allowBlessing, string normalLabel)
    {
        var choices = new List<MaterialChoice>();
        var weapons = items.Where(IsWeapon).ToList();
        if (weapons.Count == 0) return choices;

        var blessing = specialRules.FirstOrDefault(r => r.OfficialId == OfficialIds.BlessedWeaponRule);
        var blessingRule = allowBlessing ? blessing : null;
        var materialRules = specialRules.Where(r => r.CostMultiplier.HasValue && r != blessing).ToList();

        var hasFreeDaggerSlot = alreadyHasFreeDagger;
        foreach (var item in weapons)
        {
            // Matériaux (Gromril/Ithilmar/Ornée) : corps à corps uniquement. Bénédiction : toute arme, tir
            // et poudre noire compris (même périmètre que la bénédiction du Sanctuaire en Fin de Partie,
            // ExplorationStepsViewModel.WeaponBlessingOptions). Une arme sans aucune option n'apparaît pas.
            var itemMaterials = item.Category == EquipmentCategory.MeleeWeapon ? materialRules : [];
            if (itemMaterials.Count == 0 && blessingRule is null) continue;
            choices.Add(new MaterialChoice(item, itemMaterials, blessingRule, normalLabel,
                EquipmentPricing.IsFreeDaggerEligible(item.IsFreeDagger, hasFreeDaggerSlot)));
            if (item.IsFreeDagger) hasFreeDaggerSlot = true;
        }
        return choices;
    }

    /// <summary>Matériau/bénédiction retenus pour chaque objet de items, dans le même ordre : (null, null) pour un objet
    /// sans choix, ou pour tout le lot si confirmedChoices est null (« Tout normal »). Correspondance par position et
    /// identité d'instance, pas par clé : items peut contenir plusieurs fois le MÊME EquipmentItem (achat de plusieurs
    /// exemplaires), chacun avec son propre choix, et une arme sans aucune option n'a pas de MaterialChoice.</summary>
    public static List<(SpecialRule? Material, SpecialRule? Blessing)> Resolve(IEnumerable<EquipmentItem> items,
        IReadOnlyList<MaterialChoice>? confirmedChoices)
    {
        var choices = confirmedChoices ?? [];
        var result = new List<(SpecialRule?, SpecialRule?)>();
        var index = 0;
        foreach (var item in items)
        {
            if (index < choices.Count && ReferenceEquals(choices[index].Item, item))
            {
                var choice = choices[index++];
                result.Add((choice.SelectedMaterial, choice.SelectedBlessing));
            }
            else
                result.Add((null, null));
        }
        return result;
    }

    /// <summary>Armes concernées par le dialog des matériaux : sans arme, rien à demander.</summary>
    public static bool IsWeapon(EquipmentItem item) =>
        item.Category is EquipmentCategory.MeleeWeapon or EquipmentCategory.MissileWeapon or EquipmentCategory.BlackPowderWeapon;
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Services;
using System.Collections.ObjectModel;
using System.Windows.Input;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Features.Warbands.CreateEdit
{
    /// <summary>Étape Récapitulatif de la création pas à pas.</summary>
    public partial class WarbandEditDialogViewModel
    {
        /// <summary>"Nom — Rôle", ou le nom seul quand le guerrier n'a pas été nommé et porte donc déjà
        /// le nom de son rôle (évite "Noble Nain — Noble Nain" dans le récapitulatif).</summary>
        private static string WithRole(string name, string role, string suffix = "")
            => string.Equals(name, role, StringComparison.CurrentCultureIgnoreCase)
                ? $"{name}{suffix}"
                : $"{name}{suffix} — {role}";

        public string RecapTitle => Archetype is null ? Item.Name : $"{Item.Name} — {Archetype.Name}";

        /// <summary>Mode Libre uniquement - Warband n'est pas observable, d'où une propriété du ViewModel
        /// rafraîchie à chaque changement d'étape plutôt qu'un binding direct sur Item.WyrdstoneShards.</summary>
        public string RecapWyrdstoneDisplay => $"{Loc["WarbandsWyrdstoneLabel"]} {Item.WyrdstoneShards}";

        /// <summary>Valeur de bande des recrues de cette session (Core.Rules.WarbandRatingRules - même formule
        /// que la fiche de bande), Francs-Tireurs compris.</summary>
        public string RecapRatingDisplay
        {
            get
            {
                var rating = RecruitRows.Where(r => r.Count > 0).Sum(r =>
                        r.NameSlots.Sum(s => WarbandRatingRules.WarriorContribution(r.Archetype.IsLargeCreature, s.Experience, 1, null))
                        + r.HenchmanGroupDrafts.Sum(g => WarbandRatingRules.WarriorContribution(r.Archetype.IsLargeCreature, g.Experience, g.Count, null)))
                    + RecruitedHiredSwordRows.Sum(h => WarbandRatingRules.WarriorContribution(false, 0, 1, h.HiredSword.BaseRating));
                return $"{Loc["WarbandRatingPh"]} : {rating}";
            }
        }

        /// <summary>Une ligne par Héros, groupe d'Hommes de main et Franc-Tireur recruté (voir WarbandRecapLine).</summary>
        public IReadOnlyList<WarbandRecapLine> RecapLines
        {
            get
            {
                var lines = new List<WarbandRecapLine>();
                foreach (var row in RecruitRows.Where(r => r.Count > 0))
                {
                    foreach (var slot in row.NameSlots)
                    {
                        var name = string.IsNullOrWhiteSpace(slot.Name) ? slot.DisplayLabel : slot.Name.Trim();
                        lines.Add(new WarbandRecapLine(WithRole(name, row.Archetype.Name), RecapSlotDetails(slot)));
                    }
                    foreach (var group in row.HenchmanGroupDrafts)
                        lines.Add(new WarbandRecapLine(WithRole(group.Name.Trim(), row.Archetype.Name, $" ({group.Count}×)"), RecapSlotDetails(group)));
                }
                foreach (var hiredSword in RecruitedHiredSwordRows)
                    lines.Add(new WarbandRecapLine(WithRole(hiredSword.Name.Trim(), hiredSword.HiredSword.Name), string.Empty));
                return lines;
            }
        }

        private string RecapSlotDetails(RecruitSlot slot)
        {
            var parts = new List<string>();
            void AddPart(string headingKey, IEnumerable<string> names)
            {
                var list = names.ToList();
                if (list.Count > 0) parts.Add($"{Loc[headingKey]} : {string.Join(", ", list)}");
            }

            AddPart("WarbandCreateTabEquipment", slot.Equipment.Select(e => e.Name));
            AddPart("WarriorsSkillsHeading", slot.Skills.Select(s => s.Name));
            AddPart("WarriorsSpellsHeading", slot.Spells.Select(s => s.Name));
            AddPart("WarriorsMutationsHeading", slot.Mutations.Select(m => m.Name));
            AddPart("WarriorsInjuriesHeading", slot.Injuries.Select(i => i.Name));
            if (IsExistingWarband && slot.Experience > 0) parts.Add($"{Loc["WarriorExperiencePh"]} : {slot.Experience}");
            if (IsExistingWarband && slot.Profile.IsModified) parts.Add($"{Loc["WarbandCreateTabProfile"]} : {slot.Profile.CurrentDisplay}");
            return string.Join(" · ", parts);
        }
    }
}

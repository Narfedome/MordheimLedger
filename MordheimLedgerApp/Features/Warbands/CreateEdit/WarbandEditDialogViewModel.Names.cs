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

namespace MordheimLedgerApp.Features.Warbands.CreateEdit
{
    /// <summary>Étapes Noms : noms des Héros, des groupes d'Hommes de main et des Francs-Tireurs.</summary>
    public partial class WarbandEditDialogViewModel
    {
        /// <summary>Étape Noms (Héros/Hommes de main) : un nom renseigné pour chaque recrue Héros et
        /// chaque sous-groupe d'Hommes de main (livre des règles : "you will need to... name each
        /// Henchman group") - PopulateSuggestedNames pré-remplit déjà tout à l'entrée de cette étape,
        /// donc ce garde-fou ne mord que si le joueur a vidé un champ après coup. Les Francs-Tireurs ont
        /// leur propre étape/validation séparée depuis le 2026-09-01 - voir ValidateHiredSwordNamesStep.</summary>
        private bool ValidateWarriorNamesStep()
        {
            foreach (var row in RecruitRows.Where(r => r.IsHero))
            {
                if (row.NameSlots.Any(slot => string.IsNullOrWhiteSpace(slot.Name)))
                {
                    NamesError = string.Format(Loc["WarbandsWarriorNameRequired"], row.Name);
                    return false;
                }
            }

            foreach (var row in RecruitRows.Where(r => !r.IsHero))
            {
                if (row.HenchmanGroupDrafts.Any(group => string.IsNullOrWhiteSpace(group.Name)))
                {
                    NamesError = string.Format(Loc["WarbandsWarriorNameRequired"], row.Name);
                    return false;
                }
            }

            NamesError = null;
            return true;
        }

        /// <summary>Étape Noms (Francs-Tireurs) : même exigence qu'un Héros, une identité propre pour
        /// chaque Franc-Tireur recruté à l'étape Mercenaires (IsMercenariesTab/RecruitedHiredSwordRows) -
        /// dans sa propre étape/validation depuis le 2026-09-01 (retour utilisateur), auparavant une 3e
        /// section de ValidateNamesStep partagée avec les Héros/Hommes de main.</summary>
        private bool ValidateHiredSwordNamesStep()
        {
            foreach (var row in HiredSwordRows.Where(r => r.IsRecruited))
            {
                if (string.IsNullOrWhiteSpace(row.Name))
                {
                    HiredSwordNamesError = string.Format(Loc["WarbandsWarriorNameRequired"], row.HiredSword.Name);
                    return false;
                }
            }

            HiredSwordNamesError = null;
            return true;
        }

        /// <summary>Pré-remplit le nom de chaque héros à l'entrée de l'étape Noms, avec l'étiquette déjà
        /// affichée à l'étape Équipement (WarriorNameSlot.ArchetypeLabel, tenue à jour par
        /// RenumberHeroLabels) - ne touche jamais un nom déjà personnalisé par le joueur (non vide). Les
        /// groupes d'Hommes de main n'ont rien à faire ici : leur Name est déjà tenu à jour en direct par
        /// RenumberHenchmanGroupDrafts, dès l'étape Équipement.</summary>
        private void PopulateSuggestedNames()
        {
            foreach (var row in RecruitRows.Where(r => r.IsHero && r.Count > 0))
            {
                foreach (var slot in row.NameSlots)
                {
                    if (string.IsNullOrWhiteSpace(slot.Name))
                        slot.Name = slot.ArchetypeLabel;
                }
            }
        }
    }
}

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
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Features.Warbands.CreateEdit
{
    /// <summary>Étape Équipement : équipement, compétences, mutations, blessures et sorts de chaque recrue.</summary>
    public partial class WarbandEditDialogViewModel
    {
        /// <summary>Achat d'équipement pour une cible : un HenchmanGroupDraft (un seul achat, appliqué à tout le
        /// sous-groupe) ou un WarriorNameSlot (Héros - propre à cette recrue) - pas encore de WarriorId réel
        /// pour appeler AddWarriorEquipmentAsync, donc on garde des EquipmentPick en mémoire jusqu'au Save.
        /// Aucun dialog bloquant après le sélecteur en mode Coûts appliqués (retour utilisateur 2026-09-25,
        /// un dialog ouvert juste après le sélecteur cassait la pile modale) : les fonds insuffisants sont
        /// signalés sur l'étape (ValidateEquipmentStep) et la limite d'armes au clic sur Suivant
        /// (WarnWeaponLimitsAsync), comme dans le wizard Fin de Partie. Seul le mode Libre ouvre
        /// MaterialPickerDialog, et seulement si le lot contient une arme de corps à corps.</summary>
        [RelayCommand]
        private async Task AddEquipment(object target)
        {
            WarriorRecruitRow row;
            ObservableCollection<EquipmentPick> destination;
            int perUnitCost;
            switch (target)
            {
                case WarriorNameSlot slot:
                    row = slot.Row;
                    destination = slot.Equipment;
                    perUnitCost = 1;
                    break;
                case HenchmanGroupDraft group:
                    row = group.Row;
                    destination = group.Equipment;
                    perUnitCost = group.Count;
                    break;
                default:
                    return;
            }
            if (Archetype is null) return;

            // Coûts appliqués : liste d'équipement du guerrier uniquement (livre - une bande en création
            // n'achète que dans sa liste, rien du Trading Post hors liste). Mode Libre (bande déjà jouée
            // sur papier) : tout le catalogue, objets rares/artefacts trouvés en campagne compris.
            // Mode libre : rien n'est débité, pas de budget dans le sélecteur (null le masque).
            var items = await _equipmentPicker.PickEquipmentAsync(Archetype.Id, row.Archetype.EquipmentListId, row.Archetype.Id,
                IsExistingWarband ? null : RemainingTreasury, perUnitCost,
                destination.Any(p => p.Item.IsFreeDagger), equipmentListOnly: !IsExistingWarband, unrestricted: IsExistingWarband);
            if (items.Count == 0) return;

            // Matériau (corps à corps) et bénédiction (toute arme) - Tout normal / tap à l'extérieur du
            // dialog = ni l'un ni l'autre, voir MaterialPickerDialogViewModel.ResolveChoices.
            List<MaterialChoice> choices = [];
            bool? confirmed = null;
            if (IsExistingWarband)
            {
                choices = await MaterialPickerDialogViewModel.BuildChoicesAsync(_libraryService, items, destination.Any(p => p.Item.IsFreeDagger));
                if (choices.Count > 0)
                    confirmed = await ShowDialogAsync(new MaterialPickerDialog(new MaterialPickerDialogViewModel(choices, _detailDialogs)));
            }
            var resolved = MaterialPickerDialogViewModel.ResolveChoices(items, choices, confirmed);

            for (var i = 0; i < items.Count; i++)
            {
                var equipmentItem = items[i];
                var (materialRule, blessingRule) = resolved[i];
                destination.Add(new EquipmentPick(equipmentItem, materialRule)
                {
                    BlessingRule = blessingRule,
                    // La première dague est gratuite par guerrier/groupe, uniquement sans matériau (livre des
                    // règles : "in addition to his free dagger") - une deuxième dague, ou un matériau
                    // délibérément choisi sur celle-ci, coûte le prix normal et compte dans la limite
                    // d'armes (voir EquipmentItem.IsFreeDagger/WeaponLimits).
                    IsFree = EquipmentPricing.IsFreeDaggerEligible(equipmentItem.IsFreeDagger, destination.Any(p => p.Item.IsFreeDagger)) && materialRule is null
                });
            }

            UpdateRecruitability();
        }

        /// <summary>Avertissement non-bloquant (2 armes de corps à corps / 2 armes de tir différentes max par
        /// guerrier, livre des règles "Starting a Warband") - certaines règles spéciales de bande (ex. Combat
        /// de Queue Skaven) autorisent à dépasser, donc jamais bloquant - voir WeaponLimits. Déclenché au clic
        /// sur Suivant (ou Enregistrer hors assistant) plutôt qu'à la sélection, comme
        /// EndOfGamePageViewModel.ShowWeaponLimitWarningIfNeededAsync : un dialog ouvert juste après le
        /// sélecteur cassait la pile modale. Seulement pour les cibles ayant reçu au moins un nouvel achat -
        /// un guerrier déjà en base resté tel quel n'est pas réaverti.</summary>
        private async Task WarnWeaponLimitsAsync()
        {
            foreach (var row in RecruitRows)
            {
                var slots = row.NameSlots.Select(s => (Slot: (RecruitSlot)s, Label: s.DisplayLabel))
                    .Concat(row.HenchmanGroupDrafts.Select(g => (Slot: (RecruitSlot)g, Label: g.Name)));
                foreach (var (slot, label) in slots)
                {
                    if (slot.Equipment.All(p => p.ExistingId is not null)) continue;
                    if (WeaponLimits.ExceedsLimits(slot.Equipment.Select(p => p.Item)))
                        await ShowInfoAsync(Loc["WarbandsWeaponLimitWarningTitle"], string.Format(Loc["WarbandsWeaponLimitWarningMessage"], label));
                }
            }
        }

        /// <summary>Tap sur un chip d'équipement acheté (groupe ou slot Héros) - même recap qu'ailleurs
        /// dans l'app (EquipmentListEditDialogViewModel.ShowItemDetail, EquipmentItemViewModel.ShowDetails),
        /// pas juste le mini-popup Nom+Description générique (ChipDetailDialog) : un objet d'équipement a
        /// coût/rareté/restrictions propres, pas seulement une description.</summary>
        [RelayCommand]
        private Task ShowEquipmentDetail(EquipmentPick pick) => _detailDialogs.ShowEquipmentDetailDialogAsync(pick.Item, pick.MaterialRule, blessingRule: pick.BlessingRule);

        /// <summary>Retire un EquipmentPick de quelle que collection le contient (Equipment d'un
        /// HenchmanGroupDraft ou d'un slot Héros) - identité de référence, pas besoin de savoir d'avance
        /// laquelle puisque chaque instance n'est ajoutée qu'à une seule collection.</summary>
        [RelayCommand]
        private void RemoveEquipment(EquipmentPick pick)
        {
            foreach (var row in RecruitRows)
            {
                foreach (var group in row.HenchmanGroupDrafts)
                {
                    if (group.Equipment.Remove(pick))
                    {
                        UpdateRecruitability();
                        return;
                    }
                }
                foreach (var slot in row.NameSlots)
                {
                    if (slot.Equipment.Remove(pick))
                    {
                        UpdateRecruitability();
                        return;
                    }
                }
            }
        }

        /// <summary>Mode Bande existante uniquement - assigne une ou plusieurs compétences déjà apprises à
        /// un HenchmanGroupDraft ou un WarriorNameSlot, en mémoire jusqu'au Save (voir WarriorNameSlot.Skills/
        /// HenchmanGroupDraft.Skills). Même cible que AddEquipment.</summary>
        [RelayCommand]
        private async Task AddSkill(object target)
        {
            WarriorRecruitRow row;
            ObservableCollection<Skill> destination;
            switch (target)
            {
                case WarriorNameSlot slot:
                    row = slot.Row;
                    destination = slot.Skills;
                    break;
                case HenchmanGroupDraft group:
                    row = group.Row;
                    destination = group.Skills;
                    break;
                default:
                    return;
            }
            if (Archetype is null) return;

            // Mode Bande existante : toutes les catégories (on recopie une fiche papier telle quelle, sans
            // avertissement) - sinon les listes du type, comme avant.
            var skills = await _skillPicker.PickSkillAsync(Archetype.Id, row.Archetype.Id, IsExistingWarband ? null : row.Archetype.AllowedSkillCategories);
            foreach (var skill in skills)
                destination.Add(skill);
        }

        [RelayCommand]
        private Task ShowSkillDetail(Skill skill) => _detailDialogs.ShowSkillDetailDialogAsync(skill);

        /// <summary>Retire une compétence de quelle que collection la contient - même idiome que
        /// RemoveEquipment.</summary>
        [RelayCommand]
        private void RemoveSkill(Skill skill)
        {
            foreach (var row in RecruitRows)
            {
                foreach (var group in row.HenchmanGroupDrafts)
                {
                    if (group.Skills.Remove(skill)) return;
                }
                foreach (var slot in row.NameSlots)
                {
                    if (slot.Skills.Remove(skill)) return;
                }
            }
        }

        /// <summary>Sous-onglet Mutations (Possédés/Mutants, RecruitSlot.CanBuyMutations) - les deux modes :
        /// livre, "90 gold crowns to hire (+ the cost of mutations)", donc facturé au recrutement en mode Coûts
        /// appliqués (TotalSpent), en mémoire jusqu'au Save. Même cible/idiome qu'AddSkill ; catalogue
        /// restreint à cette bande (Bénédictions de Nurgle réservées aux Impurs, etc.).</summary>
        [RelayCommand]
        private async Task AddMutation(object target)
        {
            ObservableCollection<Mutation> destination;
            switch (target)
            {
                case WarriorNameSlot slot:
                    destination = slot.Mutations;
                    break;
                case HenchmanGroupDraft group:
                    destination = group.Mutations;
                    break;
                default:
                    return;
            }
            if (Archetype is null) return;

            var unitCount = target is HenchmanGroupDraft henchmen ? henchmen.Count : 1;
            var mutations = await _mutationPicker.PickMutationsAsync(Archetype.Id, RemainingTreasury, unitCount, destination.ToList());
            foreach (var mutation in mutations)
                destination.Add(mutation);
            UpdateRecruitability();
        }

        [RelayCommand]
        private Task ShowMutationDetail(Mutation mutation) => _detailDialogs.ShowMutationDetailDialogAsync(mutation);

        /// <summary>Retire une mutation de quelle que collection la contient - même idiome que RemoveSkill.</summary>
        [RelayCommand]
        private void RemoveMutation(Mutation mutation)
        {
            foreach (var row in RecruitRows)
            {
                foreach (var group in row.HenchmanGroupDrafts)
                {
                    if (group.Mutations.Remove(mutation)) { UpdateRecruitability(); return; }
                }
                foreach (var slot in row.NameSlots)
                {
                    if (slot.Mutations.Remove(mutation)) { UpdateRecruitability(); return; }
                }
            }
        }

        /// <summary>Sous-onglet Blessures (Héros, mode Bande existante - RecruitSlot.ShowInjuriesTab) : blessures
        /// déjà subies par un guerrier importé d'une bande jouée sur papier, en mémoire jusqu'au Save où leur
        /// malus permanent s'applique au profil (ApplyInjuryPenalties).</summary>
        [RelayCommand]
        private async Task AddInjury(object target)
        {
            if (target is not RecruitSlot slot) return;
            foreach (var injury in await _injuryPicker.PickInjuriesAsync())
                slot.Injuries.Add(injury);
        }

        [RelayCommand]
        private Task ShowInjuryDetail(Injury injury) => _detailDialogs.ShowInjuryDetailDialogAsync(injury);

        /// <summary>Retire une blessure de quelle que collection la contient - même idiome que RemoveSkill.</summary>
        [RelayCommand]
        private void RemoveInjury(Injury injury)
        {
            foreach (var slot in RecruitRows.SelectMany(r => r.NameSlots.Cast<RecruitSlot>().Concat(r.HenchmanGroupDrafts)))
                if (slot.Injuries.Remove(injury)) return;
        }

        /// <summary>Malus permanent de chaque blessure (Core.Rules.SeriousInjuryEffectTable.TryGetPermanentPenalty
        /// - Jambe blessée -1 M, Main blessée -1 CC...) appliqué au profil du guerrier : direction -1 pour une
        /// blessure ajoutée, +1 pour une blessure déjà en base retirée (annule son malus). Renvoie true si le
        /// profil a changé (à sauvegarder).</summary>
        private static bool ApplyInjuryPenalties(Warrior warrior, IEnumerable<Injury> injuries, int direction)
        {
            var changed = false;
            foreach (var injury in injuries)
            {
                if (!SeriousInjuryEffectTable.TryGetPermanentPenalty(injury.Category, injury.RollRange, out var field)) continue;
                CharacteristicModifier.Apply(warrior, field, direction);
                changed = true;
            }
            return changed;
        }

        /// <summary>Mode Bande existante uniquement, sous-onglet Sorts (masqué si le type recruté n'est
        /// pas lanceur de sorts - voir RecruitSlot.IsSpellcaster) - assigne un ou plusieurs sorts déjà
        /// appris, filtrés par les écoles de magie de la bande (Archetype.MagicSchools, déjà pleinement
        /// résolu par le picker - voir GetWarbandArchetypesAsync). Même cible/idiome qu'AddSkill.</summary>
        [RelayCommand]
        private async Task AddSpell(object target)
        {
            ObservableCollection<Spell> destination;
            switch (target)
            {
                case WarriorNameSlot slot:
                    destination = slot.Spells;
                    break;
                case HenchmanGroupDraft group:
                    destination = group.Spells;
                    break;
                default:
                    return;
            }
            if (Archetype is null) return;

            var magicSchoolIds = Archetype.MagicSchools.Select(s => s.Id).ToList();
            var spells = await _spellPicker.PickSpellsAsync(magicSchoolIds);
            foreach (var spell in spells)
                destination.Add(spell);
        }

        /// <summary>Sort de départ d'un lanceur de sorts fraîchement recruté (hors mode Bande existante,
        /// où AddSpell reste un choix libre - importer une bande déjà jouée, c'est enregistrer un
        /// historique déjà déterminé, pas faire un nouveau tirage). Ouvre SpellRollDialog (contexte école
        /// de magie + saisie du jet, résolution et récap à la demande gérés dans le dialog lui-même) -
        /// n'ajoute le sort que si le joueur ferme via Accept (résultat non-null), Annuler renvoie null.</summary>
        [RelayCommand]
        private async Task ShowSpellRollDialog(object target)
        {
            RecruitSlot? slot = target switch
            {
                WarriorNameSlot s => s,
                HenchmanGroupDraft g => g,
                _ => null
            };
            if (slot is null || Archetype is null) return;

            var knownSpellIds = slot.Spells.Select(s => s.Id).ToList();
            var spell = await ShowDialogAsync(new SpellRollDialog(new SpellRollDialogViewModel(Archetype.MagicSchools, _libraryService, _detailDialogs, knownSpellIds)));
            if (spell is null) return;

            slot.Spells.Add(spell);
        }

        [RelayCommand]
        private Task ShowSpellDetail(Spell spell) => _detailDialogs.ShowSpellDetailDialogAsync(spell);

        /// <summary>Retire un sort de quelle que collection le contient - même idiome que RemoveSkill.</summary>
        [RelayCommand]
        private void RemoveSpell(Spell spell)
        {
            foreach (var row in RecruitRows)
            {
                foreach (var group in row.HenchmanGroupDrafts)
                {
                    if (group.Spells.Remove(spell)) return;
                }
                foreach (var slot in row.NameSlots)
                {
                    if (slot.Spells.Remove(spell)) return;
                }
            }
        }

        /// <summary>Étape Équipement : chaque NOUVELLE recrue d'un type à mutation obligatoire (Mutant -
        /// RecruitmentRules.IsMissingMandatoryMutation) doit en avoir au moins une. Mode Coûts appliqués
        /// uniquement (le mode Libre enregistre un historique tel quel) et jamais pour un guerrier déjà en
        /// base (ExistingWarrior) - une bande recrutée avant cette règle ne doit pas se retrouver bloquée
        /// à l'enregistrement.</summary>
        private bool ValidateEquipmentStep()
        {
            if (!IsExistingWarband)
            {
                // Fonds insuffisants signalés ici plutôt que par un dialog juste après le sélecteur
                // d'équipement (voir AddEquipment) - le sélecteur affiche déjà le restant en direct.
                if (RemainingTreasury < 0)
                {
                    EquipmentError = Loc["WarbandsInsufficientFundsMessage"];
                    return false;
                }

                foreach (var row in RecruitRows.Where(r => r.Archetype.MustStartWithMutation))
                {
                    var slots = row.NameSlots.Select(s => (Slot: (RecruitSlot)s, Label: s.DisplayLabel))
                        .Concat(row.HenchmanGroupDrafts.Select(g => (Slot: (RecruitSlot)g, Label: g.Name)));
                    foreach (var (slot, label) in slots)
                    {
                        if (slot.ExistingWarrior is null && RecruitmentRules.IsMissingMandatoryMutation(true, slot.Mutations.Count))
                        {
                            EquipmentError = string.Format(Loc["WarbandsMandatoryMutationMissing"], label);
                            return false;
                        }
                    }
                }
            }

            EquipmentError = null;
            return true;
        }
    }
}

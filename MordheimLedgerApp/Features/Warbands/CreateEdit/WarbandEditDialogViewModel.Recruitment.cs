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
    /// <summary>Étapes Guerriers et Mercenaires : recrutement, groupes d'Hommes de main, Francs-Tireurs, effectif et trésorerie.</summary>
    public partial class WarbandEditDialogViewModel
    {
        /// <summary>Charge le catalogue recrutable ET, si Item.Id != 0 (bande rouverte pour édition), le
        /// roster déjà en base - fusionnés en un seul passage plutôt que deux méthodes séparées : le
        /// roster existant se pré-remplit directement DANS RecruitRows (un WarriorNameSlot/
        /// HenchmanGroupDraft par Warrior déjà recruté, voir RecruitSlot.ExistingWarrior), pas dans une
        /// liste à part - retour utilisateur explicite : l'édition doit rester le même wizard 4 étapes que
        /// la création, pas un flux parallèle.</summary>
        private async Task EnsureRecruitableArchetypesLoadedAsync()
        {
            if (_recruitableLoaded || Archetype is null) return;
            // Le roster existant pré-remplit RecruitRows (bande rouverte) - pas une modification de
            // l'utilisateur, voir EditableState.
            await RunBaselineNeutralAsync(LoadRecruitableArchetypesAsync);
        }

        private async Task LoadRecruitableArchetypesAsync()
        {
            if (Archetype is null) return;
            var language = LocalizationService.Instance.Language;
            List<WarriorArchetype> loaded = new();
            List<HiredSword> loadedHiredSwords = new();
            List<Warrior> existingWarriors = new();
            await Loading.RunAsync(async () =>
            {
                loaded = await Task.Run(() => _libraryService.GetWarriorArchetypesAsync(Archetype.Id, language));
                loadedHiredSwords = await Task.Run(() => _libraryService.GetHiredSwordsAsync(language));
                if (Item.Id != 0)
                    existingWarriors = await Task.Run(() => _warbandService.GetWarriorsAsync(Item.Id, language));
            });

            var isEditingWarband = Item.Id != 0;
            var rows = new ObservableCollection<WarriorRecruitRow>();
            foreach (var archetype in loaded)
            {
                var row = new WarriorRecruitRow(archetype, Loc, isEditingWarband);
                // Triés par Id pour un ordre stable (ordre de recrutement d'origine) - plusieurs groupes
                // d'Hommes de main du même archétype si le joueur en avait déjà scindé un (voir
                // SplitHenchmanGroupDraft), chacun devient son propre HenchmanGroupDraft ici.
                foreach (var w in existingWarriors.Where(w => w.WarriorArchetypeId == archetype.Id && w.Status != WarriorStatus.Dead && w.Status != WarriorStatus.Retired).OrderBy(w => w.Id))
                {
                    if (w.IsHero)
                        row.NameSlots.Add(new WarriorNameSlot(row, IsExistingWarband, existingWarrior: w));
                    else
                        row.HenchmanGroupDrafts.Add(new HenchmanGroupDraft(row, w.Name, w.HeadCount, IsExistingWarband, existingWarrior: w));
                    row.Count += w.HeadCount;
                }
                rows.Add(row);
            }
            RecruitRows = rows;

            var hiredSwordRowsList = new ObservableCollection<HiredSwordRecruitRow>();
            foreach (var hiredSword in loadedHiredSwords.Where(h => h.RestrictedToWarbandArchetypeIds.Count == 0 || h.RestrictedToWarbandArchetypeIds.Contains(Archetype.Id)))
            {
                var existing = existingWarriors.FirstOrDefault(w => w.HiredSwordId == hiredSword.Id && w.Status != WarriorStatus.Dead && w.Status != WarriorStatus.Retired);
                hiredSwordRowsList.Add(new HiredSwordRecruitRow(hiredSword, existing));
            }
            HiredSwordRows = hiredSwordRowsList;

            _recruitableLoaded = true;
            UpdateRecruitability();
        }

        [RelayCommand]
        private async Task ShowWarriorDetail(WarriorRecruitRow row)
        {
            var language = LocalizationService.Instance.Language;
            WarriorArchetype? fullWarrior = null;
            await Loading.RunAsync(async () =>
            {
                fullWarrior = await Task.Run(() => _libraryService.GetWarriorArchetypeAsync(row.Archetype.Id, language));
            });
            if (fullWarrior is null) return;

            // Pas de listes d'équipement chargées à ce stade (le nom de la liste, pas son contenu, n'est
            // pas utile ici) - EquipmentListDisplay retombe sur "aucune" dans le dialog récap.
            await _detailDialogs.ShowWarriorArchetypeDetailDialogAsync(fullWarrior, Array.Empty<NamedRef>());
        }

        /// <summary>Un guerrier de plus de ce type : bloqué si son MaxCount, l'effectif max de la bande ou
        /// la trésorerie restante ne le permet plus (IncrementCommand.CanIncrement reflète déjà ça sur
        /// le bouton, ce garde-fou couvre le cas où l'état a changé entre-temps). Héros : ajoute un slot
        /// de nom vide, à renseigner avant de pouvoir Enregistrer (voir ValidateWarriorsStep). Hommes de
        /// main : grossit le dernier HenchmanGroupDraft (ou en crée un premier, nommé d'après l'archétype) -
        /// SplitHenchmanGroupDraft est le seul moyen d'en avoir plusieurs.</summary>
        [RelayCommand]
        private void IncrementWarrior(WarriorRecruitRow row)
        {
            if (Archetype is null) return;
            if (!RecruitmentRules.CanRecruit(row.Count, row.Archetype.MaxCount, TotalWarriorCount,
                    Archetype.MaxWarriors, IsExistingWarband, RemainingTreasury, row.Cost)) return;

            row.Count++;
            if (row.IsHero)
            {
                row.NameSlots.Add(new WarriorNameSlot(row, IsExistingWarband));
                RenumberHeroLabels(row);
            }
            else if (row.HenchmanGroupDrafts.Count == 0) row.HenchmanGroupDrafts.Add(new HenchmanGroupDraft(row, row.Archetype.Name, 1, IsExistingWarband));
            else row.HenchmanGroupDrafts[^1].Count++;
            UpdateRecruitability();
        }

        /// <summary>Cas nouvelle recrue de cette session (dernier slot/groupe pas encore backé par un
        /// Warrior réel) : comportement d'origine, aucune confirmation - rien n'est encore en base.
        /// Cas slot déjà existant (bande rouverte pour édition) et la réduction va passer sous son
        /// effectif réellement recruté (BaselineHeadCount) : demande confirmation (remboursement au Save,
        /// pas avant) - retour utilisateur explicite, décrémenter sous l'effectif existant supprime
        /// réellement le guerrier plutôt que d'être bloqué.</summary>
        [RelayCommand]
        private async Task DecrementWarrior(WarriorRecruitRow row)
        {
            if (row.Count == 0) return;

            if (row.IsHero && row.NameSlots.Count > 0)
            {
                var last = row.NameSlots[^1];
                if (last.ExistingWarrior is { } existingHero)
                {
                    if (!await ConfirmAsync(Loc["DialogDelete"], string.Format(Loc["WarriorDeleteConfirm"], last.DisplayLabel)))
                        return;
                    _pendingFullDeletions.Add(existingHero);
                }
                row.Count--;
                row.NameSlots.RemoveAt(row.NameSlots.Count - 1);
                RenumberHeroLabels(row);
            }
            else if (!row.IsHero && row.HenchmanGroupDrafts.Count > 0)
            {
                var last = row.HenchmanGroupDrafts[^1];
                if (last.ExistingWarrior is not null && last.Count <= last.BaselineHeadCount)
                {
                    if (!await ConfirmAsync(Loc["DialogDelete"], string.Format(Loc["WarriorDeleteConfirm"], last.Name)))
                        return;
                }
                row.Count--;
                last.Count--;
                if (last.Count <= 0)
                {
                    if (last.ExistingWarrior is { } existingGroup) _pendingFullDeletions.Add(existingGroup);
                    row.HenchmanGroupDrafts.RemoveAt(row.HenchmanGroupDrafts.Count - 1);
                }
            }
            else
            {
                row.Count--;
            }
            UpdateRecruitability();
        }

        /// <summary>Ouvre IHiredSwordPickerService (ChipListView.AddCommand) - catalogue déjà filtré par
        /// éligibilité à CETTE bande et par "pas déjà recruté" (ExcludedHiredSwordIds), donc "un seul de
        /// chaque type" (livre des règles) n'a même pas besoin d'être revérifié ici. Seule la trésorerie
        /// reste à checker (sauf en Mode Libre, comme IncrementWarrior) - s'arrête au premier
        /// inabordable plutôt que de tout annuler, même idiome qu'AddEquipment. Un Franc-Tireur qui a des lots
        /// d'équipement au choix demande le sien (✕ = il n'est pas engagé).</summary>
        [RelayCommand]
        private async Task AddHiredSword()
        {
            if (Archetype is null) return;

            var excludedIds = HiredSwordRows.Where(r => r.IsRecruited).Select(r => r.HiredSword.Id).ToList();
            var picked = await _hiredSwordPicker.PickHiredSwordsAsync(Archetype.Id, excludedIds);
            foreach (var hiredSword in picked)
            {
                var row = HiredSwordRows.FirstOrDefault(r => r.HiredSword.Id == hiredSword.Id);
                if (row is null)
                {
                    // Créé à l'instant par le « + » du sélecteur : absent des lignes chargées à l'ouverture, et son
                    // équipement peut l'être aussi du catalogue déjà lu.
                    row = new HiredSwordRecruitRow(hiredSword, existingWarrior: null);
                    HiredSwordRows.Add(row);
                    _hiredSwordEquipmentCatalog = null;
                }
                if (row.IsRecruited) continue;

                if (!IsExistingWarband && !RecruitmentRules.CanRecruitHiredSword(alreadyHasThisType: false, RemainingTreasury, row.Cost))
                {
                    await ShowInfoAsync(Loc["WarbandsInsufficientFundsTitle"], Loc["WarbandsInsufficientFundsMessage"]);
                    break;
                }
                var loadout = await ChooseHiredSwordLoadoutAsync(hiredSword, await HiredSwordEquipmentCatalogAsync());
                if (loadout is null) continue;
                row.Loadout = loadout;
                row.IsRecruited = true;
            }

            UpdateRecruitability();
        }

        /// <summary>Rouvre le choix du lot d'une nouvelle recrue (« Changer l'équipement » sous la liste) ; ✕ garde l'actuel.</summary>
        [RelayCommand]
        private async Task ChangeHiredSwordLoadout(HiredSwordRecruitRow row)
        {
            var loadout = await ChooseHiredSwordLoadoutAsync(row.HiredSword, await HiredSwordEquipmentCatalogAsync(), row.Loadout?.ChoiceIndex);
            if (loadout is not null) row.Loadout = loadout;
        }

        private List<EquipmentItem>? _hiredSwordEquipmentCatalog;

        /// <summary>Catalogue d'équipement pour les libellés des lots, lu au premier besoin.</summary>
        private async Task<List<EquipmentItem>> HiredSwordEquipmentCatalogAsync() =>
            _hiredSwordEquipmentCatalog ??= await _libraryService.GetEquipmentItemsAsync(LocalizationService.Instance.Language);

        /// <summary>Décocher un Franc-Tireur déjà en base (ChipListView.RemoveCommand) ne fait rien
        /// d'autre que marquer la ligne - la suppression réelle (DeleteWarriorAsync, sans remboursement : bande
        /// déjà créée = correction) n'a lieu qu'au Save(), sans confirmation (voir HiredSwordRecruitRow).</summary>
        [RelayCommand]
        private void RemoveHiredSword(HiredSwordRecruitRow row)
        {
            row.IsRecruited = false;
            row.Loadout = null;
            UpdateRecruitability();
        }

        [RelayCommand]
        private Task ShowHiredSwordDetail(HiredSwordRecruitRow row) => _detailDialogs.ShowHiredSwordDetailDialogAsync(row.HiredSword);

        /// <summary>Détache un second HenchmanGroupDraft du groupe tapé - le seul moyen d'obtenir des Hommes de
        /// main du même type équipés différemment (livre des règles : "if your Henchman group has four
        /// warriors, and you want to buy them swords, you must buy four swords" - deux équipements
        /// différents pour le même type = deux groupes). Demande combien d'unités transférer vers le
        /// nouveau groupe (1..group.Count-1, il doit toujours en rester au moins une de chaque côté) - le
        /// nouveau groupe démarre sans équipement, et les deux groupes sont renumérotés "{Archétype} 1"/
        /// "{Archétype} 2"... (RenumberHenchmanGroupDrafts) plutôt que de partager le même nom d'archétype brut,
        /// toujours personnalisable ensuite comme n'importe quel nom de groupe.</summary>
        [RelayCommand]
        private async Task SplitHenchmanGroupDraft(HenchmanGroupDraft group)
        {
            if (group.Count <= 1) return;

            var input = await ShowPromptAsync(Loc["WarbandsSplitGroupTitle"], string.Format(Loc["WarbandsSplitGroupPrompt"], group.Count - 1));
            if (!int.TryParse(input, out var moved) || moved <= 0 || moved >= group.Count) return;

            group.Count -= moved;
            var newGroup = new HenchmanGroupDraft(group.Row, group.Row.Archetype.Name, moved, group.IsExistingWarband);
            var index = group.Row.HenchmanGroupDrafts.IndexOf(group);
            group.Row.HenchmanGroupDrafts.Insert(index + 1, newGroup);
            RenumberHenchmanGroupDrafts(group.Row);
        }

        /// <summary>Voir WarriorNameSlot.ArchetypeLabel - numérote "{Archétype} 1", "{Archétype} 2"...
        /// seulement s'il y a plusieurs héros de ce type, sinon juste le nom d'archétype brut.</summary>
        private static void RenumberHeroLabels(WarriorRecruitRow row)
        {
            var multiple = row.NameSlots.Count > 1;
            for (var i = 0; i < row.NameSlots.Count; i++)
                row.NameSlots[i].ArchetypeLabel = multiple ? $"{row.Archetype.Name} {i + 1}" : row.Archetype.Name;
        }

        /// <summary>Même idée que RenumberHeroLabels, mais sur le vrai champ Name (déjà affiché/éditable
        /// dès l'étape Équipement pour les Hommes de main, contrairement au Name des héros) - appelé après
        /// tout Split, seul moyen d'obtenir un second groupe.</summary>
        private static void RenumberHenchmanGroupDrafts(WarriorRecruitRow row)
        {
            var multiple = row.HenchmanGroupDrafts.Count > 1;
            for (var i = 0; i < row.HenchmanGroupDrafts.Count; i++)
                row.HenchmanGroupDrafts[i].Name = multiple ? $"{row.Archetype.Name} {i + 1}" : row.Archetype.Name;
        }

        /// <summary>Recalcule les affichages récap (effectif/trésorerie) et CanIncrement de chaque ligne -
        /// appelé après tout changement de compteur, car le MaxWarriors de la bande et la trésorerie
        /// restante dépendent de TOUTES les lignes, pas seulement celle qui vient de changer.</summary>
        private void UpdateRecruitability()
        {
            OnPropertyChanged(nameof(RosterCountDisplay));
            OnPropertyChanged(nameof(RemainingTreasuryDisplay));
            OnPropertyChanged(nameof(RecruitedRows));
            OnPropertyChanged(nameof(HeroLimitNoticeText));
            OnPropertyChanged(nameof(HasHeroLimitNotice));
            OnPropertyChanged(nameof(RecruitedHiredSwordRows));
            OnPropertyChanged(nameof(HasRecruitedHiredSwords));
            // Le nombre d'étapes suit HasRecruitedHiredSwords (voir StepCount) - dernier Franc-Tireur retiré
            // alors qu'on est sur l'étape de leurs noms : on retombe sur Mercenaires.
            if (SelectedTab >= StepCount) SelectedTab = StepCount - 1;
            OnPropertyChanged(nameof(IsLastStep));
            OnPropertyChanged(nameof(StepLabel));
            OnPropertyChanged(nameof(HeaderSubtitle));
            OnPropertyChanged(nameof(HeaderStepText));
            OnPropertyChanged(nameof(StepProgress));
            OnPropertyChanged(nameof(PrimaryButtonText));
            OnPropertyChanged(nameof(PrimaryButtonCommand));
            OnPropertyChanged(nameof(IsHiredSwordNamesTab));
            OnPropertyChanged(nameof(IsRecapTab));
            // Une erreur de l'étape Équipement (fonds, mutation) se réévalue dès que les achats changent.
            if (EquipmentError is not null) ValidateEquipmentStep();
            // Idem pour l'étape Guerriers : « Recrutez au moins 3 guerriers » restait affiché une fois le
            // compte atteint, jusqu'au prochain Suivant (vu après la visite guidée, recette du 2026-11-05).
            if (WarriorsError is not null) ValidateWarriorsStep();

            if (Archetype is null) return;
            var total = TotalWarriorCount;
            foreach (var row in RecruitRows)
                row.CanIncrement = RecruitmentRules.CanRecruit(row.Count, row.Archetype.MaxCount, total,
                    Archetype.MaxWarriors, IsExistingWarband, RemainingTreasury, row.Cost);
        }

        /// <summary>Ambre : cette recrue porte la bande au-delà de 6 Héros. Un emplacement par Héros, promus d'une bande rouverte
        /// compris (rangés sous leur type d'Homme de main) ; les Francs-Tireurs ont leurs propres lignes.</summary>
        public string HeroLimitNoticeText
        {
            get
            {
                var heroes = RecruitRows.SelectMany(r => r.NameSlots).ToList();
                return HeroLimitNotice.TextFor(Loc, heroes.Any(h => h.ExistingWarrior is null), heroes.Count);
            }
        }

        public bool HasHeroLimitNotice => HeroLimitNoticeText.Length > 0;

        /// <summary>Onglet Guerriers : effectif minimum de la bande, présence au bon nombre de chaque type
        /// "obligatoire" (MinCount &gt; 0, ex. le meneur unique d'une bande - voir WarriorArchetype.
        /// MinCount). Les noms se valident séparément, à l'étape Noms (voir ValidateWarriorNamesStep).</summary>
        private bool ValidateWarriorsStep()
        {
            if (Archetype is null) return false;

            if (!RecruitmentRules.MeetsMinWarriors(TotalWarriorCount, Archetype.MinWarriors))
            {
                WarriorsError = string.Format(Loc["WarbandsMinWarriorsError"], Archetype.MinWarriors);
                return false;
            }

            foreach (var row in RecruitRows.Where(r => !RecruitmentRules.MeetsMinCount(r.Count, r.Archetype.MinCount)))
            {
                WarriorsError = string.Format(Loc["WarbandsRequiredWarriorMissing"], row.Name, row.Archetype.MinCount);
                return false;
            }

            WarriorsError = null;
            return true;
        }
    }
}

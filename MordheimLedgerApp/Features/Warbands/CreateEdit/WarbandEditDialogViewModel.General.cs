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
    /// <summary>Étape Général : type de bande, nom, mode libre (bande déjà jouée sur papier).</summary>
    public partial class WarbandEditDialogViewModel
    {
        /// <summary>Coché = on importe une bande déjà jouée sur papier plutôt qu'un recrutement neuf :
        /// trésorerie libre (TreasuryOverride), aucun contrôle budgétaire (recrutement/achats), et
        /// possibilité d'assigner des compétences/sorts déjà appris pendant l'étape Équipement (voir
        /// WarriorNameSlot.Skills/HenchmanGroupDraft.Skills). Pertinent dans les deux modes (création ET
        /// édition d'une bande déjà sauvegardée, voir Item.Id) - libellé XAML "Mode libre" plutôt que
        /// "Bande existante" (qui ne fait plus sens hors création), même flag et même comportement dans
        /// les deux cas. Transmis à EditExistingWarrior comme skipCosts pour que "Roster actuel" respecte
        /// aussi ce mode.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(RemainingTreasuryDisplay))]
        private bool isExistingWarband;

        /// <summary>Trésorerie saisie librement par l'utilisateur en mode Libre - remplace
        /// RosterStartingTreasury - TotalSpent (voir RemainingTreasury) puisque les achats/recrues ne
        /// doivent pas être décomptés dans ce mode.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(RemainingTreasuryDisplay))]
        private int treasuryOverride;

        partial void OnIsExistingWarbandChanged(bool value)
        {
            if (value) TreasuryOverride = RosterStartingTreasury;

            // Propage rétroactivement aux slots déjà créés (le joueur a coché/décoché après être
            // retourné en arrière depuis l'étape Équipement) - sans ça, RecruitSlot.IsExistingWarband
            // resterait figé sur sa valeur de construction. Réinitialise aussi SelectedSection au défaut
            // du nouveau mode (voir RecruitSlot constructeur) : sans ça, un slot resterait bloqué sur un
            // onglet qui vient de devenir masqué (ex. "Compétences" en quittant Bande existante).
            foreach (var row in RecruitRows)
            {
                foreach (var slot in row.NameSlots)
                {
                    slot.IsExistingWarband = value;
                    slot.SelectedSection = slot.DefaultSection;
                }
                foreach (var group in row.HenchmanGroupDrafts)
                {
                    group.IsExistingWarband = value;
                    group.SelectedSection = group.DefaultSection;
                }
            }

            UpdateRecruitability();
            if (value) ShowExistingWarbandHint();
        }

        /// <summary>Même idiome que l'avertissement de limite d'armes (ShowInfoAsync fire-and-forget
        /// depuis un callback synchrone) - OnIsExistingWarbandChanged ne peut pas être async (signature
        /// imposée par le générateur ObservableProperty).</summary>
        private async void ShowExistingWarbandHint()
        {
            await Services.UiErrors.RunAsync(() => ShowInfoAsync(Loc["WarbandsExistingWarbandTitle"], Loc["WarbandsExistingWarbandHint"]),
                nameof(WarbandEditDialogViewModel), showMessage: false);
        }

        [RelayCommand]
        private async Task AddArchetype()
        {
            var picked = await _warbandArchetypePicker.PickWarbandArchetypeAsync();
            if (picked is null || picked.Id == 0) return;

            Archetype = picked;
            ArchetypeError = null;
            if (IsExistingWarband) TreasuryOverride = picked.StartingTreasury;

            // Change d'archetype en cours de création : les recrues déjà choisies venaient du catalogue
            // de l'ancien archetype, plus valides pour le nouveau (idem éligibilité Franc-Tireur).
            _recruitableLoaded = false;
            RecruitRows.Clear();
            HiredSwordRows.Clear();
        }

        [RelayCommand]
        private void RemoveArchetype()
        {
            Archetype = null;
            _recruitableLoaded = false;
            RecruitRows.Clear();
            HiredSwordRows.Clear();
        }

        [RelayCommand]
        private async Task ShowArchetypeDetail(WarbandArchetype _)
        {
            if (Archetype is null) return;
            var language = LocalizationService.Instance.Language;
            WarbandArchetype? fullWarband = null;
            await Loading.RunAsync(async () =>
            {
                fullWarband = await Task.Run(() => _libraryService.GetWarbandArchetypeAsync(Archetype.Id, language));
            });
            if (fullWarband is null) return;

            await _detailDialogs.ShowWarbandArchetypeDetailDialogAsync(fullWarband);
        }

        /// <summary>Nom de la bande, lié au champ de l'étape Général (Item.Name n'avertit pas de ses changements) :
        /// une erreur « Ce champ est obligatoire » déjà affichée s'efface dès que le nom est saisi, au lieu de rester
        /// jusqu'au prochain Suivant (vu après la visite guidée, recette du 2026-11-05).</summary>
        public string WarbandName
        {
            get => Item.Name;
            set
            {
                if (Item.Name == value) return;
                Item.Name = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HeaderSubtitle));
                OnPropertyChanged(nameof(RecapTitle));
                if (NameError is not null) ValidateGeneralStep();
            }
        }

        /// <summary>Onglet Général : Nom et Archetype obligatoires. Pose NameError/ArchetypeError (texte
        /// affiché sous le champ, pas juste une couleur) si invalide.</summary>
        private bool ValidateGeneralStep()
        {
            NameError = string.IsNullOrWhiteSpace(Item.Name) ? Loc["LibFieldRequired"] : null;
            ArchetypeError = Archetype is null ? Loc["LibFieldRequired"] : null;
            return NameError is null && ArchetypeError is null;
        }
    }
}

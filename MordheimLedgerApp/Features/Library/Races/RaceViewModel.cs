using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Features.Library.Races.CreateEdit;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Library.Races;

/// <summary>Catalogue Race (Humain, Skaven, Orque...) - reprend le motif de MagicSchoolViewModel, en
/// plus simple : pas de picker multi-sélection (une bande n'a qu'UNE race, assignée via un Picker
/// directement sur WarbandArchetypeEditDialog, pas un sous-catalogue à sélectionner ici), pas de sous-
/// onglet (contrairement aux Sorts d'une école, une race ne porte aucune sous-collection).</summary>
public partial class RaceViewModel : BaseViewModel
{
    private readonly ILibraryService _libraryService;

    [ObservableProperty]
    private ObservableCollection<RaceRow> races = new();

    // IsSelected porté par la ligne (SelectionMode="None"), pas la sélection native - cf.
    // SelectableGridItemBorderStyle/MagicSchoolViewModel.
    [ObservableProperty]
    private RaceRow? selectedRow;

    public RaceViewModel(ILibraryService libraryService)
    {
        _libraryService = libraryService;

        // Voir WarbandArchetypeViewModel - rechargement explicite requis sur changement de langue
        // (onglet TabBar gardé en mémoire par Shell).
        WeakReferenceMessenger.Default.Register<LanguageChangedMessage>(this,
            (r, m) => _ = ((RaceViewModel)r).LoadData());
    }

    public async Task InitializeAsync() => await Loading.RunAsync(LoadData);

    private async Task LoadData()
    {
        var allItems = await _libraryService.GetRacesAsync(LocalizationService.Instance.Language);
        Races = new ObservableCollection<RaceRow>(allItems.Select(i => new RaceRow(i)));
        SelectedRow = null;
    }

    partial void OnSelectedRowChanged(RaceRow? oldValue, RaceRow? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue != null) newValue.IsSelected = true;
    }

    [RelayCommand]
    private void Select(RaceRow row) => SelectedRow = row;

    [RelayCommand]
    private async Task Create()
    {
        var newItem = new Race();
        var dialogViewModel = new RaceEditDialogViewModel(newItem, Loc["RaceCreateTitle"], _libraryService);
        if (await ShowFormAsync(new RaceEditForm(dialogViewModel)) != true) return;

        await LoadData();
    }

    /// <summary>Read-only recap (tile info button) - réutilise le ChipDetailDialog générique
    /// (Nom+Description) plutôt qu'un RaceDetailDialog dédié, même mécanisme que MagicSchoolViewModel.
    /// ShowDetails (une race n'a aucun attribut propre à afficher au-delà de son texte).
    /// AllowConcurrentExecutions : une seule commande partagée par toutes les lignes, sinon elles se
    /// désactivent toutes ensemble tant qu'un dialog est ouvert.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ShowDetails(RaceRow row) =>
        await ShowDialogAsync(new ChipDetailDialog(new ChipDetailDialogViewModel(row.Item.Name, row.Item.Description)));

    [RelayCommand]
    private async Task Edit()
    {
        if (SelectedRow is not { } row) return;

        var r = row.Item;
        var copy = new Race
        {
            Id = r.Id,
            Name = r.Name,
            Description = r.Description,
            NameKey = r.NameKey,
            DescriptionKey = r.DescriptionKey,
            Source = r.Source,
            OfficialId = r.OfficialId
        };

        var dialogViewModel = new RaceEditDialogViewModel(copy, Loc["RaceEditTitle"], _libraryService);
        if (await ShowFormAsync(new RaceEditForm(dialogViewModel)) != true) return;

        await LoadData();
    }

    /// <summary>Partage de l'entrée sélectionnée (v2, lot 2), voir BaseViewModel.ShareCatalogEntryAsync.</summary>
    [RelayCommand]
    private Task Share() => SelectedRow is { } row
        ? ShareCatalogEntryAsync(typeof(MordheimLedgerApp.Core.Data.Entities.Library.RaceEntity), row.Item.Id, row.Item.Name)
        : Task.CompletedTask;

    [RelayCommand]
    private async Task Delete()
    {
        if (SelectedRow is not { } row) return;
        // Une race citée par une bande, un type, un Franc-Tireur ou un objet : dire où avant de la retirer partout.
        var usage = await _libraryService.GetRaceUsageAsync(row.Item.Id);
        var confirmed = usage.IsUsed
            ? await ConfirmAsync(Loc["DialogDelete"], string.Format(Loc["RaceDeleteUsedConfirm"], row.Item.Name, UsageText(usage)),
                Loc["BtnDelete"], Loc["BtnCancel"], destructive: true)
            : await ConfirmDeleteAsync(row.Item.Name);
        if (!confirmed) return;

        await _libraryService.DeleteRaceAsync(row.Item.Id);
        await LoadData();
    }

    private string UsageText(RaceUsage usage)
    {
        var parts = new List<string>();
        void Add(int count, string key) { if (count > 0) parts.Add(string.Format(Loc[key], count)); }
        Add(usage.WarbandArchetypes, "RaceUsageWarbands");
        Add(usage.WarriorArchetypes, "RaceUsageWarriorTypes");
        Add(usage.HiredSwords, "RaceUsageHiredSwords");
        Add(usage.DramatisPersonae, "RaceUsagePersonae");
        Add(usage.EquipmentItems, "RaceUsageItems");
        return string.Join(", ", parts);
    }

}

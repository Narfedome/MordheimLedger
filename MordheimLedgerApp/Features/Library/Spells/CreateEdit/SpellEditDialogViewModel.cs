using MordheimLedgerApp.Components;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Features.Library.Spells.CreateEdit;

public partial class SpellEditDialogViewModel : DialogViewModel<bool>
{
    private readonly Dictionary<string, MagicSchool> _magicSchoolByLabel = new();

    protected override bool CancelResult => false;

    protected override object? EditableState => Item;

    public ObservableCollection<string> MagicSchoolOptions { get; } = new();

    [ObservableProperty]
    private Spell item;

    [ObservableProperty]
    private string title;

    [ObservableProperty]
    private string selectedMagicSchoolLabel = string.Empty;

    /// <summary>Null = pas d'erreur. Texte affiché sous le champ Nom - même mécanisme que
    /// WarbandArchetypeEditDialogViewModel.NameError.</summary>
    [ObservableProperty]
    private string? nameError;

    /// <summary>Source de l'entrée (publication + grade), voir PublicationChoice.</summary>
    public PublicationChoice Publication { get; }

    public SpellEditDialogViewModel(Spell item, string title, IReadOnlyList<MagicSchool> allMagicSchools)
    {
        this.item = item;
        this.title = title;
        Publication = new PublicationChoice(item);

        foreach (var school in allMagicSchools)
        {
            _magicSchoolByLabel[school.Name] = school;
            MagicSchoolOptions.Add(school.Name);
        }

        var currentSchool = allMagicSchools.FirstOrDefault(s => s.Id == item.MagicSchoolId);
        selectedMagicSchoolLabel = currentSchool?.Name ?? string.Empty;
    }

    partial void OnSelectedMagicSchoolLabelChanged(string value)
    {
        if (_magicSchoolByLabel.TryGetValue(value, out var school))
            Item.MagicSchoolId = school.Id;
    }

    private bool ValidateRequiredFields()
    {
        if (string.IsNullOrWhiteSpace(Item.Name))
        {
            NameError = Loc["LibFieldRequired"];
            return false;
        }
        NameError = null;
        return true;
    }

    [RelayCommand]
    private void Save()
    {
        if (!ValidateRequiredFields()) return;
        Close(true);
    }
}

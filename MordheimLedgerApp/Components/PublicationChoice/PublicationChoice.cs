using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Components.Dialogs;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Components;

/// <summary>Source d'une entrée du Codex dans son formulaire (ticket Support #4) : publication choisie parmi celles
/// que cite déjà le Codex (ILibraryReader.GetPublicationsAsync), « Autre… » pour en saisir une nouvelle, et grade.
/// Écrit directement dans l'entrée éditée ; même idiome que RaceChoice (publications chargées en arrière-plan, seul
/// un choix de l'utilisateur écrit). Le formulaire de type de bande garde son propre champ Grade (showsGrade: false).</summary>
public partial class PublicationChoice : ObservableObject
{
    private readonly IPublished _item;
    private readonly string _noneLabel;
    private readonly string _otherLabel;
    private readonly string _noGradeLabel;
    private readonly Dictionary<string, PublicationGrade> _gradeByLabel = new();
    private bool _syncing;

    public ObservableCollection<string> Options { get; } = new();
    public ObservableCollection<string> GradeOptions { get; } = new();
    public bool ShowsGrade { get; }

    [ObservableProperty]
    private string selectedLabel;

    [ObservableProperty]
    private string selectedGradeLabel;

    /// <param name="libraryService">Null : celui de l'appli (même exception assumée que BaseViewModel.ShareCatalogEntryAsync,
    /// les formulaires du Codex n'ont pas tous le catalogue sous la main).</param>
    public PublicationChoice(IPublished item, ILibraryReader? libraryService = null, bool showsGrade = true)
    {
        var loc = LocalizationService.Instance;
        _item = item;
        _noneLabel = loc["PublicationUnspecified"];
        _otherLabel = loc["PublicationOther"];
        _noGradeLabel = loc["PublicationGradeUnspecified"];
        ShowsGrade = showsGrade;

        Options.Add(_noneLabel);
        if (!string.IsNullOrWhiteSpace(item.Publication)) Options.Add(item.Publication);
        Options.Add(_otherLabel);
        selectedLabel = string.IsNullOrWhiteSpace(item.Publication) ? _noneLabel : item.Publication;

        GradeOptions.Add(_noGradeLabel);
        foreach (var grade in Enum.GetValues<PublicationGrade>())
        {
            var label = loc[$"WarbandGrade{grade}"];
            _gradeByLabel[label] = grade;
            GradeOptions.Add(label);
        }
        selectedGradeLabel = item.Grade is { } current ? loc[$"WarbandGrade{current}"] : _noGradeLabel;

        _ = LoadAsync(libraryService ?? IPlatformApplication.Current!.Services.GetRequiredService<ILibraryReader>());
    }

    private async Task LoadAsync(ILibraryReader libraryService)
    {
        List<string> publications;
        try { publications = await libraryService.GetPublicationsAsync(); }
        catch (Exception ex)
        {
            CrashLogger.LogException(nameof(PublicationChoice), ex);
            return;
        }
        _syncing = true;
        try
        {
            foreach (var publication in publications.Where(p => !Options.Contains(p)))
                Options.Insert(Options.Count - 1, publication);
        }
        finally { _syncing = false; }
    }

    partial void OnSelectedLabelChanged(string value)
    {
        if (_syncing) return;
        if (value == _otherLabel)
        {
            _ = AskOtherAsync();
            return;
        }
        _item.Publication = value == _noneLabel || string.IsNullOrEmpty(value) ? null : value;
    }

    partial void OnSelectedGradeLabelChanged(string value) =>
        _item.Grade = _gradeByLabel.TryGetValue(value ?? string.Empty, out var grade) ? grade : null;

    /// <summary>« Autre… » : saisie libre ; annulée ou vide, la publication précédente reste choisie.</summary>
    private async Task AskOtherAsync()
    {
        var loc = LocalizationService.Instance;
        var prompt = new PromptDialog(new PromptDialogViewModel(loc["PublicationOtherTitle"], loc["PublicationOtherMessage"],
            "Town Cryer #29", string.Empty, loc["DialogOk"], loc["BtnCancel"]));
        var page = (Page?)Shell.Current ?? Application.Current!.Windows[0].Page!;
        var typed = (await DialogStack.Instance.PushAsync(prompt, page))?.Trim();

        _syncing = true;
        try
        {
            if (!string.IsNullOrEmpty(typed) && !Options.Contains(typed))
                Options.Insert(Options.Count - 1, typed);
            SelectedLabel = string.IsNullOrEmpty(typed)
                ? (string.IsNullOrWhiteSpace(_item.Publication) ? _noneLabel : _item.Publication)
                : typed;
        }
        finally { _syncing = false; }
        if (!string.IsNullOrEmpty(typed)) _item.Publication = typed;
    }
}

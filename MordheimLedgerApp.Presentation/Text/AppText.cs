using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace MordheimLedgerApp.Presentation.Text;

/// <summary>Textes de <c>Strings/AppStrings*.resx</c> ; changer de langue notifie <c>Item[]</c> pour que
/// les liaisons sur l'indexeur se relisent.</summary>
public sealed class AppText : ILocalizer, INotifyPropertyChanged
{
    private const string DefaultLanguage = "fr";

    /// <summary>Langues de l'appli : code, puis nom affiché dans les sélecteurs de langue.</summary>
    public static readonly IReadOnlyDictionary<string, string> SupportedLanguages = new Dictionary<string, string>
    {
        { "fr", "Français" },
        { "en", "English" },
    };

    private static readonly ResourceManager Resources = new(
        "MordheimLedgerApp.Presentation.Strings.AppStrings",
        typeof(AppText).Assembly);

    public static AppText Instance { get; } = new();

    private CultureInfo _culture;

    private AppText()
    {
        var deviceLanguage = CultureInfo.CurrentCulture.TwoLetterISOLanguageName;
        _culture = new CultureInfo(SupportedLanguages.ContainsKey(deviceLanguage) ? deviceLanguage : DefaultLanguage);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => Resources.GetString(key, _culture) ?? key;

    public CultureInfo Culture => _culture;

    public string Language
    {
        get => _culture.Name;
        set
        {
            if (_culture.Name == value) return;
            _culture = new CultureInfo(value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Culture)));
        }
    }

    public static string GetString(string key, string languageCode) =>
        Resources.GetString(key, new CultureInfo(languageCode)) ?? key;
}

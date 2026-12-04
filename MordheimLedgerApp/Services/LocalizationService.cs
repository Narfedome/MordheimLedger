using CommunityToolkit.Mvvm.Messaging;
using MordheimLedgerApp.Presentation.Text;
using System.ComponentModel;
using System.Globalization;

namespace MordheimLedgerApp.Services
{
    /// <summary>Façade de l'appli sur <see cref="AppText"/> (textes dans MordheimLedgerApp.Presentation) :
    /// garde la langue choisie dans les préférences (<c>app_lang</c>).</summary>
    public class LocalizationService : ILocalizer, INotifyPropertyChanged
    {
        public static readonly Dictionary<string, string> SupportedLanguages = new()
        {
            { "fr", "Français" },
            { "en", "English" },
        };

        public static readonly LocalizationService Instance = new();

        private readonly AppText _text = AppText.Instance;

        private LocalizationService()
        {
            _text.Language = Preferences.Default.Get("app_lang", _text.Language);
            _text.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AppText.Language))
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
            };
        }

        public string this[string key] => _text[key];

        /// <summary>Culture de la langue choisie dans l'appli (pas celle de l'appareil) - pour formater dates et
        /// heures comme le reste des textes (LocalizedDateConverter).</summary>
        public CultureInfo Culture => _text.Culture;

        public static string GetString(string key, string languageCode) => AppText.GetString(key, languageCode);

        public string Language
        {
            get => _text.Language;
            set
            {
                if (_text.Language == value) return;
                _text.Language = value;
                Preferences.Default.Set("app_lang", value);
                WeakReferenceMessenger.Default.Send(new LanguageChangedMessage());
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}

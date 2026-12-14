using System.ComponentModel;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

[Collection(AppTextCollection.Name)]
public class AppTextTests
{
    [Fact]
    public void Indexer_ReturnsFrenchThenEnglish()
    {
        var text = AppText.Instance;
        var previous = text.Language;
        try
        {
            text.Language = "fr";
            var french = text["ErrorTitle"];
            text.Language = "en";
            var english = text["ErrorTitle"];

            Assert.Equal("Erreur", french);
            Assert.Equal("Error", english);
        }
        finally
        {
            text.Language = previous;
        }
    }

    [Fact]
    public void Indexer_UnknownKey_ReturnsKey()
    {
        Assert.Equal("NoSuchKey", AppText.Instance["NoSuchKey"]);
    }

    [Fact]
    public void LanguageChange_RaisesItemChanged()
    {
        var text = AppText.Instance;
        var previous = text.Language;
        var raised = new List<string?>();
        PropertyChangedEventHandler handler = (_, e) => raised.Add(e.PropertyName);
        text.PropertyChanged += handler;
        try
        {
            text.Language = previous == "fr" ? "en" : "fr";

            Assert.Equal(new List<string?> { "Item[]", "Language", "Culture" }, raised);
        }
        finally
        {
            text.PropertyChanged -= handler;
            text.Language = previous;
        }
    }

    [Fact]
    public void LanguageUnchanged_RaisesNothing()
    {
        var text = AppText.Instance;
        var raised = new List<string?>();
        PropertyChangedEventHandler handler = (_, e) => raised.Add(e.PropertyName);
        text.PropertyChanged += handler;
        try
        {
            text.Language = text.Language;

            Assert.Empty(raised);
        }
        finally
        {
            text.PropertyChanged -= handler;
        }
    }

    [Fact]
    public void GetString_ReadsTheRequestedLanguage()
    {
        Assert.Equal("Error", AppText.GetString("ErrorTitle", "en"));
        Assert.Equal("Erreur", AppText.GetString("ErrorTitle", "fr"));
        Assert.Equal("NoSuchKey", AppText.GetString("NoSuchKey", "en"));
    }

    [Fact]
    public void SupportedLanguages_FrenchAndEnglishWithTheirDisplayNames()
    {
        Assert.Equal(new Dictionary<string, string> { ["fr"] = "Français", ["en"] = "English" }, AppText.SupportedLanguages);
    }
}

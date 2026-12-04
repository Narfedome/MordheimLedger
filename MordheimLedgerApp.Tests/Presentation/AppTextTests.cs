using System.ComponentModel;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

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

            Assert.Contains("Item[]", raised);
        }
        finally
        {
            text.PropertyChanged -= handler;
            text.Language = previous;
        }
    }
}

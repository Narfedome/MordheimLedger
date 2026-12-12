using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Tests;

public class HistoryTextTests
{
    [Fact]
    public void Join_AddsAPeriodOnlyWhereASentenceHasNone()
    {
        var text = HistoryText.Join(["Résultat : Victoire.", "Hans a progressé : CT +1", "Otto promu Héros !"]);

        Assert.Equal("Résultat : Victoire. Hans a progressé : CT +1. Otto promu Héros !", text);
    }

    [Theory]
    [InlineData("Note (voir livre)")]
    [InlineData("« Ce gars est doué »")]
    [InlineData("Vraiment ?")]
    [InlineData("Et puis…")]
    public void Join_KeepsAnExistingFinalPunctuation(string sentence) =>
        Assert.Equal(sentence, HistoryText.Join([sentence]));

    [Fact]
    public void Join_SkipsBlankSentencesAndTrims() =>
        Assert.Equal("Un. Deux.", HistoryText.Join(["  Un ", "", "   ", "Deux."]));

    [Theory]
    [InlineData("Mort. Le guerrier est perdu, tout son équipement est perdu.", "Mort")]
    [InlineData("Rétablissement complet.", "Rétablissement complet")]
    [InlineData("Blessure à la jambe : Mouvement -1 de façon permanente.", "Blessure à la jambe")]
    [InlineData("Blessure au bras (1D6) : sur 1, bras amputé.", "Blessure au bras (1D6)")]
    [InlineData("Devient Stupide de façon permanente.", "Devient Stupide de façon permanente")]
    [InlineData("Full Recovery: knocked out, recovers fully.", "Full Recovery")]
    public void Title_KeepsTheResultName(string result, string expected) => Assert.Equal(expected, HistoryText.Title(result));
}

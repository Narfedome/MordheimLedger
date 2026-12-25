using System.Collections.ObjectModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Un jet de Progression : quand il compte pour le brouillon et l'écriture (résolu, promotion constituée).</summary>
[Collection(AppTextCollection.Name)]
public class AdvanceRollEntryTests
{
    private static ILocalizer Loc => AppText.Instance;

    private static AdvanceRollEntry Entry(bool isHero, int headCount = 3) =>
        new(Loc, 1, isHero, new Warrior { Id = 22, Name = "Gardes", IsHero = isHero, HeadCount = isHero ? 1 : headCount },
            new ObservableCollection<AdvanceRollEntry>(),
            promotion: new PromotionContext(() => 1, [SkillCategory.Combat, SkillCategory.Strength, SkillCategory.Speed]));

    [Fact]
    public void IsResolved_OnceTheRollGivesAResult()
    {
        var entry = Entry(isHero: true);
        Assert.False(entry.IsResolved);

        entry.ManualRoll = "4";

        Assert.True(entry.IsResolved);
    }

    [Fact]
    public void IsConstitutedPromotion_OnceBothSkillListsAreChosen()
    {
        var entry = Entry(isHero: false);
        entry.ManualRoll = "10";
        entry.SelectedPromotionCategoryLabel1 = entry.SkillCategoryOptions[0];
        Assert.True(entry.IsPromotionResult);
        Assert.False(entry.IsConstitutedPromotion);

        entry.SelectedPromotionCategoryLabel2 = entry.SkillCategoryOptions[1];

        Assert.True(entry.IsConstitutedPromotion);
    }
}

using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Plus de 6 Héros parce qu'une blessure corrigée ramène un groupe ou un Héros après une promotion : un avertissement sur la
/// carte de chaque promotion, jamais un blocage.</summary>
public partial class EndOfGameRosterTests : IDisposable
{
    private const string SevenHeroes = "7 Héros dans la bande : le maximum est de 6 (Tuomas Pirinen, auteur du jeu, FAQ de Mordheim).";
    private const string EightHeroes = "8 Héros dans la bande : le maximum est de 6 (Tuomas Pirinen, auteur du jeu, FAQ de Mordheim).";

    private readonly string _previousLanguage = AppText.Instance.Language;

    public EndOfGameRosterTests() => AppText.Instance.Language = "fr";

    public void Dispose() => AppText.Instance.Language = _previousLanguage;

    /// <summary>Avec 5 Héros : les Gardes promus puis anéantis, les Tireurs promus à leur place.</summary>
    private (AdvanceRollEntry Guards, AdvanceRollEntry Marksmen) PromoteMarksmenInPlaceOfGuards(EndOfGameRoster roster)
    {
        var guards = RollPromotion(roster, _guards);
        WipeOut(roster.RowOf(_guards)!);
        return (guards, RollPromotion(roster, _marksmen));
    }

    /// <summary>Promu constitué, son jet et celui du reste du groupe faits.</summary>
    private static void Complete(AdvanceRollEntry promotion, string name)
    {
        Constitute(promotion, name);
        promotion.NestedHeroRoll!.ManualRoll = "6";
        promotion.NestedHeroRoll.ManualSubRoll = "1";
        promotion.NestedHenchmanRoll!.ManualRoll = "5";
    }

    [Fact]
    public void HeroLimitNotice_GroupBackAlive_OnBothPromotions()
    {
        HaveHeroes(5);
        var roster = Open();
        var (guards, marksmen) = PromoteMarksmenInPlaceOfGuards(roster);
        Assert.Equal((false, false, "", ""),
            (guards.HasHeroLimitNotice, marksmen.HasHeroLimitNotice, guards.HeroLimitNoticeText, marksmen.HeroLimitNoticeText));

        Survive(roster.RowOf(_guards)!);
        Complete(guards, "Hans");
        Complete(marksmen, "Udo");

        Assert.Equal((true, true, SevenHeroes, SevenHeroes),
            (guards.HasHeroLimitNotice, marksmen.HasHeroLimitNotice, guards.HeroLimitNoticeText, marksmen.HeroLimitNoticeText));
        Assert.True(_groups.Advances.CanGoNextOnAdvance(roster.RowOf(_guards)!.AdvanceRolls));
        Assert.True(_groups.Advances.CanGoNextOnAdvance(roster.RowOf(_marksmen)!.AdvanceRolls));
    }

    private static (Displayed<bool> Shown, Displayed<string> Text) NoticeOnTheCard(AdvanceRollEntry promotion) =>
        (new(promotion, nameof(promotion.HasHeroLimitNotice), () => promotion.HasHeroLimitNotice),
            new(promotion, nameof(promotion.HeroLimitNoticeText), () => promotion.HeroLimitNoticeText));

    /// <summary>Six Héros, dont Otto, mort : les Gardes puis les Tireurs promus à sa place. Les Gardes reviennent, puis Otto. La
    /// carte suit le nombre réel, et celle d'un groupe anéanti ne dit rien.</summary>
    [Fact]
    public void HeroLimitNotice_FollowsTheCount_OnTheOpenCard()
    {
        HaveHeroes(6);
        var roster = Open();
        Kill(roster.RowOf(_otto)!);
        var (guards, marksmen) = PromoteMarksmenInPlaceOfGuards(roster);
        var guardsCard = NoticeOnTheCard(guards);
        var marksmenCard = NoticeOnTheCard(marksmen);

        Survive(roster.RowOf(_guards)!);
        Assert.Equal((true, SevenHeroes), (guardsCard.Shown.Value, guardsCard.Text.Value));
        Assert.Equal((true, SevenHeroes), (marksmenCard.Shown.Value, marksmenCard.Text.Value));

        roster.RowOf(_otto)!.ManualRoll = "41";
        Assert.Equal((EightHeroes, EightHeroes), (guardsCard.Text.Value, marksmenCard.Text.Value));

        WipeOut(roster.RowOf(_guards)!);
        Assert.Equal((false, ""), (guardsCard.Shown.Value, guardsCard.Text.Value));
        Assert.Equal((true, SevenHeroes), (marksmenCard.Shown.Value, marksmenCard.Text.Value));

        Kill(roster.RowOf(_otto)!);
        Assert.Equal((false, ""), (marksmenCard.Shown.Value, marksmenCard.Text.Value));
    }

    /// <summary>Promotion remplie, tous les jets faits : Suivant passe malgré l'avertissement.</summary>
    [Fact]
    public void HeroLimitNotice_HeroBackAlive_NeverBlocks()
    {
        HaveHeroes(6);
        var roster = Open();
        Kill(roster.RowOf(_otto)!);
        var promotion = RollPromotion(roster, _guards);
        Complete(promotion, "Hans");

        roster.RowOf(_otto)!.ManualRoll = "41";

        Assert.Equal((true, SevenHeroes), (promotion.HasHeroLimitNotice, promotion.HeroLimitNoticeText));
        Assert.True(_groups.Advances.CanGoNextOnAdvance(roster.RowOf(_guards)!.AdvanceRolls));
        Assert.Equal((true, 1), (promotion.IsConstitutedPromotion, roster.PromotionCount));
    }

    /// <summary>Les Tireurs changent leur jet : plus que 6 Héros, le message quitte les deux cartes.</summary>
    [Fact]
    public void HeroLimitNotice_OtherPromotionWithdrawn_Disappears()
    {
        HaveHeroes(5);
        var roster = Open();
        var (guards, marksmen) = PromoteMarksmenInPlaceOfGuards(roster);
        Survive(roster.RowOf(_guards)!);
        var guardsCard = NoticeOnTheCard(guards);
        var marksmenCard = NoticeOnTheCard(marksmen);
        Assert.Equal((true, true), (guardsCard.Shown.Value, marksmenCard.Shown.Value));

        marksmen.ManualRoll = "5";

        Assert.Equal((false, ""), (guardsCard.Shown.Value, guardsCard.Text.Value));
        Assert.Equal((false, ""), (marksmenCard.Shown.Value, marksmenCard.Text.Value));
    }

    /// <summary>Bande déjà à 7 Héros : la promotion refusée n'a que sa bannière.</summary>
    [Fact]
    public void HeroLimitNotice_RefusedPromotion_OnlyTheBanner()
    {
        HaveHeroes(7);

        var refused = RollPromotion(Open(), _guards);

        Assert.Equal((false, false, ""), (refused.CanPromote, refused.HasHeroLimitNotice, refused.HeroLimitNoticeText));
    }
}

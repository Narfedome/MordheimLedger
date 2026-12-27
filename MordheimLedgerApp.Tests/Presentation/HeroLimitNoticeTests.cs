using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Plus de 6 Héros dans l'assistant de création : un avertissement qui cite l'auteur du jeu.</summary>
[Collection(AppTextCollection.Name)]
public class HeroLimitNoticeTests
{
    private const string SevenHeroes = "7 Héros dans la bande : le maximum est de 6 (Tuomas Pirinen, auteur du jeu, FAQ de Mordheim).";

    private readonly WarriorRecruitRow _champions = new(new WarriorArchetype { Id = 1, Name = "Champion", IsHero = true }, AppText.Instance);
    private readonly WarriorRecruitRow _guards = new(new WarriorArchetype { Id = 2, Name = "Garde" }, AppText.Instance);

    private string Notice => HeroLimitNotice.ForRecruits(AppText.Instance, [_champions, _guards]);

    private void Recruit(int count)
    {
        for (var i = 0; i < count; i++) _champions.NameSlots.Add(new WarriorNameSlot(_champions, isExistingWarband: false));
    }

    private static void AddExisting(WarriorRecruitRow row, Warrior warrior) =>
        row.NameSlots.Add(new WarriorNameSlot(row, isExistingWarband: false, warrior));

    [Fact]
    public void Creation_SeventhHero_Warns()
    {
        Recruit(6);
        Assert.Equal("", Notice);

        Recruit(1);

        Assert.Equal(SevenHeroes, Notice);
    }

    [Fact]
    public void Creation_HenchmenTakeNoHeroPlace()
    {
        Recruit(6);
        _guards.HenchmanGroupDrafts.Add(new HenchmanGroupDraft(_guards, "Gardes", 5, isExistingWarband: false));

        Assert.Equal("", Notice);
    }

    /// <summary>Bande rouverte : un promu reste rangé sous son type d'Homme de main.</summary>
    [Fact]
    public void ReopenedWarband_HeroPromotedFromTheHenchmen_TakesAPlace()
    {
        AddExisting(_guards, new Warrior { Name = "Hans", IsHero = true });
        Recruit(6);

        Assert.Equal(SevenHeroes, Notice);
    }

    [Fact]
    public void ReopenedWarband_AlreadyOverTheLimit_WarnsOnlyWhenRecruiting()
    {
        for (var i = 0; i < 6; i++) AddExisting(_champions, new Warrior { Name = $"Héros {i}", IsHero = true });
        AddExisting(_guards, new Warrior { Name = "Hans", IsHero = true });
        Assert.Equal("", Notice);

        Recruit(1);

        Assert.Equal("8 Héros dans la bande : le maximum est de 6 (Tuomas Pirinen, auteur du jeu, FAQ de Mordheim).", Notice);
    }

    /// <summary>Même règle qu'à la promotion : un mort libère sa place, un Indisponible la garde.</summary>
    [Theory]
    [InlineData(WarriorStatus.Dead, "")]
    [InlineData(WarriorStatus.Sick, SevenHeroes)]
    public void ReopenedWarband_CountsWhoTheRuleCounts(WarriorStatus status, string expected)
    {
        AddExisting(_champions, new Warrior { Name = "Karl", IsHero = true, Status = status });
        Recruit(6);

        Assert.Equal(expected, Notice);
    }
}

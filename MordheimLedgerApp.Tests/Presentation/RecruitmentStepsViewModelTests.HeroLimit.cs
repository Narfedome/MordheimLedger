using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Plus de 6 Héros au recrutement : un avertissement, jamais un blocage.</summary>
public partial class RecruitmentStepsViewModelTests
{
    private const string SevenHeroes = "7 Héros dans la bande : le maximum est de 6 (Tuomas Pirinen, auteur du jeu, FAQ de Mordheim).";

    /// <summary>La bande ouverte avec ce nombre de Héros, Karl compris.</summary>
    private RecruitmentStepsViewModel OpenWithHeroes(int count)
    {
        for (var i = 1; i < count; i++)
            _rows.Add(Row(new Warrior { Id = 100 + i, Name = $"Héros {i + 1}", IsHero = true }));
        return Open(500);
    }

    [Fact]
    public void HeroLimit_SeventhHero_WarnsWithoutBlocking()
    {
        var vm = OpenWithHeroes(5);
        RecruitHero(vm, Mutant);
        Assert.Equal((false, string.Empty), (vm.HasHeroLimitNotice, vm.HeroLimitNoticeText));
        var log = new PropertyChangedLog(vm);

        RecruitHero(vm, Mutant);

        Assert.Equal((true, SevenHeroes), (vm.HasHeroLimitNotice, vm.HeroLimitNoticeText));
        Assert.True(log.Raised(nameof(vm.HasHeroLimitNotice)) && log.Raised(nameof(vm.HeroLimitNoticeText)));
        Assert.True(vm.CanGoNext(StepKind.RecruitHeroesCount));
        Assert.True(RowOf(vm, Mutant).CanIncrement);

        vm.DecrementRecruitCommand.Execute(RowOf(vm, Mutant));

        Assert.False(vm.HasHeroLimitNotice);
    }

    /// <summary>Une bande déjà au-delà de la limite n'est avertie que si elle recrute encore.</summary>
    [Fact]
    public void HeroLimit_NoHeroRecruited_NoNotice()
    {
        var vm = OpenWithHeroes(7);
        RecruitSpearmen(vm, 1);

        Assert.False(vm.HasHeroLimitNotice);
    }

    [Fact]
    public void HeroLimit_CountsThePromotedHero()
    {
        var vm = OpenWithHeroes(5);
        Promote(vm, "Hans", leadership: 7, experience: 2);

        RecruitHero(vm, Mutant);

        Assert.Equal(SevenHeroes, vm.HeroLimitNoticeText);
    }

    /// <summary>Un promu dévoré dans la Fosse a déjà rendu sa place.</summary>
    [Fact]
    public void HeroLimit_IgnoresThePromotedHeroDeadSince()
    {
        var vm = OpenWithHeroes(5);
        Promote(vm, "Hans", leadership: 7, experience: 2).IsKilledByExploration = true;

        RecruitHero(vm, Mutant);

        Assert.False(vm.HasHeroLimitNotice);
    }

    /// <summary>Mort de ses blessures, dans la Fosse ou en duel : le retour en arrière qui l'annule ramène le message.</summary>
    [Fact]
    public void HeroLimit_HeroDeadThisGame_FreesHisPlace()
    {
        var vm = OpenWithHeroes(6);
        RecruitHero(vm, Mutant);
        Assert.True(vm.HasHeroLimitNotice);

        _rows[^1].IsKilledInDuel = true;
        Assert.False(vm.HasHeroLimitNotice);
        _rows[^1].IsKilledInDuel = false;
        Assert.True(vm.HasHeroLimitNotice);

        _rows[^1].IsOutOfAction = true;
        _rows[^1].ManualRoll = "11";
        Assert.False(vm.HasHeroLimitNotice);
    }

    [Fact]
    public void HeroLimit_DismissedHero_FreesHisPlace()
    {
        var vm = OpenWithHeroes(6);
        RecruitHero(vm, Mutant);

        vm.IncrementDismissCommand.Execute(_rows[^1]);

        Assert.False(vm.HasHeroLimitNotice);
    }

    /// <summary>Cinq Héros, un Franc-Tireur, un Dramatis Persona et la recrue.</summary>
    [Fact]
    public void HeroLimit_IgnoresHiredSwordsAndDramatisPersonae()
    {
        _rows.Add(Row(new Warrior { Id = 200, Name = "Grom", IsHero = true, HiredSwordId = 3 }));
        _rows.Add(Row(new Warrior { Id = 201, Name = "Bertha", IsHero = true, DramatisPersonaId = 4 }));
        var vm = OpenWithHeroes(5);

        RecruitHero(vm, Mutant);

        Assert.False(vm.HasHeroLimitNotice);
    }
}

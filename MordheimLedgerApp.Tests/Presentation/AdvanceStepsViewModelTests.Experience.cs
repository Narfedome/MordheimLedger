using MordheimLedgerApp.Presentation.EndOfGame.Steps;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Étape Expérience : l'outsider, calculé d'après les valeurs adverses saisies au début de partie, et le steppeur.</summary>
public partial class AdvanceStepsViewModelTests
{
    /// <summary>Bande de valeur 100 : l'écart se mesure à l'adversaire le plus faible, s'il est plus fort qu'elle ; 76 à 100 donne 2,
    /// 50 ou moins ne donne rien (table « Underdogs »).</summary>
    [Theory]
    [InlineData("180,300", "Outsider : écart de 80, +2 XP par Héros et groupe.", "3", "Pré-rempli : survie 1, outsider 2.")]
    [InlineData("130", "Pas d'XP d'outsider pour cette partie.", "1", "Pré-rempli : survie 1.")]
    [InlineData("90,300", "Pas d'XP d'outsider pour cette partie.", "1", "Pré-rempli : survie 1.")]
    [InlineData("", "Valeur adverse non saisie au début de partie : l'outsider est à ajouter vous-même.", "1", "Pré-rempli : survie 1.")]
    public void Underdog_ExplainedAndPrefilled(string opponentRatings, string hint, string prefilled, string tip)
    {
        _warband.OpponentRatings = opponentRatings.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
        var row = Row(Hero());
        var vm = Open([row], ratingBeforeGame: 100);
        var announced = new PropertyChangedLog(vm);

        vm.ApplyExperiencePrefill();

        Assert.Equal(hint, vm.ExperienceUnderdogHint);
        Assert.True(announced.Raised(nameof(AdvanceStepsViewModel.ExperienceUnderdogHint)));
        Assert.Equal((prefilled, tip), (row.ExperienceGainedText, row.ExperiencePrefillTip));
    }

    /// <summary>Compteur de la partie : ajouté pour le Héros, sauf hors d'une partie lancée (guerriers sans compteur : RulesTests).</summary>
    [Theory]
    [InlineData(true, "3", "Pré-rempli : survie 1, hors de combat 2.")]
    [InlineData(false, "1", "Pré-rempli : survie 1.")]
    public void EnemiesOutOfAction_PrefilledDuringAGame(bool gameInProgress, string prefilled, string tip)
    {
        _warband.GameInProgress = gameInProgress;
        var hero = Hero();
        hero.EnemiesOutOfAction = 2;
        var row = Row(hero);
        var vm = Open([row]);

        vm.ApplyExperiencePrefill();

        Assert.Equal((prefilled, tip), (row.ExperienceGainedText, row.ExperiencePrefillTip));
    }

    [Fact]
    public void ExperienceStepper_NeverBelowZero()
    {
        var row = Row(Hero());
        var vm = Open([row]);

        vm.IncrementExperienceGainedCommand.Execute(row);
        vm.IncrementExperienceGainedCommand.Execute(row);
        Assert.Equal(2, row.ExperienceGained);

        vm.DecrementExperienceGainedCommand.Execute(row);
        Assert.Equal(1, row.ExperienceGained);

        vm.DecrementExperienceGainedCommand.Execute(row);
        vm.DecrementExperienceGainedCommand.Execute(row);
        Assert.Equal(0, row.ExperienceGained);
    }
}

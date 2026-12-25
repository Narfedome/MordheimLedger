using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Relance d'une Blessure grave (Increvable), proposée sur la carte du Héros.</summary>
public partial class InjuryStepsViewModelTests
{
    private static Warrior Unkillable() => WithSkill(Hero(), "Increvable", EffectKind.Reroll);

    private static Warrior WithSkill(Warrior warrior, string name, EffectKind kind)
    {
        warrior.Skills.Add(new WarriorSkill
        {
            Item = new Skill { Id = 1, Name = name, Effects = [new SkillEffect { Moment = EffectMoment.SeriousInjuryRoll, Kind = kind }] },
        });
        return warrior;
    }

    /// <summary>La relance remplace le jet par un D66 et dit les deux ; l'annuler remet le premier.</summary>
    [Fact]
    public async Task Reroll_ReplacesTheRoll_ThenUndone()
    {
        var row = Row(Unkillable());
        Open([row]).PrepareInjuryStep(row);
        row.ManualRoll = "36";
        var reroll = Assert.Single(row.InjuryEffectActions);

        await reroll.ActCommand.ExecuteAsync(null);

        Assert.True(reroll.IsDone);
        Assert.Matches("^[1-6][1-6]$", row.ManualRoll);
        Assert.Equal($"Relancé : 36 → {row.ManualRoll}", reroll.DoneText);

        reroll.UndoCommand.Execute(null);

        Assert.Equal(("36", false), (row.ManualRoll, reroll.IsDone));
    }

    [Fact]
    public async Task Reroll_BeforeTheRoll_AsksToRollFirst()
    {
        var row = Row(Unkillable());
        Open([row]).PrepareInjuryStep(row);
        var reroll = row.InjuryEffectActions.Single();

        await reroll.ActCommand.ExecuteAsync(null);

        Assert.Equal((reroll.Title, "Lancez d'abord le jet."), _dialogs.InfoMessages.Single());
        Assert.False(reroll.IsDone);
        Assert.Equal(string.Empty, row.ManualRoll);
    }

    /// <summary>Revenir sur l'étape garde la relance déjà utilisée ; la vue apprend qu'il y en a une.</summary>
    [Fact]
    public void Reroll_PreparedOnce()
    {
        var row = Row(Unkillable());
        var vm = Open([row]);
        var announced = new PropertyChangedLog(row);

        vm.PrepareInjuryStep(row);
        vm.PrepareInjuryStep(row);

        Assert.Single(row.InjuryEffectActions);
        Assert.True(announced.Raised(nameof(WarriorOutcomeRow.HasInjuryEffectActions)));
    }

    /// <summary>Un groupe d'Hommes de main n'a pas de Blessure grave ; un effet qui n'est pas une relance n'a pas de bouton.</summary>
    [Fact]
    public void Reroll_OnlyForAHeroWithARerollEffect()
    {
        var group = Row(WithSkill(Henchmen(), "Increvable", EffectKind.Reroll));
        var hero = Row(WithSkill(Hero(), "Rappel", EffectKind.Reminder));
        var vm = Open([group, hero]);

        vm.PrepareInjuryStep(group);
        vm.PrepareInjuryStep(hero);

        Assert.Empty(group.InjuryEffectActions);
        Assert.Empty(hero.InjuryEffectActions);
    }
}

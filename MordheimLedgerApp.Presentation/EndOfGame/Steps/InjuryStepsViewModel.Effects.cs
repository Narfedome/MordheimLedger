using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Effects;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Relance d'une Blessure grave (Increvable), derrière un bouton sur la carte du Héros.</summary>
public sealed partial class InjuryStepsViewModel
{
    /// <summary>À l'entrée de la carte Blessure de ce guerrier : ses relances, construites une seule fois pour qu'un retour en arrière
    /// garde celle qui a été utilisée.</summary>
    public void PrepareInjuryStep(WarriorOutcomeRow row)
    {
        if (row.HasPreparedInjuryEffects || !row.Warrior.IsHero) return;
        row.HasPreparedInjuryEffects = true;
        foreach (var effect in RuleEffectResolver.For(EffectMoment.SeriousInjuryRoll, _roster.SubjectFor(row)).Where(e => e.Effect.Kind == EffectKind.Reroll))
            row.InjuryEffectActions.Add(new EffectActionRow(effect, Loc["EffectRerollRollDescription"], Loc["EffectRerollAction"],
                Loc["EffectUndoReroll"], Loc, act => RerollInjuryAsync(row, act), undo => UndoInjuryReroll(row, undo)));
        row.NotifyInjuryEffectsChanged();
    }

    private async Task RerollInjuryAsync(WarriorOutcomeRow row, EffectActionRow action)
    {
        if (!int.TryParse(row.ManualRoll, out _))
        {
            await Dialogs.ShowInfoAsync(action.Title, Loc["EffectRollFirst"]);
            return;
        }
        action.Previous = row.ManualRoll;
        var reroll = $"{Random.Shared.Next(1, 7)}{Random.Shared.Next(1, 7)}";
        row.ManualRoll = reroll;
        action.DoneText = string.Format(Loc["EffectRerollDoneFormat"], action.Previous, reroll);
        action.IsDone = true;
    }

    private static void UndoInjuryReroll(WarriorOutcomeRow row, EffectActionRow action)
    {
        if (action.Previous is string previous) row.ManualRoll = previous;
        action.Previous = null;
        action.IsDone = false;
    }
}

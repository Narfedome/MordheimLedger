using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Effects;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Effets de compétences et d'objets que la page prépare encore à l'entrée d'une étape : relance d'une Blessure
/// grave (Increvable). L'Exploration et le Commerce préparent les leurs dans leur groupe. Règle :
/// Core.Rules.RuleEffectResolver.</summary>
public partial class EndOfGamePageViewModel
{
    // --- Sujets : un guerrier tel que Core le voit à cet instant du wizard -------------------------------

    private EffectSubject SubjectFor(WarriorOutcomeRow row) => new(
        row.Warrior,
        row.IsSpellcaster,
        row.IsOutOfAction,
        row.IsDead,
        string.IsNullOrEmpty(_warbandArchetypeOfficialId) ? null : _warbandArchetypeOfficialId,
        _warriorArchetypesByOfficialId.FirstOrDefault(kv => kv.Value.Id == row.Warrior.WarriorArchetypeId).Key);

    /// <summary>Appelée à chaque changement d'étape : construit les lignes de l'étape qui s'ouvre, une seule
    /// fois (revenir en arrière garde ce que le joueur a coché ou utilisé).</summary>
    private void PrepareEffectsForCurrentStep()
    {
        switch (Current.Kind)
        {
            case StepKind.Injury when CurrentInjuryWarrior is { } row:
                PrepareInjuryEffects(row);
                break;
            case StepKind.ExplorationRoll:
                Exploration.PrepareRollStep();
                break;
            case StepKind.RareItems:
                Trading.PrepareRareItemsStep();
                break;
            case StepKind.RareItemPurchase or StepKind.EquipmentTrading or StepKind.RecruitHeroDetail or StepKind.RecruitHenchmenEquipment:
                Trading.PrepareHaggle();
                break;
            case StepKind.EquipmentReallocation:
                _ = Services.UiErrors.RunAsync(Trading.PrepareReallocationAsync, nameof(Trading.PrepareReallocationAsync));
                break;
        }
    }

    // --- Blessure grave : relance (Increvable) ------------------------------------------------------------

    private void PrepareInjuryEffects(WarriorOutcomeRow row)
    {
        if (row.HasPreparedInjuryEffects || !row.Warrior.IsHero) return;
        row.HasPreparedInjuryEffects = true;
        foreach (var effect in RuleEffectResolver.For(EffectMoment.SeriousInjuryRoll, SubjectFor(row)).Where(e => e.Effect.Kind == EffectKind.Reroll))
            row.InjuryEffectActions.Add(new EffectActionRow(effect, Loc["EffectRerollRollDescription"], Loc["EffectRerollAction"],
                Loc["EffectUndoReroll"], Loc, act => RerollInjuryAsync(row, act), undo => UndoInjuryReroll(row, undo)));
        row.NotifyInjuryEffectsChanged();
    }

    private async Task RerollInjuryAsync(WarriorOutcomeRow row, EffectActionRow action)
    {
        if (!int.TryParse(row.ManualRoll, out _))
        {
            await ShowInfoAsync(action.Title, Loc["EffectRollFirst"]);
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

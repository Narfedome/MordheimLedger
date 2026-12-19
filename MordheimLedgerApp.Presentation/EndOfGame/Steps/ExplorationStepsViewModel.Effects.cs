using System.Collections.ObjectModel;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Effects;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Effets de compétences et d'objets au jet d'Exploration (canevas « Effets de compétences ») : dés en plus
/// pré-cochés, relance ou ajustement d'un dé, rappels. Core dit qui a quel effet (RuleEffectResolver) ; ce fichier
/// construit les lignes à l'entrée de l'étape et additionne ce que le joueur a laissé coché.</summary>
public sealed partial class ExplorationStepsViewModel
{
    public ObservableCollection<EffectToggle> ExplorationDiceToggles { get; } = new();
    public ObservableCollection<EffectActionRow> ExplorationDieActions { get; } = new();
    public ObservableCollection<EffectReminder> ExplorationReminders { get; } = new();

    public bool HasExplorationDiceToggles => ExplorationDiceToggles.Count > 0;
    public bool HasExplorationDieActions => ExplorationDieActions.Count > 0;
    public bool HasExplorationReminders => ExplorationReminders.Count > 0;

    private bool _explorationEffectsPrepared;
    private string? _explorationEffectsSignature;

    /// <summary>Guerriers dont les effets comptent encore : un tué n'en propose plus (un hors de combat, si : sa condition
    /// dira s'il en profite).</summary>
    private IEnumerable<WarriorOutcomeRow> LivingRows => _rows.Where(r => !r.IsDead && !r.IsFullyDismissed);

    /// <summary>État dont dépendent les conditions (hors de combat, tué) : revenir en arrière et le changer reconstruit les
    /// lignes, sinon elles garderaient l'ancienne condition.</summary>
    private string SubjectStateSignature => string.Join(",", _rows.Select(r => $"{r.Warrior.Id}:{r.IsOutOfAction}:{r.IsDead}:{r.IsFullyDismissed}"));

    /// <summary>Dés en plus cochés - avant la première ouverture de l'étape, ce que les objets portés accordent, pour que le
    /// nombre de dés affiché ailleurs ne bouge pas.</summary>
    private int ExplorationBonusDice => _explorationEffectsPrepared
        ? ExplorationDiceToggles.Where(t => t.IsOn).Sum(t => t.Amount)
        : ExplorationDiceBonus.EffectiveBonusDice(_rows.Where(r => !r.IsOutOfAction).Select(r => r.Warrior));

    private string ExtraDieText(int count) =>
        count == 1 ? Loc["EffectExtraDieOne"] : string.Format(Loc["EffectExtraDieMany"], count);

    private void PrepareExplorationEffects()
    {
        var signature = SubjectStateSignature;
        if (_explorationEffectsPrepared && signature == _explorationEffectsSignature) return;
        _explorationEffectsPrepared = true;
        _explorationEffectsSignature = signature;
        // Un bonus déjà vu garde sa case, sauf si sa condition a changé entre-temps : elle reprend alors l'état par défaut.
        var previousOn = ExplorationDiceToggles.ToDictionary(t => t.Effect.Key, t => (t.IsOn, t.Effect.ConditionMet));
        ExplorationDiceToggles.Clear();
        ExplorationDieActions.Clear();
        ExplorationReminders.Clear();

        var effects = RuleEffectResolver.For(EffectMoment.ExplorationRoll, LivingRows.Select(Roster.SubjectFor));
        foreach (var effect in effects.Where(e => e.Effect.Kind == EffectKind.ExtraDie))
        {
            var count = EffectValues.ParseCount(effect.Effect.Value);
            var toggle = new EffectToggle(effect, count, ExtraDieText(count), Loc);
            if (previousOn.TryGetValue(effect.Key, out var was) && was.ConditionMet == effect.ConditionMet) toggle.IsOn = was.IsOn;
            toggle.Changed += () =>
            {
                OnPropertyChanged(nameof(ExplorationDiceCount));
                SyncExplorationDice();
            };
            ExplorationDiceToggles.Add(toggle);
        }
        foreach (var effect in effects.Where(e => e.Effect.Kind == EffectKind.Reroll))
            ExplorationDieActions.Add(new EffectActionRow(effect, Loc["EffectRerollDieDescription"], Loc["EffectRerollAction"],
                Loc["EffectUndo"], Loc, RerollExplorationDieAsync, UndoExplorationDie));
        foreach (var effect in effects.Where(e => e.Effect.Kind == EffectKind.AdjustDie))
            ExplorationDieActions.Add(new EffectActionRow(effect,
                string.Format(Loc["EffectAdjustDieDescription"], EffectValues.ParseCount(effect.Effect.Value)), Loc["EffectAdjustAction"],
                Loc["EffectUndo"], Loc, AdjustExplorationDieAsync, UndoExplorationDie));
        foreach (var effect in effects.Where(EffectTexts.IsReminder))
            ExplorationReminders.Add(EffectReminder.From(effect, Loc));

        OnPropertyChanged(nameof(HasExplorationDiceToggles));
        OnPropertyChanged(nameof(HasExplorationDieActions));
        OnPropertyChanged(nameof(HasExplorationReminders));
        OnPropertyChanged(nameof(ExplorationDiceCount));
    }

    private sealed record DieChange(ExplorationDieEntry Die, string PreviousRoll);

    private async Task<bool> RequireRolledDiceAsync(EffectActionRow action)
    {
        if (ExplorationDice.Count > 0 && ExplorationDice.All(d => d.Value is not null)) return true;
        await Dialogs.ShowInfoAsync(action.Title, Loc["EffectRollDiceFirst"]);
        return false;
    }

    private async Task RerollExplorationDieAsync(EffectActionRow action)
    {
        if (!await RequireRolledDiceAsync(action)) return;
        var dice = ExplorationDice.ToList();
        var index = await Dialogs.ShowActionSheetAsync(Loc["EffectPickDieTitle"],
            dice.Select(d => string.Format(Loc["EffectDieOption"], d.Index, d.Value)).ToArray());
        if (index < 0 || index >= dice.Count) return;

        var die = dice[index];
        var previous = die.ManualRoll;
        die.ManualRoll = Random.Shared.Next(1, 7).ToString();
        ApplyDieChange(action, die, previous);
    }

    private async Task AdjustExplorationDieAsync(EffectActionRow action)
    {
        if (!await RequireRolledDiceAsync(action)) return;
        var amount = EffectValues.ParseCount(action.Effect.Effect.Value);
        var options = ExplorationDice
            .SelectMany(d => new[] { -amount, amount }.Select(delta => (Die: d, Value: EffectValues.AdjustDie(d.Value!.Value, delta))))
            .Where(o => o.Value != o.Die.Value)
            .ToList();
        var index = await Dialogs.ShowActionSheetAsync(Loc["EffectPickDieTitle"],
            options.Select(o => string.Format(Loc["EffectDieChangeFormat"], o.Die.Index, o.Die.Value, o.Value)).ToArray());
        if (index < 0 || index >= options.Count) return;

        var (die, value) = options[index];
        var previous = die.ManualRoll;
        die.ManualRoll = value.ToString();
        ApplyDieChange(action, die, previous);
    }

    private void ApplyDieChange(EffectActionRow action, ExplorationDieEntry die, string previous)
    {
        action.Previous = new DieChange(die, previous);
        action.DoneText = string.Format(Loc["EffectDieChangeFormat"], die.Index, previous, die.ManualRoll);
        action.IsDone = true;
    }

    private static void UndoExplorationDie(EffectActionRow action)
    {
        if (action.Previous is DieChange change) change.Die.ManualRoll = change.PreviousRoll;
        action.Previous = null;
        action.IsDone = false;
    }
}

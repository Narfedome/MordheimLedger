using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Presentation.EndOfGame.Warriors;

/// <summary>Ce qu'une ligne de guerrier publie dans le brouillon, comme l'écriture des issues de guerriers
/// (InjuryStepsViewModel.ApplyWarriorOutcomesAsync) : statut et effectif après les Blessures, XP de la bataille, puis
/// les morts décidées plus tard (Fosse de l'Exploration, duel d'« Une Poignée d'Or »), qui retirent cette XP.</summary>
public static class WarriorOutcomeContributions
{
    public static IReadOnlyList<IDraftContributor> For(WarriorOutcomeRow row) =>
    [
        new DelegateDraftContributor(DraftStage.AfterInjuries, draft => draft.UpdateWarrior(row.Warrior.Id, w => AfterInjuries(row, w))),
        new DelegateDraftContributor(DraftStage.AfterExperience, draft => draft.UpdateWarrior(row.Warrior.Id, w => AfterExperience(row, w))),
        new DelegateDraftContributor(DraftStage.Final, draft => draft.UpdateWarrior(row.Warrior.Id, w => Final(row, w))),
    ];

    private static WarriorDraft AfterInjuries(WarriorOutcomeRow row, WarriorDraft warrior) =>
        row.IsDeadFromInjuries
            ? warrior with { Status = WarriorStatus.Dead }
            : warrior with { Status = StatusAfterInjuryEffects(row), HeadCount = row.HeadCount - row.FigureDeathCount };

    private static WarriorDraft AfterExperience(WarriorOutcomeRow row, WarriorDraft warrior) =>
        warrior with { Experience = warrior.Experience + (row.IsDeadFromInjuries ? 0 : row.ExperienceGained) + row.SeriousInjuryBonusExperience };

    /// <summary>Mort plus tardive : l'XP de la bataille n'est pas écrite (l'écriture teste IsDead). Le statut Mort du
    /// dévoré vient d'ici (PostBattleSequenceService.ApplySicknessAsync) ; celui du duel perdu, des Mercenaires.</summary>
    private static WarriorDraft Final(WarriorOutcomeRow row, WarriorDraft warrior)
    {
        if (row.IsDeadFromInjuries) return warrior;
        if (row.IsKilledByExploration) warrior = warrior with { Status = WarriorStatus.Dead };
        return row.IsKilledByExploration || row.IsKilledInDuel
            ? warrior with { Experience = warrior.Experience - row.ExperienceGained }
            : warrior;
    }

    /// <summary>Statut d'un guerrier qui survit à ses Blessures : Malade ou Retraité par chaque effet de la table
    /// (InjuryStatusRules), dans l'ordre des jets de l'écriture (jet principal, relance d'un combat de gladiateur perdu,
    /// sous-jets « Blessures multiples » et leur relance), le dernier l'emportant. Le second œil perdu, déjà borgne ou
    /// dans la même partie, force la retraite.</summary>
    private static WarriorStatus StatusAfterInjuryEffects(WarriorOutcomeRow row)
    {
        var status = row.Status;
        var blinded = InjuryStatusRules.HasLostAnEye(row.Warrior.Injuries);

        void Apply(SeriousInjuryOutcome? outcome, string manualRoll)
        {
            if (outcome is not null && InjuryStatusRules.StatusImposedBy(outcome.Kind) is { } imposed) status = imposed;
            if (int.TryParse(manualRoll, out var roll) && InjuryStatusRules.LosesAnEye(roll)) blinded = true;
        }

        // Relance du jet principal : l'écriture lit le seul jet, sans sous-jet de branche ; celle d'un sous-jet, l'effet
        // complet (EffectOutcome).
        void ApplyPitFightReroll(bool shown, bool won, IEnumerable<InjurySubRollEntry> reroll, bool withBranch)
        {
            if (!shown || won) return;
            if (reroll.FirstOrDefault() is not { } entry) return;
            Apply(withBranch ? EffectOutcome(entry, blinded) : RollOutcome(entry.InjuryResultText, entry.ManualRoll, blinded), entry.ManualRoll);
        }

        if (!string.IsNullOrWhiteSpace(row.InjuryResultText))
            Apply(row.ShowInjuryBranchSubRoll ? row.InjuryBranchOutcome : RollOutcome(row.InjuryResultText, row.ManualRoll, blinded), row.ManualRoll);
        ApplyPitFightReroll(row.ShowSoldToThePits, row.WonPitFight, row.SoldToPitsRerollRoll, withBranch: false);
        foreach (var sub in row.MultipleInjuryRolls)
        {
            Apply(EffectOutcome(sub, blinded), sub.ManualRoll);
            ApplyPitFightReroll(sub.ShowSoldToThePits, sub.WonPitFight, sub.SoldToPitsRerollRoll, withBranch: true);
        }
        return status;
    }

    /// <summary>Effet de la table que l'écriture applique pour un sous-jet (ApplyInjuryRollCoreAsync) : la branche si
    /// elle est demandée, sinon le jet ; null tant que le jet n'est pas résolu.</summary>
    private static SeriousInjuryOutcome? EffectOutcome(InjurySubRollEntry entry, bool alreadyBlindedInOneEye) =>
        string.IsNullOrWhiteSpace(entry.InjuryResultText) ? null
        : entry.ShowInjuryBranchSubRoll ? entry.InjuryBranchOutcome
        : RollOutcome(entry.InjuryResultText, entry.ManualRoll, alreadyBlindedInOneEye);

    private static SeriousInjuryOutcome? RollOutcome(string resultText, string manualRoll, bool alreadyBlindedInOneEye) =>
        !string.IsNullOrWhiteSpace(resultText) && int.TryParse(manualRoll, out var roll)
        && SeriousInjuryEffectTable.TryGetOutcome(roll, alreadyBlindedInOneEye, out var outcome) ? outcome : null;
}

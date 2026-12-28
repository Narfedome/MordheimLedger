using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;

/// <summary>Écriture des Blessures de la Fin de partie, pour l'étape WarriorOutcomes d'InjuryStepsViewModel : ce que
/// InjuryDraftProjection projette dans le brouillon, dans le même ordre, et les phrases d'Historique.</summary>
public sealed class InjuryWriter(IInjuryService injuries, ILocalizer loc)
{
    /// <summary>Écrit les Blessures d'un guerrier (InjuryService, Core, testé) : statut, jet principal, Rancune,
    /// Capturé, combat de gladiateur, sous-jets « Blessures multiples », morts par figurine, dans l'ordre des
    /// jets, avec leurs phrases d'Historique. Renvoie vrai si le guerrier a changé.</summary>
    public async Task<bool> ApplyAsync(Warband warband, WarriorOutcomeRow row, SaveContext context)
    {
        var warrior = row.Warrior;
        var sentences = context.Sentences;
        var changed = false;
        // Œil crevé (31) : le second force la retraite ; suivi au fil des jets de CE guerrier.
        var alreadyBlindedInOneEye = InjuryStatusRules.HasLostAnEye(warrior.Injuries);

        Task<Injury> ResolveAsync(int roll, string fallbackText, int? branchSubRoll = null) =>
            injuries.ResolveInjuryAsync(roll, warrior.IsHero, fallbackText, context.Language, branchSubRoll);

        SeriousInjuryOutcome? WithDeepWound(SeriousInjuryOutcome? outcome, string deepWoundSubRoll) =>
            outcome?.Kind == SeriousInjuryEffectKind.MissGamesRollD3
                ? outcome with { Value = int.TryParse(deepWoundSubRoll, out var d3) ? d3 : SeriousInjuryEffectTable.RollD3() }
                : outcome;

        // Un jet D66 complet (catalogue, effet, branche, Rancune) : chaque sous-jet « Blessures multiples » et la relance
        // d'un combat de gladiateur perdu sur un sous-jet. Mort, Capturé et Fosses restent à l'appelant.
        async Task<bool> ApplyInjuryRollCoreAsync(InjurySubRollEntry entry)
        {
            if (string.IsNullOrWhiteSpace(entry.InjuryResultText)) return false;

            var hasRoll = int.TryParse(entry.ManualRoll, out var roll);
            int? branch = entry.ShowInjuryBranchSubRoll && int.TryParse(entry.InjuryBranchSubRoll, out var branchRoll) ? branchRoll : null;
            var outcome = WithDeepWound(entry.ShowInjuryBranchSubRoll
                ? entry.InjuryBranchOutcome
                : hasRoll && SeriousInjuryEffectTable.TryGetOutcome(roll, alreadyBlindedInOneEye, out var o) ? o : null, entry.DeepWoundSubRoll);

            var injury = await ResolveAsync(hasRoll ? roll : -1, entry.ResolvedInjuryText, branch);
            var entryChanged = await injuries.RecordInjuryAsync(warrior, injury, outcome);
            // Relance d'un combat de gladiateur perdu : pas une nouvelle mise hors de combat, phrase dédiée.
            sentences.Add(string.Format(loc[entry.IsPitFightReroll ? "HistorySoldToPitsRerollSentence" : "HistoryInjurySentence"],
                warrior.Name, entry.ResolvedInjuryText));

            // Mort sur un sous-jet précédent : il le reste, sa retraite n'est pas annoncée.
            if (outcome?.Kind == SeriousInjuryEffectKind.ForcedRetirement && warrior.Status != WarriorStatus.Dead)
                sentences.Add(string.Format(loc["HistoryForcedRetirementSentence"], warrior.Name));
            if (hasRoll && InjuryStatusRules.LosesAnEye(roll)) alreadyBlindedInOneEye = true;

            if (entry.HasHatredTarget) await AddHatredAsync(entry.HatredTargetWarbandArchetypeId, entry.HatredTargetFreeText, entry.HatredTargetDisplayName);
            return entryChanged;
        }

        async Task AddHatredAsync(int? archetypeId, string? freeText, string displayName)
        {
            await injuries.AddHatredAsync(warrior, archetypeId, freeText);
            sentences.Add(string.Format(loc["HistoryInjurySentence"], warrior.Name, string.Format(loc["WarriorsHatredChipFormat"], displayName)));
        }

        async Task CaptureAsync(bool isRansomed, string ransomAmount)
        {
            if (isRansomed && int.TryParse(ransomAmount, out var ransom))
            {
                await injuries.CaptureAsync(warband, warrior, ransom);
                sentences.Add(string.Format(loc["HistoryCapturedRansomedSentence"], warrior.Name, ransom));
            }
            else
            {
                await injuries.CaptureAsync(warband, warrior, null);
                sentences.Add(string.Format(loc["HistoryCapturedLostSentence"], warrior.Name));
            }
        }

        // Combat de gladiateur perdu, relance saisie : mort, Capturé, sinon sans armure ni armes.
        async Task AfterPitFightRerollAsync(InjurySubRollEntry reroll)
        {
            if (reroll.IsDeath)
            {
                warrior.Status = WarriorStatus.Dead;
                sentences.Add(string.Format(loc["HistoryDeathSentence"], warrior.Name));
            }
            else if (reroll.ShowCapturedChoice)
            {
                await CaptureAsync(reroll.IsRansomed, reroll.RansomAmount);
            }
            else
            {
                await injuries.LosePitFightAsync(warrior);
                sentences.Add(string.Format(loc["HistorySoldToPitsLostSentence"], warrior.Name));
            }
        }

        void WinPitFight()
        {
            injuries.WinPitFight(warband, warrior);
            sentences.Add(string.Format(loc["HistorySoldToPitsWonSentence"], warrior.Name));
        }

        // Vendu aux Fosses (65) sur un sous-jet : même issue que sur le jet principal, avec une relance complète.
        async Task<bool> ApplyPitFightEntryAsync(InjurySubRollEntry entry)
        {
            if (entry.WonPitFight)
            {
                WinPitFight();
                return true;
            }
            if (entry.SoldToPitsRerollRoll.FirstOrDefault() is not { } reroll || string.IsNullOrWhiteSpace(reroll.InjuryResultText))
                return false;

            await ApplyInjuryRollCoreAsync(reroll);
            await AfterPitFightRerollAsync(reroll);
            return true;
        }

        if (row.Status != warrior.Status)
        {
            warrior.Status = row.Status;
            changed = true;
            if (warrior.Status == WarriorStatus.Dead)
                sentences.Add(string.Format(loc["HistoryDeathSentence"], warrior.Name));
        }

        if (!string.IsNullOrWhiteSpace(row.InjuryResultText))
        {
            var hasMainRoll = int.TryParse(row.ManualRoll, out var mainRoll);
            int? branchSubRoll = row.ShowInjuryBranchSubRoll && int.TryParse(row.InjuryBranchSubRoll, out var branchRoll) ? branchRoll : null;

            // Palier 1 (SeriousInjuryEffectTable) : un résultat hors Palier 1 reste un texte de référence. Blessure profonde
            // (35) : le 1D3 saisi par le joueur.
            var outcome = WithDeepWound(row.ShowInjuryBranchSubRoll
                ? row.InjuryBranchOutcome
                : hasMainRoll && SeriousInjuryEffectTable.TryGetOutcome(mainRoll, alreadyBlindedInOneEye, out var mainOutcome) ? mainOutcome : null,
                row.DeepWoundSubRoll);

            var injury = await ResolveAsync(hasMainRoll ? mainRoll : -1, row.ResolvedInjuryText, branchSubRoll);
            changed |= await injuries.RecordInjuryAsync(warrior, injury, outcome);
            sentences.Add(string.Format(loc["HistoryInjurySentence"], warrior.Name, row.ResolvedInjuryText));
            if (outcome?.Kind == SeriousInjuryEffectKind.ForcedRetirement)
                sentences.Add(string.Format(loc["HistoryForcedRetirementSentence"], warrior.Name));
            if (hasMainRoll && InjuryStatusRules.LosesAnEye(mainRoll)) alreadyBlindedInOneEye = true;
        }

        // Rancune (56) : une WarriorHatred (une bande du catalogue ou un texte libre), pas une blessure de plus.
        if (row.HasHatredTarget) await AddHatredAsync(row.HatredTargetWarbandArchetypeId, row.HatredTargetFreeText, row.HatredTargetDisplayName);

        // Capturé (61) : racheté, il revient avec son équipement ; sinon perdu pour de bon (le capteur n'est pas modélisé).
        if (row.ShowCapturedChoice)
        {
            await CaptureAsync(row.IsRansomed, row.RansomAmount);
            changed = true;
        }

        // Vendu aux Fosses (65), jet principal : la relance est le seul jet, sans sous-jet de branche.
        if (row.ShowSoldToThePits)
        {
            if (row.WonPitFight)
            {
                WinPitFight();
                changed = true;
            }
            else if (row.SoldToPitsRerollRoll.FirstOrDefault() is { } reroll && !string.IsNullOrWhiteSpace(reroll.InjuryResultText))
            {
                var hasRerollRoll = int.TryParse(reroll.ManualRoll, out var rerollRoll);
                var rerollOutcome = WithDeepWound(
                    hasRerollRoll && SeriousInjuryEffectTable.TryGetOutcome(rerollRoll, alreadyBlindedInOneEye, out var rerollO) ? rerollO : null,
                    reroll.DeepWoundSubRoll);

                var rerollInjury = await ResolveAsync(hasRerollRoll ? rerollRoll : -1, reroll.InjuryResultText);
                changed |= await injuries.RecordInjuryAsync(warrior, rerollInjury, rerollOutcome);
                // Pas une nouvelle mise hors de combat : la phrase de la relance, comme sur un sous-jet.
                sentences.Add(string.Format(loc["HistorySoldToPitsRerollSentence"], warrior.Name, reroll.InjuryResultText));
                if (hasRerollRoll && InjuryStatusRules.LosesAnEye(rerollRoll)) alreadyBlindedInOneEye = true;

                await AfterPitFightRerollAsync(reroll);
                changed = true;
            }
        }

        // « Blessures multiples » (16/21) : chaque sous-jet est résolu comme un jet complet (2026-09-04) ; un sous-jet qui
        // retombe sur 16/21 n'explose pas en sous-sous-jets.
        foreach (var sub in row.MultipleInjuryRolls)
        {
            if (string.IsNullOrWhiteSpace(sub.InjuryResultText)) continue;

            changed |= await ApplyInjuryRollCoreAsync(sub);
            if (sub.IsDeath)
            {
                warrior.Status = WarriorStatus.Dead;
                sentences.Add(string.Format(loc["HistoryDeathSentence"], warrior.Name));
                changed = true;
            }
            else if (sub.ShowCapturedChoice)
            {
                await CaptureAsync(sub.IsRansomed, sub.RansomAmount);
                changed = true;
            }
            else if (sub.ShowSoldToThePits)
            {
                changed |= await ApplyPitFightEntryAsync(sub);
            }
        }

        // Un jet D6 par figurine hors de combat d'un groupe d'Hommes de main : les morts sortent de l'effectif, le groupe
        // n'est Mort que s'il est anéanti.
        if (row.FigureInjuryRolls.Count > 0)
        {
            var deaths = row.FigureInjuryRolls.Count(f => !string.IsNullOrWhiteSpace(f.InjuryResultText) && f.IsDeath);
            var wiped = InjuryService.RemoveDeadFigures(warrior, deaths);
            if (deaths > 0)
            {
                changed = true;
                sentences.Add(wiped
                    ? string.Format(loc["HistoryHenchmanWipedSentence"], warrior.Name)
                    : string.Format(loc["HistoryHenchmanDeathSentence"], warrior.Name, deaths, warrior.HeadCount));
            }
        }

        return changed;
    }
}

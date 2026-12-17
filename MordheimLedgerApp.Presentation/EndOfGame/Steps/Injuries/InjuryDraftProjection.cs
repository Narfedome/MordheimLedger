using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;

/// <summary>Ce que les Blessures d'un Héros changent de lui dans le brouillon, en plus du statut et de l'effectif (posés
/// par la ligne, WarriorOutcomeContributions) et de l'XP de Survie miraculeuse (AfterExperience) : blessures gagnées,
/// pénalités de caractéristique, équipement perdu, XP d'un combat de gladiateur gagné ou d'une relance tombée sur 66.
/// Même parcours que l'écriture (InjuryStepsViewModel.ApplyInjuriesAsync) : jet principal, Capturé, combat de gladiateur
/// et sa relance (sans sous-jet de branche), puis chaque sous-jet « Blessures multiples » (avec sa branche) et sa relance.
/// Un groupe d'Hommes de main ne reçoit aucune puce (InjuryService.RemoveDeadFigures).</summary>
public static class InjuryDraftProjection
{
    public static WarriorDraft Apply(WarriorOutcomeRow row, WarriorDraft warrior, IReadOnlyList<Injury> catalog)
    {
        if (!row.Warrior.IsHero) return warrior;
        var walk = new Walk(warrior, catalog, InjuryStatusRules.HasLostAnEye(row.Warrior.Injuries));

        if (!string.IsNullOrWhiteSpace(row.InjuryResultText))
        {
            var hasRoll = int.TryParse(row.ManualRoll, out var roll);
            var outcome = row.ShowInjuryBranchSubRoll ? row.InjuryBranchOutcome : walk.RollOutcome(hasRoll, roll);
            walk.Record(hasRoll, roll, BranchOf(row.ShowInjuryBranchSubRoll, row.InjuryBranchSubRoll), row.ResolvedInjuryText, outcome);
        }

        if (row.ShowCapturedChoice && !IsRansomed(row.IsRansomed, row.RansomAmount)) walk.Strip();

        if (row.ShowSoldToThePits)
        {
            if (row.WonPitFight) walk.WinPitFight();
            else if (Resolved(row.SoldToPitsRerollRoll) is { } reroll)
            {
                // Relance du jet principal : le seul jet, sans sous-jet de branche, comme l'écriture.
                var hasRoll = int.TryParse(reroll.ManualRoll, out var roll);
                walk.Record(hasRoll, roll, null, reroll.InjuryResultText, walk.RollOutcome(hasRoll, roll), countsExperience: true);
                walk.AfterPitFightReroll(reroll);
            }
        }

        foreach (var sub in row.MultipleInjuryRolls.Where(s => !string.IsNullOrWhiteSpace(s.InjuryResultText)))
        {
            walk.RecordEntry(sub, countsExperience: false);
            if (sub.IsDeath) continue;
            if (sub.ShowCapturedChoice)
            {
                if (!IsRansomed(sub.IsRansomed, sub.RansomAmount)) walk.Strip();
            }
            else if (sub.ShowSoldToThePits)
            {
                if (sub.WonPitFight) walk.WinPitFight();
                else if (Resolved(sub.SoldToPitsRerollRoll) is { } reroll)
                {
                    walk.RecordEntry(reroll, countsExperience: true);
                    walk.AfterPitFightReroll(reroll);
                }
            }
        }
        return walk.Warrior;
    }

    private static InjurySubRollEntry? Resolved(IEnumerable<InjurySubRollEntry> reroll) =>
        reroll.FirstOrDefault() is { } entry && !string.IsNullOrWhiteSpace(entry.InjuryResultText) ? entry : null;

    private static bool IsRansomed(bool isRansomed, string amount) => isRansomed && int.TryParse(amount, out _);

    private static int? BranchOf(bool shown, string subRoll) => shown && int.TryParse(subRoll, out var branch) ? branch : null;

    /// <summary>Le guerrier projeté au fil des jets, et l'œil déjà perdu (le second force la retraite).</summary>
    private sealed class Walk(WarriorDraft warrior, IReadOnlyList<Injury> catalog, bool blinded)
    {
        public WarriorDraft Warrior { get; private set; } = warrior;

        private bool _blinded = blinded;

        public SeriousInjuryOutcome? RollOutcome(bool hasRoll, int roll) =>
            hasRoll && SeriousInjuryEffectTable.TryGetOutcome(roll, _blinded, out var outcome) ? outcome : null;

        /// <summary>Un sous-jet complet (ApplyInjuryRollCoreAsync de l'écriture) : sa branche s'il en demande une.</summary>
        public void RecordEntry(InjurySubRollEntry entry, bool countsExperience)
        {
            var hasRoll = int.TryParse(entry.ManualRoll, out var roll);
            var outcome = entry.ShowInjuryBranchSubRoll ? entry.InjuryBranchOutcome : RollOutcome(hasRoll, roll);
            Record(hasRoll, roll, BranchOf(entry.ShowInjuryBranchSubRoll, entry.InjuryBranchSubRoll), entry.ResolvedInjuryText, outcome,
                countsExperience);
        }

        /// <summary>La blessure du catalogue pour ce jet (ou, hors table, celle de ce nom : une blessure créée à
        /// l'enregistrement n'a pas encore d'id et n'est pas projetée), puis son effet. L'XP de Survie miraculeuse du jet
        /// principal et des sous-jets est déjà dans AfterExperience : seule celle d'une relance compte ici.</summary>
        public void Record(bool hasRoll, int roll, int? branch, string fallbackText, SeriousInjuryOutcome? outcome, bool countsExperience = false)
        {
            var injury = (hasRoll ? InjuryCatalogLookup.Find(catalog, InjuryCategory.Hero, roll, branch) : null)
                ?? catalog.FirstOrDefault(i => i.Category == InjuryCategory.Hero && i.Name == fallbackText);
            if (injury is not null) Warrior = Warrior with { InjuryIds = [.. Warrior.InjuryIds, injury.Id] };

            switch (outcome?.Kind)
            {
                case SeriousInjuryEffectKind.CharacteristicPenalty when outcome.Field is { } field:
                    Warrior = Warrior with { Profile = Warrior.Profile.With(field, -1) };
                    break;
                case SeriousInjuryEffectKind.LoseAllEquipment:
                    Strip();
                    break;
                case SeriousInjuryEffectKind.GainExperience when countsExperience:
                    Warrior = Warrior with { Experience = Warrior.Experience + 1 };
                    break;
            }
            if (hasRoll && InjuryStatusRules.LosesAnEye(roll)) _blinded = true;
        }

        /// <summary>Combat de gladiateur perdu, relance saisie : mort, Capturé (racheté ou perdu), sinon sans armure ni
        /// armes.</summary>
        public void AfterPitFightReroll(InjurySubRollEntry reroll)
        {
            if (reroll.IsDeath) return;
            if (reroll.ShowCapturedChoice && IsRansomed(reroll.IsRansomed, reroll.RansomAmount)) return;
            Strip();
        }

        public void WinPitFight() => Warrior = Warrior with { Experience = Warrior.Experience + InjuryService.PitFightWinExperience };

        public void Strip() => Warrior = Warrior with { Equipment = [] };
    }
}

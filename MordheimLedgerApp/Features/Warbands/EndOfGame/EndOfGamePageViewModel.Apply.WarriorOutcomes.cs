using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Features.Warbands;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Pipeline de persistance de Fin de Partie (Apply*Async) - progression de chaque guerrier (ses blessures,
/// les captifs et la maladie sont écrits par InjuryStepsViewModel). Scindé depuis EndOfGamePageViewModel.Apply.cs (2026-09-23, retour utilisateur -
/// "on a un view model assez énorme est ce qu'on peut le découper") : pur déplacement de
/// méthode(s), aucun changement de comportement. Voir EndOfGamePageViewModel.cs's Finish() pour
/// l'ordre d'appel complet du pipeline.</summary>
public partial class EndOfGamePageViewModel
{
    /// <summary>Partie progression de l'écriture d'un guerrier (XP de la bataille, progressions, promotion), appelée par
    /// le groupe Blessures (InjuryStepsViewModel.ApplyProgressionAsync) juste avant ses Blessures, dans la même boucle,
    /// jusqu'à l'extraction de la Progression. Renvoie vrai si le guerrier a changé.</summary>
    private async Task<bool> ApplyProgressionAsync(WarriorOutcomeRow row, List<string> sentences)
    {
        var warrior = row.Warrior;
        var changed = false;

        // Un guerrier mort cette bataille (voir WarriorOutcomeRow.IsDead) ne gagne plus rien : XP ou jets de
        // Progression saisis AVANT qu'un retour à l'étape Blessure ne le fasse mourir sont ignorés.
        if (row.ExperienceGained != 0 && !row.IsDead)
        {
            warrior.Experience += row.ExperienceGained;
            sentences.Add(string.Format(Loc["HistoryXpSentence"], warrior.Name, row.ExperienceGained));
            changed = true;
        }

        // Applique un résultat Compétence/Sort/Caractéristique déjà résolu à target - factorisé en
        // méthode locale (2026-08-24) car réutilisé pour 3 cibles distinctes : le guerrier lui-même
        // (AdvanceRolls/ExplorationAdvanceRolls ci-dessous), le nouveau Héros d'une promotion
        // (AdvanceRollEntry.NestedHeroRoll) et le reste du groupe source (NestedHenchmanRoll) - voir
        // le bloc Promotion plus bas. N'appelle jamais SaveWarriorAsync elle-même : c'est à
        // l'appelant de sauvegarder target une fois tous ses résultats appliqués (le guerrier
        // principal via `changed`/le flux existant plus bas, le nouveau Héros/le reste du groupe
        // explicitement dans le bloc Promotion).
        async Task ApplyResolvedAdvanceAsync(Warrior target, AdvanceRollEntry advance)
        {
            var text = AdvanceText(advance);
            sentences.Add(string.Format(Loc["HistoryAdvanceSentence"], target.Name, text));
            await Advancement.ApplyAdvanceAsync(target, ToAdvanceResult(advance));
        }

        // AdvanceRolls (palier franchi par l'XP de bataille normale) + ExplorationAdvanceRolls
        // (palier atteint uniquement grâce à l'XP accordée par la table d'Exploration - voir
        // WarriorOutcomeRow.ExplorationMilestoneCount) : même application pour les deux, aucune
        // distinction nécessaire une fois les jets faits.
        foreach (var advance in row.IsDead ? [] : row.AdvanceRolls.Concat(row.ExplorationAdvanceRolls))
        {
            if (string.IsNullOrWhiteSpace(advance.ResultText)) continue;

            // Mécanisé (2026-08-24) : un résultat "Compétence" attache une vraie Compétence OU (Héros
            // sorcier) un vrai Sort ; un résultat "Caractéristique" applique un vrai +1 sur le
            // Warrior, dans le respect du maximum racial et (Homme de main) de "jamais deux fois" -
            // voir Core.Rules.CharacteristicIncreaseRules/AdvanceRollEntry.ResolvedField. Une
            // promotion (10-12, "Ce gars est doué") crée un vrai nouveau Héros - voir
            // EntityMapping.CloneAsPromotedHero - et applique son jet de Progression immédiat
            // (NestedHeroRoll) plus, si le groupe comptait plus d'un membre, celui du reste du
            // groupe (NestedHenchmanRoll).
            if (advance.IsPromotionResult && advance.PromotedWarriorPreview is { } promoted && advance.NestedHeroRoll is { } heroRoll)
            {
                // XP de la partie, copie de l'équipement du groupe, jet immédiat du Héros, modèle retiré du
                // groupe et jet du reste du groupe : AdvancementService (Core, couvert par des tests).
                // XP répartie par l'Exploration et paliers de Héros qu'elle lui fait franchir (ligne du promu,
                // voir EndOfGamePageViewModel.Promotion) : appliqués ici, le Héros n'existant en base qu'à partir
                // de maintenant.
                var remainderRoll = advance.NestedHenchmanRoll;
                var promotedRow = PromotedHeroRowFor(advance, promoted);
                await Advancement.PromoteHenchmanAsync(warrior, promoted, ToAdvanceResult(heroRoll),
                    remainderRoll is null ? null : ToAdvanceResult(remainderRoll),
                    promotedRow?.DistributedExplorationExperience ?? 0);
                sentences.Add(string.Format(Loc["HistoryPromotionSentence"], warrior.Name, promoted.Name));
                sentences.Add(string.Format(Loc["HistoryAdvanceSentence"], promoted.Name, AdvanceText(heroRoll)));
                if (remainderRoll is not null)
                    sentences.Add(string.Format(Loc["HistoryAdvanceSentence"], warrior.Name, AdvanceText(remainderRoll)));
                if (promotedRow is not null && promotedRow.HasExplorationMilestone)
                {
                    foreach (var explorationAdvance in promotedRow.ExplorationAdvanceRolls.Where(a => !string.IsNullOrWhiteSpace(a.ResultText)))
                        await ApplyResolvedAdvanceAsync(promoted, explorationAdvance);
                    await _warbandService.SaveWarriorAsync(promoted);
                }
                changed = true;
                continue;
            }

            await ApplyResolvedAdvanceAsync(warrior, advance);
            if (advance.ResolvedField is not null) changed = true;
            // Première progression du nouveau chef faite (sort au choix ou jet) : l'option disparaît (1.6).
            if (warrior.HasPendingSuccessorSpell)
            {
                warrior.HasPendingSuccessorSpell = false;
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>Application des progressions en base (Core, testée) - sans état, recréée à la demande.</summary>
    private IAdvancementService Advancement => _services.Advancement;

    private static AdvanceResult ToAdvanceResult(AdvanceRollEntry advance) =>
        new(advance.SelectedSkills.ToList(), advance.HasSpellSelected ? advance.SelectedSpell : null, advance.ResolvedField);

    /// <summary>Résultat d'un jet pour l'Historique (compétence, sort, caractéristique +1, sinon texte de la table).</summary>
    private string AdvanceText(AdvanceRollEntry advance) =>
        advance.SelectedSkills.Count > 0 ? string.Format(Loc["EndOfGameAdvanceSkillResultText"], advance.SelectedSkillsText)
        : advance.HasSpellSelected ? string.Format(Loc["EndOfGameAdvanceSpellResultText"], advance.SelectedSpell!.Name)
        : advance.ResolvedField is not null ? $"{advance.ResolvedFieldLabel} +1"
        : advance.ResultText;
}

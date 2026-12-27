using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Étapes de l'assistant, dans l'ordre de la séquence d'après-bataille du livre. Recalculées à chaque lecture : une étape
/// n'existe que s'il y a quelque chose à y décider, d'après les décisions du moment.</summary>
public static class WizardSteps
{
    /// <param name="warriors">Guerriers engagés dans la bataille.</param>
    public static List<WizardStep> Of(EndOfGameGroups groups, IReadOnlyList<WarriorOutcomeRow> warriors)
    {
        var (result, injuries, advances, exploration, trading, mercenaries, recruitment) = groups;
        var steps = new List<WizardStep>();
        Add(StepKind.Result);
        Add(StepKind.ScenarioRewards);

        // Une carte par guerrier hors de combat, suivie de chacun de ses combats de gladiateur, puis le bilan.
        Add(StepKind.OutOfAction);
        var pitFights = injuries.PitFights.ToList();
        var outOfAction = warriors.Where(w => w.IsOutOfAction).ToList();
        foreach (var warrior in outOfAction)
        {
            steps.Add(new WizardStep(StepKind.Injury, warrior));
            steps.AddRange(pitFights.Where(f => ReferenceEquals(f.Row, warrior)).Select(f => new WizardStep(StepKind.PitFight, warrior, SubRoll: f.SubRoll)));
        }
        AddIf(outOfAction.Count > 0, StepKind.InjuryRecap);
        Add(StepKind.Captives);
        AddIf(result.HasSingleUseStep, StepKind.SingleUse);

        Add(StepKind.Experience);
        steps.AddRange(warriors.Where(w => w.HasMilestone).Select(w => new WizardStep(StepKind.Advance, w)));

        // L'XP de l'Exploration peut franchir d'autres paliers : second passage Progression, Héros promus compris.
        Add(StepKind.ExplorationRoll);
        AddIf(exploration.TriggeredExplorationResult is not null, StepKind.ExplorationResult);
        steps.AddRange(advances.AllOutcomeRows.Where(w => w.HasExplorationMilestone).Select(w => new WizardStep(StepKind.Advance, w, IsExplorationAdvance: true)));
        AddIf(exploration.MaxShardsToSell > 0, StepKind.WyrdstoneSale);

        // Le jet a lieu à chaque Fin de partie, que la bande veuille recruter ou non.
        Add(StepKind.AvailableVeterans);

        // Un Héros mis hors de combat ne cherche pas ; l'achat est une décision à part, objet ou personnage spécial trouvé.
        AddIf(trading.HasEligibleHeroesForRareItems, StepKind.RareItems);
        AddIf(trading.RareItemsWithResults.Count > 0, StepKind.RareItemPurchase);
        AddIf(trading.TomeAcquiredCount > 0, StepKind.TomeOfMagic);

        AddIf(mercenaries.HasDramatisPersonaeUpkeep, StepKind.DramatisPersonae);
        AddIf(mercenaries.HasFistfulOfCrownsStep, StepKind.PairEngagement);
        AddIf(mercenaries.WantsDuel, StepKind.PairDuel);

        // FAQ : « you are allowed to dismiss any warrior at any time during the post-battle sequence » ; avant Achat/Vente, pour que
        // l'équipement rendu puisse être vendu ou équiper une recrue.
        Add(StepKind.DismissWarriors);
        Add(StepKind.EquipmentTrading);

        // Une fois toutes les morts de la partie connues.
        AddIf(recruitment.NeedsLeaderSuccession, StepKind.LeaderSuccession);
        Add(StepKind.RecruitHeroesCount);
        steps.AddRange(recruitment.RecruitedHeroes.Select(slot => new WizardStep(StepKind.RecruitHeroDetail, RecruitHeroSlot: slot)));
        AddIf(recruitment.HasExistingHenchmanGroups, StepKind.RecruitVeteranTopUp);
        Add(StepKind.RecruitHenchmenCount);
        var hasNewGroups = recruitment.RecruitedHenchmanRows.Any();
        AddIf(hasNewGroups, StepKind.RecruitHenchmenEquipment);
        AddIf(hasNewGroups, StepKind.RecruitHenchmenNames);

        // Après le recrutement : le joueur engage un Franc-Tireur en connaissant sa trésorerie et son effectif.
        AddIf(mercenaries.HasAnyHiredSwordRelevance, StepKind.HiredSwords);
        AddIf(trading.HasEligibleReallocationCarriers, StepKind.EquipmentReallocation);
        Add(StepKind.Recap);
        return steps;

        void Add(StepKind kind) => steps.Add(new WizardStep(kind));

        void AddIf(bool present, StepKind kind)
        {
            if (present) Add(kind);
        }
    }
}

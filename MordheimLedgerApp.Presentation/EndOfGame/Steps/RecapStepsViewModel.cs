using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Groupe Récapitulatif (StepKind.Recap, pas une étape du livre) : relecture des décisions de tous les groupes avant Terminer, et
/// valeur projetée de la bande. Lecture seule : ne contribue pas au brouillon. Réallouer l'équipement n'y figure pas.</summary>
public sealed class RecapStepsViewModel : StepsViewModel
{
    private readonly IWarbandService _warbands;

    public RecapStepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs, IWarbandService warbands, EndOfGameGroups groups)
        : base(session, loc, dialogs)
    {
        _warbands = warbands;
        (Result, Injuries, Advances, Exploration, Trading, Mercenaries, Recruitment) = groups;
    }

    // --- Groupes relus, liés aussi directement par la vue ---------------------------------------------------------------

    public ResultStepsViewModel Result { get; }

    public InjuryStepsViewModel Injuries { get; }

    public AdvanceStepsViewModel Advances { get; }

    public ExplorationStepsViewModel Exploration { get; }

    public TradingStepsViewModel Trading { get; }

    public MercenaryStepsViewModel Mercenaries { get; }

    public RecruitmentStepsViewModel Recruitment { get; }

    public override IEnumerable<IDraftContributor> Contributors => [];

    /// <summary>À l'arrivée sur l'étape : la vue est gardée en mémoire et les décisions des autres étapes ont pu changer, tout est
    /// relu.</summary>
    public void Refresh()
    {
        OnPropertyChanged(string.Empty);
        foreach (var row in WarriorRows) row.NotifySummaryChanged();
    }

    /// <summary>Chaque guerrier engagé, puis chaque Héros promu (ce que l'Exploration lui apporte).</summary>
    public List<WarriorOutcomeRow> WarriorRows => Advances.AllOutcomeRows.ToList();

    // --- Valeur de la bande ----------------------------------------------------------------------------------------------

    /// <summary>Valeur de la bande après cette Fin de partie (livre, « Update your warband rating »), lue sur le brouillon final : un
    /// Indisponible compte, un mort, un parti ou un personnage passé à l'adversaire non, comme sur la fiche de bande.</summary>
    public int ProjectedWarbandRating => Session.Draft(DraftStage.Final).Warriors
        .Where(w => w.Status is not (WarriorStatus.Dead or WarriorStatus.Retired) && !w.RatingTraits.IsHostileThisBattle)
        .Sum(w => WarbandRatingRules.WarriorContribution(w.RatingTraits.IsLargeCreature, w.Experience, w.HeadCount,
            w.RatingTraits.HiredSwordBaseRating, w.RatingTraits.DramatisPersonaRatingBonus));

    public string ProjectedWarbandRatingDisplay => string.Format(Loc["EndOfGameRecapProjectedRatingFormat"], ProjectedWarbandRating);

    // --- Exploration -----------------------------------------------------------------------------------------------------

    public bool HasExplorationLootRecap => ExplorationLootRecapLines.Any();

    /// <summary>Pierres, or et objets trouvés ; ceux du scénario ont leur propre section.</summary>
    public IEnumerable<string> ExplorationLootRecapLines
    {
        get
        {
            if (Exploration.FoundWyrdstoneShards > 0)
                yield return string.Format(Loc["EndOfGameRecapLootWyrdstoneFormat"], Exploration.FoundWyrdstoneShards);
            if (Exploration.FoundGold != 0)
                yield return string.Format(Loc["EndOfGameRecapLootGoldFormat"], Exploration.FoundGold);
            foreach (var found in Exploration.PendingExplorationItems())
            {
                var name = found.MaterialRule?.Abbreviation is { Length: > 0 } abbr ? $"{found.Item.Name} ({abbr})" : found.Item.Name;
                yield return string.Format(Loc["EndOfGameRecapHenchmanGroupFormat"], name, found.Quantity);
            }
        }
    }

    // --- Vétérans et objets rares ------------------------------------------------------------------------------------------

    /// <summary>Toujours affiché : le jet a lieu à chaque Fin de partie, que la bande recrute ou non des vétérans.</summary>
    public string AvailableVeteransRecapDisplay => string.Format(Loc["EndOfGameRecapVeteransFormat"], Recruitment.VeteranExperienceRoll);

    public bool HasRareItemsRecap => Trading.RareItemsWithResults.Count > 0;

    public IEnumerable<string> RareItemsRecapLines => Trading.RareItemsWithResults.Select(e => e.IsSearchingForCharacter
        ? string.Format(Loc["EndOfGameRecapRareCharacterFormat"], e.HeroName, e.SelectedCharacterDisplayName ?? e.SelectedCharacter?.Name)
        : string.Format(Loc["EndOfGameRecapRareItemFormat"], e.HeroName, e.SelectedItem?.Name,
            (e.EffectiveCost ?? 0) - Trading.HaggleSavingsOn(e)));

    // --- Mercenaires -------------------------------------------------------------------------------------------------------

    public bool HasDramatisPersonaeRecap => DramatisPersonaeRecapLines.Any();

    public IEnumerable<string> DramatisPersonaeRecapLines => Mercenaries.LivingDramatisPersonaUpkeepEntries.Where(e => e.WillPay.HasValue)
        .Select(e => string.Format(e.WillPay == true ? Loc["EndOfGameRecapPaidFormat"] : Loc["EndOfGameRecapDismissedFormat"], e.DisplayName, e.UpkeepCostDisplay));

    /// <summary>Une ligne par carte « Une Poignée d'Or » qui a donné lieu à quelque chose (paiement, saisie ou duel).</summary>
    public List<string> PairEngagementRecapLines => Mercenaries.ActiveFistfulOfCrownsEntries.Where(e => e.AmountDue > 0).Select(e =>
        e.WantsDuel ? string.Format(Loc["EndOfGameRecapPairDuelFormat"], e.Name, e.WonDuel ? Loc["EndOfGamePairDuelWonLabel"] : Loc["EndOfGameDeadLabel"])
        : e.IsCorruptionPaid ? string.Format(Loc["EndOfGameRecapPairCorruptionFormat"], e.Name, e.AmountDue)
        : string.Format(Loc["EndOfGameRecapPairRetentionFormat"], e.Name, e.AmountDue)).ToList();

    public bool HasPairEngagementRecap => PairEngagementRecapLines.Count > 0;

    public bool HasHiredSwordsRecap => HiredSwordsRecapLines.Any();

    /// <summary>Soldes réglées, puis le Franc-Tireur engagé et celui offert par l'Exploration.</summary>
    public IEnumerable<string> HiredSwordsRecapLines
    {
        get
        {
            foreach (var entry in Mercenaries.LivingHiredSwordUpkeepEntries.Where(e => e.WillPay.HasValue || e.IsPrepaidFree))
                yield return entry.IsPrepaidFree
                    ? string.Format(Loc["EndOfGameRecapHiredSwordPrepaidFormat"], entry.DisplayName)
                    : string.Format(entry.WillPay == true ? Loc["EndOfGameRecapPaidFormat"] : Loc["EndOfGameRecapDismissedFormat"], entry.DisplayName, entry.UpkeepCost);
            if (Mercenaries.SelectedNewHiredSword is { } hiredSword)
                yield return string.Format(Loc["EndOfGameRecapHiredSwordHiredFormat"], hiredSword.Name, hiredSword.HireCost);
            if (Exploration.FreeHiredSword is { } freeHiredSword)
                yield return string.Format(Loc["EndOfGameRecapHiredSwordFreeFormat"], freeHiredSword.Name);
        }
    }

    // --- Effectif ------------------------------------------------------------------------------------------------------------

    public bool HasRosterChangesRecap => RosterChangesRecapLines.Count > 0;

    /// <summary>Ce que Terminer écrit en plus : sort du Grimoire, départ des Vagabonds, nouveau chef, objets à usage unique
    /// consommés - mêmes phrases que l'Historique.</summary>
    public List<string> RosterChangesRecapLines
    {
        get
        {
            var lines = new List<string>();
            var learned = new HashSet<(Warrior, int)>();
            foreach (var entry in Trading.UsedTomes)
            {
                if (entry.IsNobody) lines.Add(Loc["HistoryTomeUnusedSentence"]);
                else if (entry.SelectedUser is { } user && entry.ResolvedSpell is { } spell)
                {
                    // Déjà connu, ou appris par un Grimoire précédent : sa difficulté baisse.
                    var sentence = !learned.Add((user.Warrior, spell.Id)) || entry.IsDuplicate ? "HistoryTomeDuplicateSentence"
                        : entry.IsArcaneLore ? "HistoryTomeLesserMagicSentence"
                        : "HistoryTomeSpellSentence";
                    lines.Add(string.Format(Loc[sentence], user.Name, spell.Name));
                }
            }
            foreach (var row in Injuries.WarriorRows.Where(r => Mercenaries.IsDepartingWanderer(r.Warrior)))
                lines.Add(string.Format(Loc[row.Warrior.IsHostileThisBattle ? "HistoryDramatisPersonaCorruptedSentence" : "HistoryDramatisPersonaDepartedSentence"], row.Name));
            if (Recruitment.NewLeader is { } leader)
                lines.Add(string.Format(Loc["HistoryNewLeaderSentence"], leader.Name));
            if (Recruitment.HasLeaderRehireInfo) lines.Add(Recruitment.LeaderRehireInfoText);
            if (Recruitment.ArchivesWarband)
                lines.Add(Loc["HistoryWarbandArchivedSentence"]);
            lines.AddRange(Result.TakenItemLines.Select(line => string.Format(Loc["EndOfGameRecapItemConsumedFormat"], line)));
            lines.AddRange(Result.AfterBattleConsequenceLines());
            return lines;
        }
    }

    public bool HasDismissedWarriorsRecap => DismissedWarriorsRecapLines.Any();

    public IEnumerable<string> DismissedWarriorsRecapLines => Injuries.WarriorRows.Where(r => r.EffectiveDismissCount > 0)
        .Select(DismissedRecapLine);

    /// <summary>Héros ou figurine seule : le nom ; groupe entier : « tout le groupe (3) » ; sinon « 2 sur 3 ».</summary>
    private string DismissedRecapLine(WarriorOutcomeRow r) =>
        r.IsHero || r.DismissibleHeadCount <= 1 ? r.Name
        : r.IsFullyDismissed
            ? string.Format(Loc["EndOfGameRecapDismissedWholeGroupFormat"], r.Name, r.DismissibleHeadCount)
            : string.Format(Loc["EndOfGameRecapDismissedPartOfGroupFormat"], r.Name, r.EffectiveDismissCount, r.DismissibleHeadCount);

    // --- Achat/Vente ---------------------------------------------------------------------------------------------------------

    public bool HasEquipmentTradingRecap => Trading.PurchasedReserveItems.Count > 0 || Trading.PendingSales.Count > 0;

    public IEnumerable<string> EquipmentTradingPurchasedRecapLines => Trading.PurchasedReserveItems.Select(p => p.Name);

    public IEnumerable<string> EquipmentTradingSoldRecapLines => Trading.PendingSales.Select(c => c.SoldLabel);

    // --- Recrutement ---------------------------------------------------------------------------------------------------------

    public bool HasRecruitmentRecap => Recruitment.RecruitedHeroRows.Any() || Recruitment.RecruitedHenchmanRows.Any() || VeteranTopUpsRecapLines.Any()
        || Exploration.ExplorationJoinedHeadCount > 0;

    public IEnumerable<string> RecruitedHeroesRecapLines => Recruitment.RecruitedHeroes.Select(s => s.DisplayLabel);

    public IEnumerable<string> RecruitedHenchmenRecapLines => Recruitment.RecruitedHenchmanRows.SelectMany(r => r.HenchmanGroupDrafts)
        .Select(g => string.Format(Loc["EndOfGameRecapHenchmanGroupFormat"], g.Name, g.Count));

    public IEnumerable<string> VeteranTopUpsRecapLines => Recruitment.LivingHenchmanTopUps.Where(t => t.AddCount > 0)
        .Select(t => string.Format(Loc["EndOfGameRecapVeteranTopUpFormat"], t.Name, t.AddCount));

    /// <summary>Hommes de main gagnés à l'Exploration : Zombies offerts, prisonnier équipé.</summary>
    public IEnumerable<string> ExplorationJoinRecapLines
    {
        get
        {
            if (Exploration.ExplorationFreeHenchmanCount > 0)
                yield return string.Format(Loc["EndOfGameRecapExplorationJoinFormat"], Exploration.ResolvedFreeHenchman!.Name, Exploration.ExplorationFreeHenchmanCount);
            if (Exploration.ExplorationEquippedHenchmanGroup is { } group)
                yield return string.Format(Loc["EndOfGameRecapExplorationJoinFormat"], group.Name, 1);
        }
    }

    // --- Enregistrement ----------------------------------------------------------------------------------------------------

    /// <summary>L'entrée d'Historique de la partie, dernière écriture : toutes les phrases des étapes précédentes.</summary>
    public override IEnumerable<SaveStep> SaveSteps =>
        [new(SaveStepName.History, c => _warbands.AddHistoryEntryAsync(Session.Opening.WarbandId, HistoryText.Join(c.Sentences)))];
}

using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Écritures de Terminer : les récompenses de l'Exploration (ExplorationRewardService, Core, testé) et la vente de
/// pierre magique, avec leurs phrases d'Historique. Les objets trouvés n'y figurent qu'en phrase : ils entrent dans la
/// réserve par le brouillon (ReserveSaveStep). Le Héros malade du Puits ou dévoré par la Fosse n'a ici que sa phrase : son
/// statut est écrit par le groupe Blessures, après les issues des guerriers qui l'écraseraient.</summary>
public sealed partial class ExplorationStepsViewModel
{
    public override IEnumerable<SaveStep> SaveSteps =>
    [
        new(SaveStepName.ExplorationOutcome, c => ApplyOutcomeAsync(c.Sentences)),
        new(SaveStepName.WyrdstoneSale, c => ApplyWyrdstoneSaleAsync(c.Sentences)),
    ];

    private Warband Warband => _warband ?? throw new InvalidOperationException("ExplorationStepsViewModel.Load n'a pas été appelé.");

    /// <summary>Toujours appelée, même sans récompense : elle efface les rappels de la partie précédente.</summary>
    private Task ApplyOutcomeAsync(List<string> sentences)
    {
        // Avant l'écriture, qui change la bande (relance des Catacombes) et l'XP des Héros.
        sentences.AddRange(HistorySentences());
        return _rewards.ApplyAsync(Warband, _rows.Select(r => r.Warrior), new ExplorationRewards
        {
            WyrdstoneShards = FoundWyrdstoneShards,
            Gold = FoundGold,
            GrantsNextExplorationBonusDie = GrantsBonusDie,
            NextGameNote = ResolvedExplorationOutcome?.NextGameNoteText,
            GrantsCatacombReroll = GrantsNewCatacombReroll,
            LeaderExperience = LeaderExperience,
            DistributedExperience = DistributedExperience.ToList(),
            FreeHenchmen = FreeHenchmen,
            EquippedHenchman = ExplorationEquippedHenchmanGroup is { } group ? (group.Warrior, EquippedHenchmanCost) : null,
            WeaponBlessing = WeaponBlessing is { } blessing ? (blessing.Equipment.Id, blessing.Rule.Id) : null,
            FreeHiredSword = FreeHiredSword is { } hiredSword ? (hiredSword, FreeHiredSwordEquipment(hiredSword)) : null,
        });
    }

    private async Task ApplyWyrdstoneSaleAsync(List<string> sentences)
    {
        if (!HasWyrdstoneSale) return;
        var gold = WyrdstoneSaleValue;
        var sold = await _sequence.SellWyrdstoneAsync(Warband, ShardsToSell, gold);
        if (sold > 0) sentences.Add(string.Format(Loc["HistoryWyrdstoneSaleSentence"], sold, gold));
    }

    // --- Récompenses de la branche, lues aussi par le brouillon ---------------------------------------------------------

    private ExplorationOutcome? NoteOutcome => ResolvedExplorationOutcome is { Kind: ExplorationOutcomeKind.None } outcome ? outcome : null;

    private bool GrantsBonusDie => NoteOutcome?.GrantsNextExplorationBonusDie == true;

    /// <summary>Entrée des Catacombes : acquise une seule fois.</summary>
    private bool GrantsNewCatacombReroll => ResolvedExplorationOutcome?.GrantsCatacombReroll == true && !_hasCatacombReroll;

    /// <summary>Traînard, Possédés : XP du chef, perdue s'il n'a pas survécu.</summary>
    private (Warrior Leader, int Experience)? LeaderExperience =>
        NoteOutcome?.GrantsLeaderExperience is { } experience && Roster.SurvivingLeader is { } leader ? (leader, experience) : null;

    /// <summary>XP répartie entre les Héros engagés. Celle d'un promu, qui n'est pas encore en base, est écrite et projetée
    /// avec sa promotion (AdvanceStepsViewModel).</summary>
    private IEnumerable<(Warrior Hero, int Experience)> DistributedExperience => NoteOutcome?.GrantsDistributedHeroExperienceFormula is null
        ? []
        : _rows.Where(r => r.DistributedExplorationExperience > 0).Select(r => (r.Warrior, r.DistributedExplorationExperience));

    /// <summary>Hommes de main offerts (Zombies), quantité fixe ou jet.</summary>
    private (WarriorArchetype Archetype, int Count)? FreeHenchmen => ResolvedFreeHenchman is { } archetype
        ? (archetype, int.TryParse(ExplorationItemQuantity, out var quantity) ? quantity : 1)
        : null;

    private int EquippedHenchmanCost => SelectedEquippedHenchmanGroupOption?.EquipmentCost ?? 0;

    private (WarriorEquipment Equipment, SpecialRule Rule, string HeroName)? WeaponBlessing =>
        HasWeaponBlessingGrant && SelectedWeaponBlessingOption is { Equipment: { } equipment, Hero: { } hero }
        && _catalog.SpecialRulesByOfficialId.GetValueOrDefault(OfficialIds.BlessedWeaponRule) is { } rule
            ? (equipment, rule, hero.Name)
            : null;

    private List<EquipmentItem> FreeHiredSwordEquipment(HiredSword hiredSword) =>
        HiredSwordLoadouts.StartingEquipment(hiredSword, FreeHiredSwordLoadout?.ChoiceIndex, _catalog.EquipmentCatalogue);

    // --- Historique -----------------------------------------------------------------------------------------------------

    private IEnumerable<string> HistorySentences()
    {
        if (BaselineWyrdstoneShardsFound > 0)
            yield return string.Format(Loc["HistoryBaselineWyrdstoneSentence"], BaselineWyrdstoneShardsFound);

        if (ResolvedExplorationOutcome is { } outcome)
        {
            if (OutcomeSentence(outcome) is { } sentence) yield return sentence;
            // Second objet du même résultat (« ET », jamais un choix).
            if (ItemSentence(outcome.SecondaryEquipmentItemOfficialId, 1) is { } secondary) yield return secondary;
            if (ExplorationEquippedHenchmanGroup is { } group)
                yield return string.Format(Loc["HistoryEquippedHenchmanSentence"], group.ArchetypeName, EquippedHenchmanCost);
            if (WeaponBlessing is { } blessing)
                yield return string.Format(Loc["HistoryWeaponBlessingSentence"], blessing.HeroName, blessing.Equipment.Item.Name);
            if (GrantsNewCatacombReroll) yield return Loc["HistoryCatacombRerollSentence"];
            if (FreeHiredSword is { } hiredSword) yield return string.Format(Loc["HistoryHiredSwordFreeGrantSentence"], hiredSword.Name);
        }

        // Trésor Caché/Bande Massacrée : chaque ligne qui a franchi son seuil.
        foreach (var entry in IndependentOutcomeEntries.Where(e => e.ShowResult))
            if (IndependentOutcomeSentence(entry) is { } line) yield return line;

        if (ItemSentence(BonusItemOutcome?.EquipmentItemOfficialId, 1) is { } bonus) yield return bonus;
        if (ItemSentence(BonusStatTestOutcome?.EquipmentItemOfficialId, 1) is { } statBonus) yield return statBonus;
    }

    /// <summary>Null si l'objet n'est pas au catalogue ou si aucun n'a été trouvé.</summary>
    private string? ItemSentence(string? itemOfficialId, int quantity) =>
        quantity > 0 && itemOfficialId is not null && _catalog.EquipmentItemsByOfficialId.GetValueOrDefault(itemOfficialId) is { } item
            ? string.Format(Loc["HistoryExplorationItemSentence"], quantity, item.Name)
            : null;

    private string? GoldSentence(string amount) => AmountSentence("HistoryTreasurySentence", amount);

    private string? WyrdstoneSentence(string amount) => AmountSentence("HistoryExplorationWyrdstoneSentence", amount);

    private string? AmountSentence(string key, string amount) =>
        int.TryParse(amount, out var value) && value != 0 ? string.Format(Loc[key], value) : null;

    private string? QuantitySentence(string? itemOfficialId, string quantity) =>
        int.TryParse(quantity, out var value) ? ItemSentence(itemOfficialId, value) : null;

    private string? OutcomeSentence(ExplorationOutcome outcome) => outcome.Kind switch
    {
        ExplorationOutcomeKind.Gold => GoldSentence(ExplorationGoldAmount),
        ExplorationOutcomeKind.Wyrdstone => WyrdstoneSentence(ExplorationWyrdstoneAmount),
        ExplorationOutcomeKind.Item when outcome.TriggersArtefactRoll => ItemSentence(ResolvedArtefactItemId, 1),
        ExplorationOutcomeKind.Item => QuantitySentence(ChosenExplorationItemId, ExplorationItemQuantity),
        _ => NoteSentence(outcome),
    };

    private string? NoteSentence(ExplorationOutcome outcome)
    {
        if (StatTestSickHero is { } sickHero) return string.Format(Loc["HistorySicknessSentence"], sickHero.Name);
        if (PitDevouredHero is { } devouredHero) return string.Format(Loc["HistoryPitDevouredSentence"], devouredHero.Name);
        if (LeaderExperience is { } leader)
            return string.Format(Loc["HistoryLeaderExperienceSentence"], leader.Leader.Name, leader.Experience);
        if (outcome.GrantsFreeHenchmanArchetypeOfficialId is not null)
            return FreeHenchmen is { } henchmen ? string.Format(Loc["HistoryFreeHenchmanSentence"], henchmen.Count, henchmen.Archetype.Name) : null;
        if (outcome.GrantsDistributedHeroExperienceFormula is not null)
        {
            // Promus compris : leur XP est écrite avec leur promotion, mais annoncée ici.
            var recipients = AllOutcomeRows.Where(r => r.DistributedExplorationExperience > 0)
                .Select(r => $"{r.Warrior.Name} (+{r.DistributedExplorationExperience})").ToList();
            return recipients.Count > 0 ? string.Format(Loc["HistoryDistributedExperienceSentence"], string.Join(", ", recipients)) : null;
        }
        return string.Format(Loc["HistoryExplorationNoteSentence"], ExplorationNoteText.TrimEnd('.'));
    }

    private string? IndependentOutcomeSentence(IndependentOutcomeEntry entry) => entry switch
    {
        { IsGold: true } => GoldSentence(entry.AmountRoll),
        { IsWyrdstone: true } => WyrdstoneSentence(entry.AmountRoll),
        { IsArtefact: true } => ItemSentence(entry.ResolvedArtefactItemId, 1),
        { IsItem: true } => QuantitySentence(entry.Outcome.EquipmentItemOfficialId, entry.ItemQuantity),
        _ => null,
    };
}

using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Une ligne de Trésor Caché / Bande Massacrée : seuil propre, puis montant, objet ou artefact.</summary>
[Collection(AppTextCollection.Name)]
public class IndependentOutcomeEntryTests
{
    private static readonly EquipmentItem Dagger = new() { Id = 1, Name = "Dague", OfficialId = "equipment.dagger" };
    private static readonly EquipmentItem Boots = new() { Id = 2, Name = "Bottes", OfficialId = "equipment.boots-and-rope-of-pieter" };
    private static readonly SpecialRule Gromril = new() { Id = 50, Name = "Gromril", OfficialId = "rule.gromril" };

    private readonly FakeEndOfGameDialogs _dialogs = new();

    private IndependentOutcomeEntry Entry(ExplorationOutcome outcome) => new(outcome, "Ligne", AppText.Instance, _dialogs,
        new Dictionary<string, EquipmentItem> { [Dagger.OfficialId!] = Dagger, [Boots.OfficialId!] = Boots },
        new Dictionary<string, SpecialRule> { [Gromril.OfficialId!] = Gromril });

    [Fact]
    public void Auto_AlwaysPassed_NoThreshold()
    {
        var entry = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, GoldFormula = "5D6" });

        Assert.True(entry.IsAuto);
        Assert.True(entry.Passed);
        Assert.False(entry.Missed);
        Assert.True(entry.ShowResult);
        Assert.Equal(string.Empty, entry.ThresholdLabel);
        Assert.Equal(string.Empty, entry.AmountEarnedLabel);
        Assert.True(entry.ShowAmountRoll);
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("3", false, true)]
    [InlineData("4", true, false)]
    [InlineData("6", true, false)]
    public void Threshold_PassedOrMissed(string roll, bool passed, bool missed)
    {
        var entry = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, SubRollMin = 4, GoldFormula = "2D6" });

        entry.CheckRoll = roll;

        Assert.Equal((passed, missed, passed), (entry.Passed, entry.Missed, entry.ShowResult));
        Assert.Equal(string.Format(AppText.Instance["EndOfGameIndependentThresholdLabel"], 4), entry.ThresholdLabel);
    }

    [Fact]
    public void Errors_ClearedOnceSomethingIsEntered()
    {
        var entry = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, SubRollMin = 4, GoldFormula = "2D6" });
        entry.CheckRollError = "x";
        entry.AmountRollError = "x";
        entry.ItemQuantityError = "x";
        entry.ArtefactRollError = "x";

        entry.CheckRoll = " ";
        var blankKeeps = entry.CheckRollError;
        entry.CheckRoll = "5";
        entry.AmountRoll = "7";
        entry.ItemQuantity = "1";
        entry.ArtefactRoll = "2";

        Assert.Equal("x", blankKeeps);
        Assert.Equal((null, null, null, null), (entry.CheckRollError, entry.AmountRollError, entry.ItemQuantityError, entry.ArtefactRollError));
    }

    [Fact]
    public void Gold_And_Wyrdstone_EarnedLabels()
    {
        var gold = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, SubRollMin = 4, GoldFormula = "2D6" });
        var shards = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Wyrdstone, SubRollMin = 5, GoldFormula = "1" });
        var item = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, SubRollMin = 5 });

        Assert.Equal(AppText.Instance["EndOfGameThresholdGoldEarnedLabel"], gold.AmountEarnedLabel);
        Assert.Equal(AppText.Instance["EndOfGameWyrdstoneEarnedLabel"], shards.AmountEarnedLabel);
        Assert.Equal(string.Empty, item.AmountEarnedLabel);
        Assert.True(shards.IsWyrdstone);
        Assert.True(shards.ShowAmountRoll);
        Assert.False(item.ShowAmountRoll);
    }

    [Fact]
    public void AutoRolls_FillTheirFields()
    {
        var gold = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Gold, SubRollMin = 4, GoldFormula = "2D6" });
        var item = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, ItemQuantityFormula = "D3", EquipmentItemOfficialId = Dagger.OfficialId });
        var artefact = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, TriggersArtefactRoll = true });

        gold.AutoRollCheckCommand.Execute(null);
        gold.AutoRollAmountCommand.Execute(null);
        item.AutoRollItemQuantityCommand.Execute(null);
        artefact.AutoRollArtefactCommand.Execute(null);

        Assert.InRange(int.Parse(gold.CheckRoll), 1, 6);
        Assert.InRange(int.Parse(gold.AmountRoll), 2, 12);
        Assert.InRange(int.Parse(item.ItemQuantity), 1, 3);
        Assert.InRange(int.Parse(artefact.ArtefactRoll), 1, 6);
    }

    [Fact]
    public void AutoRolls_WithoutFormula_LeaveFieldsEmpty()
    {
        var entry = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item });

        entry.AutoRollCheckCommand.Execute(null);
        entry.AutoRollAmountCommand.Execute(null);
        entry.AutoRollItemQuantityCommand.Execute(null);

        Assert.Equal((string.Empty, string.Empty, string.Empty), (entry.CheckRoll, entry.AmountRoll, entry.ItemQuantity));
    }

    [Fact]
    public void Item_FixedQuantity_Prefilled_WithMaterial()
    {
        var entry = Entry(new ExplorationOutcome
        {
            Kind = ExplorationOutcomeKind.Item,
            ItemQuantityFormula = "1",
            EquipmentItemOfficialId = Dagger.OfficialId,
            MaterialRuleOfficialId = Gromril.OfficialId,
        });

        Assert.True(entry.IsItem);
        Assert.Equal("1", entry.ItemQuantity);
        Assert.False(entry.ShowItemQuantityRoll);
        Assert.Same(Dagger, entry.ResolvedItem!.Item);
        Assert.Same(Gromril, entry.ResolvedItem.MaterialRule);
    }

    [Fact]
    public void Item_DiceQuantity_AskedToTheRoll()
    {
        var entry = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, ItemQuantityFormula = "d6", EquipmentItemOfficialId = "inconnu" });

        Assert.Equal(string.Empty, entry.ItemQuantity);
        Assert.True(entry.ShowItemQuantityRoll);
        Assert.Null(entry.ResolvedItem);
    }

    [Fact]
    public void Artefact_ResolvedFromItsTable_NotAnItem()
    {
        var entry = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, TriggersArtefactRoll = true, ItemQuantityFormula = "1" });

        var before = entry.ResolvedArtefactItemId;
        entry.ArtefactRoll = "1";

        Assert.True(entry.IsArtefact);
        Assert.False(entry.IsItem);
        Assert.Equal(string.Empty, entry.ItemQuantity);
        Assert.Null(entry.ResolvedItem);
        Assert.Null(before);
        Assert.Equal("equipment.boots-and-rope-of-pieter", entry.ResolvedArtefactItemId);
        Assert.Same(Boots, entry.ResolvedArtefactItem!.Item);
    }

    [Fact]
    public async Task Details_ShownOnlyForAResolvedItem()
    {
        var item = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, ItemQuantityFormula = "1", EquipmentItemOfficialId = Dagger.OfficialId });
        var artefact = Entry(new ExplorationOutcome { Kind = ExplorationOutcomeKind.Item, TriggersArtefactRoll = true });

        await artefact.ShowResolvedArtefactDetailCommand.ExecuteAsync(null);
        await item.ShowResolvedItemDetailCommand.ExecuteAsync(null);
        artefact.ArtefactRoll = "1";
        await artefact.ShowResolvedArtefactDetailCommand.ExecuteAsync(null);

        Assert.Equal([Dagger, Boots], _dialogs.ShownDetails);
    }
}

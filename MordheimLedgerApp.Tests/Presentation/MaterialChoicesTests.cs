using System.ComponentModel;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Choix de matériau et de bénédiction d'un lot d'armes : ce que le dialog des matériaux propose, son prix affiché,
/// et ce qui est relu pour chaque objet.</summary>
[Collection(AppTextCollection.Name)]
public class MaterialChoicesTests
{
    private const string Normal = "Normal";

    private static readonly SpecialRule Gromril = new() { Id = 50, Name = "Arme en Gromril", CostMultiplier = 3 };
    private static readonly SpecialRule Ithilmar = new() { Id = 52, Name = "Arme en Ithilmar", CostMultiplier = 3 };
    private static readonly SpecialRule Blessing = new() { Id = 51, Name = "Arme bénie", OfficialId = OfficialIds.BlessedWeaponRule, CostMultiplier = 1 };
    private static readonly SpecialRule Stupidity = new() { Id = 60, Name = "Stupidité" };
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée", Cost = 10, Category = EquipmentCategory.MeleeWeapon };
    private static readonly EquipmentItem Bow = new() { Id = 2, Name = "Arc", Cost = 10, Category = EquipmentCategory.MissileWeapon };
    private static readonly EquipmentItem Pistol = new() { Id = 3, Name = "Pistolet", Cost = 15, Category = EquipmentCategory.BlackPowderWeapon };
    private static readonly EquipmentItem Rope = new() { Id = 4, Name = "Corde", Cost = 5, Category = EquipmentCategory.MiscellaneousEquipment };
    private static readonly EquipmentItem Dagger = new() { Id = 5, Name = "Dague", Cost = 2, Category = EquipmentCategory.MeleeWeapon, IsFreeDagger = true };

    private static List<MaterialChoice> Build(IEnumerable<EquipmentItem> items, bool alreadyHasFreeDagger = false, bool allowBlessing = true,
        params SpecialRule[] rules) =>
        MaterialChoices.Build(items, rules, alreadyHasFreeDagger, allowBlessing, Normal);

    [Fact]
    public void Build_MaterialsOnlyForMeleeWeapons_BlessingForEveryWeapon()
    {
        var choices = Build([Sword, Bow, Pistol, Rope], rules: [Gromril, Blessing, Stupidity]);

        Assert.Equal([Sword, Bow, Pistol], choices.Select(c => c.Item));
        Assert.Equal([Normal, "Arme en Gromril"], choices[0].Options.Select(o => o.Name));
        Assert.Equal([null, Gromril], choices[0].Options.Select(o => o.Rule));
        Assert.True(choices[0].HasMaterialOptions);
        Assert.Equal([Normal], choices[1].Options.Select(o => o.Name));
        Assert.False(choices[1].HasMaterialOptions);
        Assert.All(choices, c => Assert.Same(Blessing, c.BlessingRule));
        Assert.All(choices, c => Assert.True(c.CanBeBlessed));
    }

    [Fact]
    public void Build_BlessingNotAllowed_WeaponsWithoutMaterialLeftOut()
    {
        var choices = Build([Sword, Bow], allowBlessing: false, rules: [Gromril, Blessing]);

        var sword = Assert.Single(choices);
        Assert.Same(Sword, sword.Item);
        Assert.Null(sword.BlessingRule);
        Assert.False(sword.CanBeBlessed);
    }

    [Fact]
    public void Build_NoWeaponOrNoOption_NothingToAsk()
    {
        Assert.Empty(Build([Rope], rules: [Gromril, Blessing]));
        Assert.Empty(Build([Bow], rules: [Gromril]));
    }

    [Fact]
    public void Build_OnlyFirstDaggerOfBatchIsFree()
    {
        var choices = Build([Dagger, Dagger], rules: [Gromril]);

        Assert.Equal([0, Dagger.Cost], choices.Select(c => c.SelectedCost));
        Assert.Equal([AppText.Instance["LibFreePh"], $"{Dagger.Cost} {AppText.Instance["LibGoldCrownsAbbr"]}"], choices.Select(c => c.CostDisplay));
    }

    [Fact]
    public void Build_DaggerAlreadyCarried_NotFree()
    {
        var dagger = Assert.Single(Build([Dagger], alreadyHasFreeDagger: true, rules: [Gromril]));

        Assert.Equal(Dagger.Cost, dagger.SelectedCost);
    }

    [Fact]
    public void Choice_StartsNormalUnblessed()
    {
        var sword = new MaterialChoice(Sword, [Gromril], Blessing, Normal);

        Assert.Equal([true, false], sword.Options.Select(o => o.IsSelected));
        Assert.Null(sword.SelectedMaterial);
        Assert.False(sword.HasMaterial);
        Assert.Null(sword.SelectedBlessing);
        Assert.Equal(Sword.Cost, sword.SelectedCost);
    }

    [Fact]
    public void Choice_MaterialSelected_PricedAndNotified()
    {
        var sword = new MaterialChoice(Sword, [Gromril], Blessing, Normal);
        // Prix lu à chaque annonce : la vue ne relit jamais celui de l'ancien matériau.
        var costRead = new Dictionary<string, int>();
        sword.PropertyChanged += (_, e) => costRead[e.PropertyName ?? string.Empty] = sword.SelectedCost;

        sword.Select(sword.Options[1]);

        Assert.Same(Gromril, sword.SelectedMaterial);
        Assert.True(sword.HasMaterial);
        Assert.Equal(30, sword.SelectedCost);
        Assert.Equal($"30 {AppText.Instance["LibGoldCrownsAbbr"]}", sword.CostDisplay);
        Assert.All(
            [nameof(MaterialChoice.SelectedMaterial), nameof(MaterialChoice.HasMaterial), nameof(MaterialChoice.SelectedCost), nameof(MaterialChoice.CostDisplay)],
            name => Assert.Equal(30, costRead.GetValueOrDefault(name)));
    }

    [Fact]
    public void Choice_FreeDaggerWithMaterial_Paid()
    {
        var dagger = new MaterialChoice(Dagger, [Gromril], null, Normal, isFreeEligible: true);

        dagger.Select(dagger.Options[1]);

        Assert.Equal(6, dagger.SelectedCost);
    }

    [Fact]
    public void Choice_Blessed_KeepsPrice()
    {
        var sword = new MaterialChoice(Sword, [], Blessing, Normal);

        sword.IsBlessed = true;

        Assert.Same(Blessing, sword.SelectedBlessing);
        Assert.Equal(Sword.Cost, sword.SelectedCost);
    }

    [Theory]
    [InlineData(new[] { "Arme en Gromril", "Arme en Ithilmar" }, new[] { "Gromril", "Ithilmar" })]
    [InlineData(new[] { "Gromril Weapon", "Ithilmar Weapon" }, new[] { "Gromril", "Ithilmar" })]
    [InlineData(new[] { "Arme des Nains", "Arme en Gromril" }, new[] { "Nains", "Gromril" })]
    [InlineData(new[] { "Arme Ork", "Arme en Gromril" }, new[] { "Ork", "Gromril" })]
    [InlineData(new[] { "Arme en Gromril" }, new[] { "Arme en Gromril" })]
    public void Choice_SegmentNames_DropWordsCommonToAllMaterials(string[] names, string[] expected)
    {
        var rules = names.Select((n, i) => new SpecialRule { Id = 100 + i, Name = n, CostMultiplier = 2 }).ToList();

        var choice = new MaterialChoice(Sword, rules, null, Normal);

        Assert.Equal(expected, choice.Options.Skip(1).Select(o => o.Name));
    }

    [Fact]
    public void Resolve_ByPositionAndInstance()
    {
        var items = new[] { Sword, Rope, Sword, Bow };
        var choices = Build(items, rules: [Gromril, Ithilmar, Blessing]);
        choices[0].Select(choices[0].Options[2]);
        choices[1].IsBlessed = true;

        var resolved = MaterialChoices.Resolve(items, choices);

        Assert.Equal([(Ithilmar, null), (null, null), (null, Blessing), (null, null)], resolved);
        Assert.Equal([(null, null), (null, null), (null, null), (null, null)], MaterialChoices.Resolve(items, null));
    }
}

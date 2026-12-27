using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Tests;

/// <summary>Core.Rules.HiredSwordLoadouts : équipement de départ d'un Franc-Tireur = son équipement fixe + le lot choisi
/// à l'engagement (Garde du Corps Ogre : Armure légère + deux Gourdins, deux Épées... ou une Arme à deux mains).</summary>
public class HiredSwordLoadoutsTests
{
    private static readonly EquipmentItem LightArmour = new() { Id = 1, Name = "Light armour" };
    private static readonly EquipmentItem Club = new() { Id = 2, Name = "Club" };
    private static readonly EquipmentItem Sword = new() { Id = 3, Name = "Sword" };
    private static readonly EquipmentItem DoubleHanded = new() { Id = 4, Name = "Double-handed weapon" };
    private static readonly EquipmentItem[] Catalogue = [LightArmour, Club, Sword, DoubleHanded];

    private static HiredSword Ogre() => new()
    {
        StartingEquipmentIds = [LightArmour.Id],
        StartingEquipmentChoices = [[Club.Id, Club.Id], [Sword.Id, Sword.Id], [DoubleHanded.Id]],
    };

    private static List<string> Names(IEnumerable<EquipmentItem> items) => items.Select(i => i.Name).ToList();

    [Fact]
    public void StartingEquipment_IsFixedGearPlusChosenLoadout_DuplicatesKept()
    {
        var equipment = HiredSwordLoadouts.StartingEquipment(Ogre(), 1, Catalogue);

        Assert.Equal(["Light armour", "Sword", "Sword"], Names(equipment));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(3)]
    public void StartingEquipment_NoOrOutOfRangeChoice_TakesFirstLoadout(int? choiceIndex)
    {
        var equipment = HiredSwordLoadouts.StartingEquipment(Ogre(), choiceIndex, Catalogue);

        Assert.Equal(["Light armour", "Club", "Club"], Names(equipment));
    }

    [Fact]
    public void StartingEquipment_WithoutLoadouts_IsFixedGearOnly()
    {
        var pitFighter = new HiredSword { StartingEquipmentIds = [Sword.Id, Sword.Id, LightArmour.Id] };

        var equipment = HiredSwordLoadouts.StartingEquipment(pitFighter, 2, Catalogue);

        Assert.Equal(["Sword", "Sword", "Light armour"], Names(equipment));
    }

    [Fact]
    public void EffectiveChoiceIndex_IsNull_WithoutLoadouts_AndClampedToFirst_OtherwiseWhenOutOfRange()
    {
        Assert.Null(HiredSwordLoadouts.EffectiveChoiceIndex(new HiredSword(), 1));
        Assert.Equal(0, HiredSwordLoadouts.EffectiveChoiceIndex(Ogre(), 7));
        Assert.Equal(2, HiredSwordLoadouts.EffectiveChoiceIndex(Ogre(), 2));
    }
    [Fact]
    public void Resolve_KeepsDuplicatesAndOrder_AndSkipsUnknownIds()
    {
        var items = HiredSwordLoadouts.Resolve([Sword.Id, 99, Sword.Id, Club.Id], Catalogue);

        Assert.Equal(["Sword", "Sword", "Club"], Names(items));
    }
}

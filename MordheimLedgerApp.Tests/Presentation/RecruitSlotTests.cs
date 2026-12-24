using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Une recrue en brouillon : sous-onglets, guerrier déjà en base et profil saisi.</summary>
[Collection(AppTextCollection.Name)]
public class RecruitSlotTests
{
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée" };
    private static readonly EquipmentItem Axe = new() { Id = 2, Name = "Hache" };

    private static WarriorArchetype Champion() => new()
    {
        Id = 10,
        Name = "Champion",
        IsHero = true,
        CanUseEquipment = false,
        Movement = 4,
        WeaponSkill = 4,
        BallisticSkill = 3,
        Strength = 3,
        Toughness = 3,
        Wounds = 1,
        Initiative = 3,
        Attacks = 1,
        Leadership = 7,
    };

    private static WarriorNameSlot Slot(WarriorArchetype archetype, bool isExistingWarband = false, bool isEditingWarband = false, Warrior? existing = null) =>
        new(new WarriorRecruitRow(archetype, AppText.Instance, isEditingWarband), isExistingWarband, existing);

    private static bool[] Sections(RecruitSlot slot) =>
    [
        slot.IsEquipmentSection, slot.IsSkillsSection, slot.IsSpellsSection, slot.IsXpSection, slot.IsMutationsSection, slot.IsInjuriesSection,
        slot.IsProfileSection,
    ];

    /// <summary>Un seul sous-onglet actif à la fois.</summary>
    [Fact]
    public void Sections_OneAtATime()
    {
        var slot = Slot(Champion());
        System.Windows.Input.ICommand[] commands =
        [
            slot.ShowEquipmentSectionCommand, slot.ShowSkillsSectionCommand, slot.ShowSpellsSectionCommand, slot.ShowXpSectionCommand,
            slot.ShowMutationsSectionCommand, slot.ShowInjuriesSectionCommand, slot.ShowProfileSectionCommand,
        ];

        for (var i = 0; i < commands.Length; i++)
        {
            commands[i].Execute(null);
            Assert.Equal([i], Sections(slot).Select((active, index) => (active, index)).Where(s => s.active).Select(s => s.index));
        }
    }

    [Fact]
    public void Tabs_HiddenWithoutAnythingToShow()
    {
        var spellcaster = Champion();
        spellcaster.IsSpellcaster = true;
        var mutant = Champion();
        mutant.CanBuyMutations = true;
        var armed = Champion();
        armed.CanUseEquipment = true;

        Assert.False(Slot(Champion()).ShowTabsView);
        Assert.All([Slot(spellcaster), Slot(mutant), Slot(armed), Slot(Champion(), isExistingWarband: true), Slot(Champion(), isEditingWarband: true)],
            slot => Assert.True(slot.ShowTabsView));
        Assert.Equal((2, 4, 0), (Slot(spellcaster).SelectedSection, Slot(mutant).SelectedSection, Slot(armed).SelectedSection));
    }

    [Fact]
    public void Equipment_SummarizedAndAnnounced()
    {
        var slot = Slot(Champion());
        var log = new PropertyChangedLog(slot);

        slot.Equipment.Add(new EquipmentPick(Sword, null));
        slot.Equipment.Add(new EquipmentPick(Axe, null));
        Assert.False(slot.HasSpells);
        slot.Spells.Add(new Spell { Name = "Feu" });

        Assert.Equal("Épée, Hache", slot.EquipmentSummary);
        Assert.True(slot.HasSpells);
        Assert.True(log.Raised(nameof(slot.EquipmentSummary)) && log.Raised(nameof(slot.HasSpells)));
    }

    /// <summary>Un guerrier déjà en base garde ce qu'il a ; son équipement est marqué comme déjà payé.</summary>
    [Fact]
    public void ExistingWarrior_KeepsWhatHeHas()
    {
        var blessing = new SpecialRule { Id = 51, Name = "Bénie" };
        var warrior = new Warrior
        {
            Id = 3,
            Name = "Karl",
            HeadCount = 2,
            Experience = 9,
            Movement = 4,
            Leadership = 8,
            Equipment = [new WarriorEquipment { Id = 21, Item = Sword, BlessingRule = blessing }],
            Skills = [new WarriorSkill { Item = new Skill { Name = "Esquive" } }],
            Spells = [new WarriorSpell { Item = new Spell { Name = "Feu" } }],
            Mutations = [new WarriorMutation { Item = new Mutation { Name = "Tentacule" } }],
            Injuries = [new WarriorInjury { Item = new Injury { Name = "Borgne" } }],
        };

        var slot = Slot(Champion(), isExistingWarband: true, existing: warrior);

        Assert.Equal(("Karl", 9, 2, 8), (slot.Name, slot.Experience, slot.BaselineHeadCount, slot.Profile.Leadership));
        Assert.Equal([(Sword, (int?)21, blessing)], slot.Equipment.Select(e => (e.Item, e.ExistingId, e.BlessingRule!)));
        Assert.Equal(["Esquive", "Feu", "Tentacule", "Borgne"],
            [slot.Skills.Single().Name, slot.Spells.Single().Name, slot.Mutations.Single().Name, slot.Injuries.Single().Name]);
    }

    /// <summary>Profil recopié de la fiche papier : écrit sur le guerrier, « 2D6 » gardé en toutes lettres.</summary>
    [Fact]
    public void Profile_ModifiedThenApplied()
    {
        var profile = Slot(Champion()).Profile;
        Assert.False(profile.IsModified);

        profile.MovementInput = " 2D6 ";
        Assert.True(profile.IsModified);
        profile.ResetToBaseCommand.Execute(null);
        profile.Strength = 4;
        Assert.True(profile.IsModified);
        profile.MovementInput = " 2D6 ";

        Assert.Equal(("4  4  3  3  3  1  3  1  7", "2D6 4 3 4 3 1 3 1 7"), (profile.BaseDisplay, profile.CurrentDisplay));
        var warrior = new Warrior { Movement = 4 };
        profile.ApplyTo(warrior);
        Assert.Equal(("2D6", 4, 4), (warrior.MovementOverride, warrior.Movement, warrior.Strength));
    }
}

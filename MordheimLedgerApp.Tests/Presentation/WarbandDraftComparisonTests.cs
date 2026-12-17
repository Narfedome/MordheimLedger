using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Le garde-fou brouillon / base : chaque écart est nommé, rien n'est signalé quand les deux concordent.</summary>
public class WarbandDraftComparisonTests
{
    private static readonly EquipmentItem Sword = new() { Id = 1, Name = "Épée" };
    private static readonly SpecialRule Gromril = new() { Id = 9, Name = "Gromril", Abbreviation = "G", CostMultiplier = 3 };

    private static WarriorDraft Warrior(int id = 21, params (int ItemId, int? MaterialId, int Quantity)[] equipment) =>
        new(id, WarriorStatus.Active, 5, 1, [101], [201], [301], equipment, new CharacteristicProfile(4, 3, 3, 3, 3, 1, 3, 1, 7));

    private static WarbandDraft Draft(params WarriorDraft[] warriors)
    {
        var draft = new WarbandDraft { TreasuryInput = new PostBattleTreasuryInput { TreasuryWithGains = 100 }, Wyrdstone = 2 };
        draft.Warriors.AddRange(warriors);
        return draft;
    }

    private static WarbandSnapshot Saved(IReadOnlyList<ReserveLine>? reserve = null, params WarriorDraft[] warriors) =>
        new(7, 100, 2, reserve ?? []) { Warriors = warriors };

    [Fact]
    public void Identical_NoDifference()
    {
        var warrior = Warrior(equipment: (1, null, 1));

        Assert.Empty(WarbandDraftComparison.Differences(Draft(warrior), Saved(null, warrior)));
    }

    [Fact]
    public void TreasuryAndWyrdstone()
    {
        var differences = WarbandDraftComparison.Differences(Draft(), new WarbandSnapshot(7, 90, 3, []));

        Assert.Equal(["Trésorerie : 100 dans le brouillon, 90 en base.", "Pierre magique : 2 dans le brouillon, 3 en base."], differences);
    }

    [Fact]
    public void Reserve_ComparedByItemMaterialAndValue_LinesMerged()
    {
        var draft = Draft();
        draft.Reserve.Add(Sword, null, 1, ReserveLineOrigin.PreExisting, sourceId: 5);
        draft.Reserve.Add(Sword, null, 1, ReserveLineOrigin.Purchase);
        draft.Reserve.Add(Sword, Gromril, 1, ReserveLineOrigin.Purchase);
        ReserveLine[] saved =
        [
            new(Sword, null, 2, ReserveLineOrigin.PreExisting, 8),
            new(Sword, null, 1, ReserveLineOrigin.PreExisting, 9, foundValueOverride: 15),
        ];

        var differences = WarbandDraftComparison.Differences(draft, Saved(saved));

        Assert.Equal(["Réserve, Épée (G) : 1 dans le brouillon, 0 en base.", "Réserve, Épée, valeur 15 : 0 dans le brouillon, 1 en base."],
            differences);
    }

    [Fact]
    public void Warriors_MissingOnEitherSide()
    {
        var differences = WarbandDraftComparison.Differences(Draft(Warrior(21)), Saved(null, Warrior(22)));

        Assert.Equal(["Guerrier 21 : dans le brouillon, absent en base.", "Guerrier 22 : en base, absent du brouillon."], differences);
    }

    [Fact]
    public void Warrior_EveryField()
    {
        var inBase = Warrior(equipment: [(1, null, 1), (2, 9, 1)]) with { SkillIds = [201, 202] };
        var draft = inBase with
        {
            Status = WarriorStatus.Dead,
            Experience = 6,
            HeadCount = 2,
            Profile = inBase.Profile.With(CharacteristicField.Movement, -1),
            InjuryIds = [101, 102, 103],
            SkillIds = [],
            SpellIds = [302],
            Equipment = [(1, null, 2), (3, null, 1)],
        };

        var differences = WarbandDraftComparison.Differences(Draft(draft), Saved(null, inBase));

        Assert.Equal(
        [
            "Guerrier 21, statut : Dead dans le brouillon, Active en base.",
            "Guerrier 21, XP : 6 dans le brouillon, 5 en base.",
            "Guerrier 21, effectif : 2 dans le brouillon, 1 en base.",
            $"Guerrier 21, profil : {draft.Profile} dans le brouillon, {inBase.Profile} en base.",
            "Guerrier 21, blessures : 102, 103 en plus dans le brouillon.",
            "Guerrier 21, compétences : 201, 202 en plus en base.",
            "Guerrier 21, sorts : 302 en plus dans le brouillon.",
            "Guerrier 21, sorts : 301 en plus en base.",
            "Guerrier 21, équipement 1 : 2 dans le brouillon, 1 en base.",
            "Guerrier 21, équipement 3 : 1 dans le brouillon, 0 en base.",
            "Guerrier 21, équipement 2 (9) : 0 dans le brouillon, 1 en base.",
        ], differences);
    }

    [Fact]
    public void Warrior_SameEquipmentSplitOnTwoLines_NoDifference()
    {
        var inBase = Warrior(equipment: (1, null, 2));
        var draft = inBase with { Equipment = [(1, null, 1), (1, null, 1)] };

        Assert.Empty(WarbandDraftComparison.Differences(Draft(draft), Saved(null, inBase)));
    }
}

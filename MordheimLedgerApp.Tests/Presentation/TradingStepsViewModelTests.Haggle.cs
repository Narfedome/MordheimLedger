using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Marchandage : une réduction par Héros qui l'a, sur un achat de l'après-bataille au choix.</summary>
public partial class TradingStepsViewModelTests
{
    /// <summary>Marchandage (livre p. 122) : -2D6 CO sur un achat, 1 CO au moins.</summary>
    private static WarriorSkill Haggle() => new()
    {
        Item = new Skill
        {
            Id = 72,
            Name = "Marchandage",
            Effects = [new SkillEffect { Moment = EffectMoment.Purchase, Kind = EffectKind.Discount, Value = "2D6", MinimumPrice = 1 }],
        },
    };

    private TradingStepsViewModel OpenWithHaggle(int treasury = 100)
    {
        _karl.Warrior.Skills.Add(Haggle());
        return Open(treasury);
    }

    private static HaggleRow Use(HaggleRow row, string roll)
    {
        row.UseCommand.Execute(null);
        row.Usage.Roll = roll;
        return row;
    }

    /// <summary>Formule illisible ou démesurée, reçue par fichier ou QR : rien n'est lancé, le joueur tape son résultat.</summary>
    [Theory]
    [InlineData("deux dés")]
    [InlineData("2000000000D6")]
    public void Haggle_RefusedFormula_LeavesTheRollToThePlayer(string formula)
    {
        var skill = Haggle();
        skill.Item.Effects[0].Value = formula;
        _karl.Warrior.Skills.Add(skill);
        var vm = Open(100);
        Find(vm.RareItemSearchEntries[0], Bow);
        vm.PrepareHaggle();
        var usage = vm.RareItemSearchEntries[0].HaggleRows.Single().Usage;

        vm.RollDiscount(usage);

        Assert.Equal(string.Empty, usage.Roll);
    }

    /// <summary>La réduction se place sur chaque genre d'achat : objet rare, achat pour la réserve, équipement d'une recrue.</summary>
    [Fact]
    public void Haggle_AppliedToEveryPurchase()
    {
        var vm = OpenWithHaggle(100);
        Find(vm.RareItemSearchEntries[0], Bow);
        Buy(vm, Sword);
        _recruits.RecruitPurchases[new EquipmentPick(Shade, null)] = 35;
        vm.PrepareHaggle();

        var rare = Use(vm.RareItemSearchEntries[0].HaggleRows.Single(), "7");
        Assert.Equal("Arc elfique : 35 → 28 CO", rare.Subtitle);
        Assert.Equal(62, _session.Draft(DraftStage.Final).Treasury);
        Assert.Equal(7, vm.HaggleSavingsOn(vm.RareItemSearchEntries[0]));

        var reserve = Use(vm.ReserveHaggleRows.Single(), "7");
        Assert.Equal("Épée : 10 → 3 CO", reserve.Subtitle);
        Assert.Equal((7, 3), (vm.ReserveHaggleSavings, vm.PurchasedReserveItemsCost));

        var recruit = Use(vm.RecruitHaggleRows.Single(), "12");
        Assert.Equal("Ombre cramoisie : 35 → 23 CO", recruit.Subtitle);
        Assert.Equal(67, _session.Draft(DraftStage.Final).Treasury);
        Assert.Equal((0, 0), (vm.HaggleSavingsOn(vm.RareItemSearchEntries[0]), vm.ReserveHaggleSavings));
    }

    /// <summary>L'économie ne compte qu'au solde final : l'or disponible après l'Exploration ne la connaît pas.</summary>
    [Fact]
    public void Haggle_SavingsOnlyInTheFinalTreasury()
    {
        var vm = OpenWithHaggle(100);
        Find(vm.RareItemSearchEntries[0], Bow);
        vm.PrepareHaggle();

        Use(vm.RareItemSearchEntries[0].HaggleRows.Single(), "7");

        Assert.Equal((65, 72), (_session.Draft(DraftStage.BeforeSales).Treasury, _session.Draft(DraftStage.Final).Treasury));
    }

    /// <summary>« Utiliser ici » ailleurs déplace la réduction avec son jet ; la ligne quittée dit où elle est.</summary>
    [Fact]
    public void Haggle_MovedToAnotherPurchase_KeepsItsRoll()
    {
        var vm = OpenWithHaggle(100);
        Find(vm.RareItemSearchEntries[0], Bow);
        Find(vm.RareItemSearchEntries[1], Shade);
        vm.PrepareHaggle();
        var first = vm.RareItemSearchEntries[0].HaggleRows.Single();
        var second = vm.RareItemSearchEntries[1].HaggleRows.Single();
        Assert.Equal("−2D6 CO sur un achat, min. 1 CO", first.Subtitle);
        Use(first, "7");
        Assert.Equal("en cours d'utilisation ailleurs", second.Subtitle);

        second.UseCommand.Execute(null);

        Assert.True(first.IsUsedElsewhere);
        Assert.True(first.CanUseHere);
        Assert.Equal("Déjà utilisé à l'étape Objets rares, sur Ombre cramoisie. L'utiliser ici le retire de Ombre cramoisie, qui repasse à 35 CO.", first.Warning);
        Assert.Equal("Ombre cramoisie : 35 → 28 CO", second.Subtitle);
        Assert.Equal(37, _session.Draft(DraftStage.Final).Treasury);

        second.ReleaseCommand.Execute(null);

        Assert.False(second.IsUsedHere);
        Assert.Null(first.Warning);
        Assert.Equal(30, _session.Draft(DraftStage.Final).Treasury);
    }

    /// <summary>L'achat décoché, la réduction est ignorée ; recoché, elle revient.</summary>
    [Fact]
    public void Haggle_PurchaseUnchecked_IgnoredThenBack()
    {
        var vm = OpenWithHaggle(100);
        var entry = Find(vm.RareItemSearchEntries[0], Bow);
        vm.PrepareHaggle();
        var row = Use(entry.HaggleRows.Single(), "7");

        entry.WantsToBuy = false;

        Assert.Equal(100, _session.Draft(DraftStage.Final).Treasury);
        Assert.False(row.CanUseHere);
        row.UseCommand.Execute(null);
        entry.WantsToBuy = true;
        Assert.Equal(72, _session.Draft(DraftStage.Final).Treasury);
    }

    /// <summary>Les recherches qui disparaissent (promotion annulée) ne déplacent pas une réduction d'un achat à un autre.</summary>
    [Fact]
    public void Haggle_SearchRemoved_DiscountStaysOnItsPurchase()
    {
        var hans = Row(new Warrior { Name = "Hans", IsHero = true, Initiative = 3 });
        var peter = Row(new Warrior { Name = "Peter", IsHero = true, Initiative = 3 });
        var vm = OpenWithHaggle(200);
        vm.AddSearch(hans);
        vm.AddSearch(peter);
        Find(vm.RareItemSearchEntries[2], Bow);
        Find(vm.RareItemSearchEntries[3], Map).PriceRoll = "1";
        vm.PrepareHaggle();
        Use(vm.RareItemSearchEntries[3].HaggleRows.Single(), "7");

        vm.RemoveSearch(hans);

        Assert.Equal(7, vm.HaggleSavingsOn(vm.RareItemSearchEntries[2]));
        Assert.Equal(186, _session.Draft(DraftStage.Final).Treasury);
    }

    /// <summary>Une recherche apparue après l'ouverture des lignes (Héros promu) a aussi sa ligne Marchandage, et le jet déjà
    /// fait est gardé.</summary>
    [Fact]
    public void Haggle_SearchAddedLater_GetsItsRow()
    {
        var vm = OpenWithHaggle(100);
        vm.PrepareHaggle();
        vm.RareItemSearchEntries[0].HaggleRows.Single().Usage.Roll = "7";

        vm.AddSearch(Row(new Warrior { Name = "Hans", IsHero = true, Initiative = 3 }));
        vm.PrepareHaggle();

        Find(vm.RareItemSearchEntries[2], Bow);
        Assert.Equal("7", Assert.Single(vm.RareItemSearchEntries[2].HaggleRows).Usage.Roll);
        Assert.Single(vm.RareItemSearchEntries[0].HaggleRows);
    }

    /// <summary>Le Héros meurt (retour en arrière) : sa réduction disparaît ; revenu, il la retrouve sur le même achat.</summary>
    [Fact]
    public void Haggle_HeroDies_DiscountGoneThenBack()
    {
        var vm = OpenWithHaggle(100);
        Find(vm.RareItemSearchEntries[1], Bow);
        vm.PrepareHaggle();
        Use(vm.RareItemSearchEntries[1].HaggleRows.Single(), "7");

        _karl.IsKilledByExploration = true;
        vm.PrepareHaggle();
        Assert.Empty(vm.RareItemSearchEntries[1].HaggleRows);
        Assert.Equal(65, _session.Draft(DraftStage.Final).Treasury);

        _karl.IsKilledByExploration = false;
        vm.PrepareHaggle();
        Assert.Equal("Arc elfique : 35 → 28 CO", vm.RareItemSearchEntries[1].HaggleRows.Single().Subtitle);
    }

    /// <summary>Deux Marchandages ne se cumulent pas sur le même achat.</summary>
    [Fact]
    public void Haggle_TwoHeroes_NotOnTheSamePurchase()
    {
        _otto.Warrior.Skills.Add(Haggle());
        var vm = OpenWithHaggle(100);
        var entry = Find(vm.RareItemSearchEntries[0], Bow);
        vm.PrepareHaggle();
        Assert.Equal(["Marchandage · Karl", "Marchandage · Otto"], entry.HaggleRows.Select(r => r.Title));

        Use(entry.HaggleRows[0], "7");

        Assert.False(entry.HaggleRows[1].CanUseHere);
        Use(entry.HaggleRows[1], "7");
        Assert.Equal(72, _session.Draft(DraftStage.Final).Treasury);
    }

    /// <summary>Plusieurs achats possibles : le joueur choisit dans une liste ; fermer la liste ne change rien.</summary>
    [Fact]
    public void Haggle_SeveralPurchases_AsksWhich()
    {
        var vm = OpenWithHaggle(100);
        Buy(vm, Sword, Shade);
        vm.PrepareHaggle();
        var row = vm.ReserveHaggleRows.Single();

        row.UseCommand.Execute(null);
        Assert.False(row.IsUsedHere);
        _dialogs.ActionSheetChoice = options =>
        {
            Assert.Equal(["Épée · 10 CO", "Ombre cramoisie · 35 CO"], options);
            return 1;
        };
        row.UseCommand.Execute(null);

        Assert.Equal(["Sur quel achat ?", "Sur quel achat ?"], _dialogs.ActionSheetTitles);
        Assert.Equal("Ombre cramoisie : 35 CO, lancez la réduction", row.Subtitle);
    }

    /// <summary>Sans achat à réduire, les lignes des étapes Achat et Recrutement ne s'affichent pas ; ce qu'une recrue prend
    /// dans la réserve n'est pas un achat.</summary>
    [Fact]
    public void Haggle_NothingToDiscount_RowsHidden()
    {
        var vm = OpenWithHaggle(100);
        _recruits.RecruitPurchases[new EquipmentPick(Sword, null)] = 0;
        vm.PrepareHaggle();
        Assert.Equal((false, false), (vm.HasReserveHaggleRows, vm.HasRecruitHaggleRows));
        var log = new PropertyChangedLog(vm);

        Buy(vm, Sword);
        _recruits.RecruitPurchases[new EquipmentPick(Shade, null)] = 35;
        vm.RefreshTreasury();

        Assert.Equal((true, true), (vm.HasReserveHaggleRows, vm.HasRecruitHaggleRows));
        Assert.True(log.Raised(nameof(vm.HasReserveHaggleRows)));
        Assert.True(log.Raised(nameof(vm.HasRecruitHaggleRows)));
    }

    [Fact]
    public void Haggle_WithoutTheSkill_NoRow()
    {
        var vm = Open(100);
        Find(vm.RareItemSearchEntries[0], Bow);
        vm.PrepareHaggle();

        Assert.Empty(vm.RareItemSearchEntries[0].HaggleRows);
        Assert.False(vm.HasReserveHaggleRows);
    }

    [Fact]
    public void Haggle_AutoRoll_StaysWithinTheFormula()
    {
        var vm = OpenWithHaggle();
        vm.PrepareHaggle();
        var row = vm.ReserveHaggleRows.Single();

        for (var i = 0; i < 50; i++)
        {
            row.RollDiceCommand.Execute(null);
            Assert.InRange(row.Usage.RollValue!.Value, 2, 12);
        }
    }

    /// <summary>L'économie figée avant l'enregistrement est rendue à la trésorerie, avec sa phrase ; une réduction pas encore jetée
    /// n'en a pas.</summary>
    [Fact]
    public async Task Haggle_Saved_GivesTheGoldBack()
    {
        var vm = OpenWithHaggle(100);
        Find(vm.RareItemSearchEntries[0], Bow);
        vm.PrepareHaggle();
        var row = vm.RareItemSearchEntries[0].HaggleRows.Single();
        row.UseCommand.Execute(null);
        Assert.Empty(vm.CurrentHaggleSavings());
        row.Usage.Roll = "7";

        var context = new SaveContext { Language = "fr", FinalDraft = _session.Draft(DraftStage.Final), HaggleSavings = vm.CurrentHaggleSavings() };
        row.ReleaseCommand.Execute(null);
        await vm.SaveSteps.Single(s => s.Name == SaveStepName.HaggleSavings).RunAsync(context);

        Assert.Equal(["Marchandage : 7 CO économisées sur Arc elfique."], context.Sentences);
        Assert.Equal(107, _warband.Treasury);
    }

    /// <summary>Placer, jeter, retirer : l'assistant relit le solde à chaque fois, et la ligne tout ce qu'elle affiche.</summary>
    [Fact]
    public void Haggle_EveryDecision_RefreshesTheBalanceAndTheRow()
    {
        var vm = OpenWithHaggle(100);
        var entry = Find(vm.RareItemSearchEntries[0], Bow);
        var balance = new PropertyChangedLog(_session);
        vm.PrepareHaggle();
        Assert.True(balance.Raised(nameof(_session.Draft)));
        var row = entry.HaggleRows.Single();
        var log = new PropertyChangedLog(row);

        foreach (var decide in new Action[] { () => row.UseCommand.Execute(null), () => row.Usage.Roll = "7", () => row.ReleaseCommand.Execute(null) })
        {
            balance.Clear();
            log.Clear();
            decide();
            Assert.True(balance.Raised(nameof(_session.Draft)));
            string[] shown = [nameof(row.IsUsedHere), nameof(row.IsUsedElsewhere), nameof(row.CanUseHere), nameof(row.Subtitle), nameof(row.Warning), nameof(row.HasWarning)];
            Assert.All(shown, name => Assert.True(log.Raised(name), name));
        }
    }

    /// <summary>Rouvrir l'étape sans rien changer garde les lignes affichées ; un Héros mort entre-temps les reconstruit, sans
    /// doublon.</summary>
    [Fact]
    public void Haggle_StepReopened_RowsNeverDoubled()
    {
        var vm = OpenWithHaggle(100);
        vm.PrepareHaggle();
        var row = vm.ReserveHaggleRows.Single();
        vm.PrepareHaggle();
        Assert.Same(row, vm.ReserveHaggleRows.Single());

        _otto.IsKilledByExploration = true;
        vm.PrepareHaggle();

        Assert.Equal((1, 1), (vm.ReserveHaggleRows.Count, vm.RecruitHaggleRows.Count));
        Assert.Equal(("", null), (vm.ReserveHaggleRows[0].Usage.Roll, vm.ReserveHaggleRows[0].Usage.RollValue));
    }

    /// <summary>La ligne quittée nomme l'étape où la réduction est placée.</summary>
    [Theory]
    [InlineData(false, "Déjà utilisé à l'étape Achat")]
    [InlineData(true, "Déjà utilisé à l'étape Recrutement")]
    public void Haggle_UsedElsewhere_NamesTheStep(bool onRecruit, string warning)
    {
        var vm = OpenWithHaggle(100);
        var entry = Find(vm.RareItemSearchEntries[0], Bow);
        Buy(vm, Sword);
        _recruits.RecruitPurchases[new EquipmentPick(Shade, null)] = 35;
        vm.PrepareHaggle();
        var left = entry.HaggleRows.Single();
        Assert.False(left.HasWarning);

        Use((onRecruit ? vm.RecruitHaggleRows : vm.ReserveHaggleRows).Single(), "7");

        Assert.True(left.HasWarning);
        Assert.StartsWith(warning, left.Warning);
    }

    /// <summary>Un achat gratuit (première dague) n'a pas de prix à réduire.</summary>
    [Fact]
    public void Haggle_FreePurchase_NotOffered()
    {
        var vm = OpenWithHaggle(100);
        Buy(vm, new EquipmentItem { Id = 9, Name = "Bâton", Cost = 0 });
        vm.PrepareHaggle();

        Assert.False(vm.HasReserveHaggleRows);
        Assert.False(vm.ReserveHaggleRows.Single().CanUseHere);
    }

    /// <summary>Un jet hors de 2D6 est ignoré.</summary>
    [Theory]
    [InlineData("1", 100 - 35)]
    [InlineData("13", 100 - 35)]
    [InlineData("2", 100 - 33)]
    [InlineData("12", 100 - 23)]
    public void Haggle_RollOutsideTheFormula_Ignored(string roll, int treasury)
    {
        var vm = OpenWithHaggle(100);
        Find(vm.RareItemSearchEntries[0], Bow);
        vm.PrepareHaggle();

        Use(vm.RareItemSearchEntries[0].HaggleRows.Single(), roll);

        Assert.Equal(treasury, _session.Draft(DraftStage.Final).Treasury);
    }

    /// <summary>Premier achat de la liste choisi.</summary>
    [Fact]
    public void Haggle_SeveralPurchases_FirstOne()
    {
        var vm = OpenWithHaggle(100);
        Buy(vm, Sword, Shade);
        vm.PrepareHaggle();
        _dialogs.ActionSheetChoice = _ => 0;

        vm.ReserveHaggleRows.Single().UseCommand.Execute(null);

        Assert.Equal("Épée : 10 CO, lancez la réduction", vm.ReserveHaggleRows.Single().Subtitle);
    }

    /// <summary>Karl meurt après avoir placé sa réduction sur l'arc : Otto peut y mettre la sienne. Karl revenu, l'arc garde la
    /// dernière placée ; la sienne est libre, avec son jet.</summary>
    [Fact]
    public void Haggle_HeroDies_PurchaseFreeForTheOthers()
    {
        _otto.Warrior.Skills.Add(Haggle());
        var vm = OpenWithHaggle(100);
        var bow = Find(vm.RareItemSearchEntries[1], Bow);
        vm.PrepareHaggle();
        Use(bow.HaggleRows[0], "7");

        _karl.IsKilledByExploration = true;
        vm.PrepareHaggle();
        var otto = bow.HaggleRows.Single();
        Assert.True(otto.CanUseHere);
        Use(otto, "5");
        Assert.Equal(70, _session.Draft(DraftStage.Final).Treasury);

        _karl.IsKilledByExploration = false;
        vm.PrepareHaggle();

        Assert.Equal(70, _session.Draft(DraftStage.Final).Treasury);
        Assert.Equal("Arc elfique : 35 → 30 CO", bow.HaggleRows[1].Subtitle);
        Assert.Equal((false, false, false, "7"), (bow.HaggleRows[0].IsUsedHere, bow.HaggleRows[0].IsUsedElsewhere, bow.HaggleRows[0].CanUseHere, bow.HaggleRows[0].Usage.Roll));
    }
}

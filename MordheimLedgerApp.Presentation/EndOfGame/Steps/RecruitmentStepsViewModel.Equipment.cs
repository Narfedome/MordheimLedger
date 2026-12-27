using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Équipement et mutations d'un Héros recruté ou d'un nouveau groupe d'Hommes de main : la réserve d'abord, puis l'achat
/// d'objets communs (livre : « can only buy Common items… freely »). Un solde négatif bloque Suivant, jamais le choix.</summary>
public sealed partial class RecruitmentStepsViewModel
{
    private IEnumerable<RecruitSlot> Recruits => RecruitRows.SelectMany(r => r.NameSlots.Cast<RecruitSlot>().Concat(r.HenchmanGroupDrafts));

    /// <summary>Figurines qui reçoivent chacune un exemplaire.</summary>
    private static int ModelsOf(RecruitSlot recruit) => recruit is HenchmanGroupDraft group ? group.Count : 1;

    public IEnumerable<EquipmentPick> RecruitPurchases =>
        RecruitedHeroes.SelectMany(_recruitedWith).Concat(NewHenchmanGroups.SelectMany(g => g.Equipment));

    public int RecruitPurchaseCost(EquipmentPick pick) => RecruitPicks.Cost(pick, ServedReservePicks());

    /// <summary>Ligne de la réserve qui couvre toutes les figurines d'une recrue, après tout ce que le recrutement a déjà pris ;
    /// null si l'objet s'achète.</summary>
    private ReserveLine? FindInReserve(int itemId, int models)
    {
        var reserve = Session.Draft(DraftStage.AfterRecruitment).Reserve;
        var pool = reserve.ToPool();
        return reserve.Lines.FirstOrDefault(l => l.Item.Id == itemId && pool[(l.Item.Id, l.MaterialRule?.Id)] >= models);
    }

    /// <summary>Ouvre le sélecteur sur la liste d'équipement du type recruté (FAQ : « you must always equip any newly hired warriors
    /// using the equipment list from your warband »), réserve en tête. Un objet que la réserve couvre pour toute la recrue en vient,
    /// avec son matériau et avant toute idée de dague gratuite ; sinon il s'achète, sans matériau (Gromril et Ithilmar sont
    /// rares).</summary>
    [RelayCommand]
    private async Task AddRecruitEquipment(object target)
    {
        if (target is not RecruitSlot recruit) return;

        var archetype = recruit.Row.Archetype;
        var models = ModelsOf(recruit);
        var reserve = Session.Draft(DraftStage.AfterRecruitment).Reserve.ToPool()
            .GroupBy(entry => entry.Key.ItemId)
            .ToDictionary(g => g.Key, g => (g.Sum(entry => entry.Value), FindInReserve(g.Key, models)?.MaterialRule));
        var items = await Dialogs.PickRecruitEquipmentAsync(WarbandArchetype.Id, archetype.EquipmentListId, archetype.Id, RemainingTreasury, models,
            HasDagger(recruit), reserve);

        foreach (var item in items)
        {
            recruit.Equipment.Add(FindInReserve(item.Id, models) is { } line
                ? new EquipmentPick(item, line.MaterialRule) { FromReserve = true }
                : new EquipmentPick(item, materialRule: null) { IsFree = EquipmentPricing.IsFreeDaggerEligible(item.IsFreeDagger, HasDagger(recruit)) });
            Session.NotifyDecisionsChanged();
        }
    }

    private static bool HasDagger(RecruitSlot recruit) => recruit.Equipment.Any(p => p.Item.IsFreeDagger);

    [RelayCommand]
    private void RemoveRecruitEquipment(EquipmentPick pick)
    {
        if (Recruits.Any(r => r.Equipment.Remove(pick))) Session.NotifyDecisionsChanged();
    }

    [RelayCommand]
    private Task ShowRecruitEquipmentDetail(EquipmentPick pick) => Dialogs.ShowEquipmentDetailAsync(pick.Item, pick.MaterialRule);

    [RelayCommand]
    private async Task AddRecruitMutation(object target)
    {
        if (target is not RecruitSlot recruit) return;

        foreach (var mutation in await Dialogs.PickMutationsAsync(WarbandArchetype.Id, RemainingTreasury, ModelsOf(recruit), recruit.Mutations.ToList()))
            recruit.Mutations.Add(mutation);
        Session.NotifyDecisionsChanged();
        // Une mutation obligatoire réclamée par Suivant vient peut-être d'être achetée.
        if (recruit is WarriorNameSlot hero && RecruitHeroDetailError is not null) CanGoNextOnHeroDetail(hero);
    }

    [RelayCommand]
    private void RemoveRecruitMutation(Mutation mutation)
    {
        if (Recruits.Any(r => r.Mutations.Remove(mutation))) Session.NotifyDecisionsChanged();
    }

    [RelayCommand]
    private Task ShowRecruitMutationDetail(Mutation mutation) => Dialogs.ShowMutationDetailAsync(mutation);

    /// <summary>Limite d'armes par guerrier (WeaponLimits) dépassée sur l'étape qu'on quitte par Suivant : un message par recrue
    /// fautive, jamais un blocage. Pas à l'ajout : un message ouvert pendant que la page du sélecteur se ferme ne s'affiche
    /// pas.</summary>
    public async Task WarnOfWeaponLimitsAsync(StepKind kind, WarriorNameSlot? hero)
    {
        IEnumerable<(RecruitSlot Recruit, string Name)> recruits = kind switch
        {
            StepKind.RecruitHeroDetail when hero is not null => [(hero, hero.Name.Length > 0 ? hero.Name : hero.ArchetypeLabel)],
            StepKind.RecruitHenchmenEquipment => NewHenchmanGroups.Select(g => ((RecruitSlot)g, g.Name)).ToList(),
            _ => [],
        };
        foreach (var (recruit, name) in recruits)
            if (WeaponLimits.ExceedsLimits(recruit.Equipment.Select(p => p.Item)))
                await Dialogs.ShowInfoAsync(Loc["WarbandsWeaponLimitWarningTitle"], string.Format(Loc["WarbandsWeaponLimitWarningMessage"], name));
    }
}

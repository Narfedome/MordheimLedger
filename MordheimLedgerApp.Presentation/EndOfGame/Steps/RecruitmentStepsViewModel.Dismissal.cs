using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Étape Renvoyer (livre, « Disbanding a Warband » et FAQ : « you are allowed to dismiss any warrior at any time during
/// the post-battle sequence… you can first transfer the wounded warrior's weapons and gear to your stash »), juste avant
/// Achat/Vente. Un Héros se coche, un groupe d'Hommes de main se renvoie figurine par figurine : chacune rend son équipement
/// (la quantité d'une ligne vaut pour une figurine).</summary>
public sealed partial class RecruitmentStepsViewModel
{
    /// <summary>Ni Franc-Tireur ni Dramatis Persona (ils ont leur propre renvoi), ni mort de la bataille.</summary>
    public IEnumerable<WarriorOutcomeRow> DismissibleWarriorRows => _rows.Where(r => r.CanBeDismissed);

    [RelayCommand]
    private void IncrementDismiss(WarriorOutcomeRow row) => row.DismissCount = Math.Min(row.DismissibleHeadCount, row.DismissCount + 1);

    [RelayCommand]
    private void DecrementDismiss(WarriorOutcomeRow row) => row.DismissCount = Math.Max(0, row.DismissCount - 1);

    /// <summary>Ce que les renvoyés rendent à la réserve, sans ce que la partie a consommé ; un dépouillé n'a plus rien.</summary>
    private IEnumerable<ReserveInflow> PendingDismissedEquipment(WarbandDraft draft) => _rows.Where(r => r.EffectiveDismissCount > 0 && !r.LosesAllEquipment)
        .SelectMany(r => r.Warrior.Equipment.Where(e => draft.CopiesLeft(e) > 0)
            .Select(e => new ReserveInflow(e.Item, e.MaterialRule, draft.CopiesLeft(e) * r.EffectiveDismissCount, e.FoundValueOverride)));

    /// <summary>« Équipement récupéré », une puce par objet et matériau.</summary>
    public IEnumerable<DismissedEquipmentChip> RecoveredDismissedEquipmentChips => PendingDismissedEquipment(Session.Draft(DraftStage.AfterExploration))
        .GroupBy(e => (e.Item.Id, MaterialRuleId: e.MaterialRule?.Id))
        .Select(g => new DismissedEquipmentChip(g.First().Item, g.First().MaterialRule, g.Sum(e => e.Quantity)));

    [RelayCommand]
    private Task ShowDismissedEquipmentDetail(DismissedEquipmentChip chip) => Dialogs.ShowEquipmentDetailAsync(chip.Item, chip.MaterialRule);

    /// <summary>Équipement rendu, au stade BeforeSales. L'assistant l'enregistre à sa place, après les objets rares achetés et avant
    /// les achats du groupe Commerce.</summary>
    public IDraftContributor DismissalContributor => new DelegateDraftContributor(DraftStage.BeforeSales, draft =>
    {
        foreach (var inflow in PendingDismissedEquipment(draft))
            draft.Reserve.Add(inflow, ReserveLineOrigin.Dismissal);
    });

    /// <summary>Un renvoi libère une place et enrichit la réserve ; un groupe mort ou renvoyé en entier n'est plus à renforcer. Relu de
    /// même quand le guerrier revient. Appelée aussi par l'assistant pour un Héros promu, qui n'a pas de ligne ici.</summary>
    public void RefreshDepartures()
    {
        OnPropertyChanged(nameof(RecoveredDismissedEquipmentChips));
        RefreshEligibility();
        RefreshHenchmanTopUps();
        OnPropertyChanged(nameof(LivingHenchmanTopUps));
        OnPropertyChanged(nameof(HasExistingHenchmanGroups));
        NotifyVeteranBudgetChanged();
        Session.NotifyDecisionsChanged();
    }
}

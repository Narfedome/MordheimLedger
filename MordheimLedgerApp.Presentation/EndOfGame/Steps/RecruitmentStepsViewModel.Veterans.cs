using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Vétérans : le jet de 2D6 (livre, étape 5) et les recrues qu'il ajoute aux groupes d'Hommes de main de la bande. Leur
/// équipement n'est jamais un choix : « New Henchmen must be armed and equipped in the same way as existing members of the
/// group ».</summary>
public sealed partial class RecruitmentStepsViewModel
{
    /// <summary>Total du jet, points d'Expérience de vétérans disponibles pour cette séquence seulement (livre p. 144 : rien ne se
    /// cumule d'une partie à l'autre).</summary>
    [ObservableProperty]
    private string? veteranExperienceRoll;

    [ObservableProperty]
    private string? veteranExperienceRollError;

    [RelayCommand]
    private void AutoRollVeteranExperience() => VeteranExperienceRoll = (Random.Shared.Next(1, 7) + Random.Shared.Next(1, 7)).ToString();

    partial void OnVeteranExperienceRollChanged(string? value)
    {
        VeteranExperienceRollError = null;
        NotifyVeteranBudgetChanged();
    }

    /// <summary>Une ligne par groupe d'Hommes de main engagé, construite à l'ouverture. Un groupe mort ou renvoyé la garde, il peut
    /// revenir par Précédent : tout le reste lit <see cref="LivingHenchmanTopUps"/>.</summary>
    public ObservableCollection<ExistingHenchmanTopUp> ExistingHenchmanTopUps { get; } = new();

    /// <summary>Groupes qu'on peut encore renforcer : ni morts ni renvoyés en entier. Le renfort d'un groupe renvoyé est ignoré sans
    /// être effacé, il revient si le renvoi est annulé.</summary>
    public IEnumerable<ExistingHenchmanTopUp> LivingHenchmanTopUps => LivingIn(Session.Draft(DraftStage.AfterSales));

    private IEnumerable<ExistingHenchmanTopUp> LivingIn(WarbandDraft afterSales) =>
        ExistingHenchmanTopUps.Where(t => t.Row.ModelsLeft(afterSales) > 0);

    public bool HasExistingHenchmanGroups => LivingHenchmanTopUps.Any();

    /// <summary>Ce que le jet permet encore (livre : « you can hire as many warriors as you wish, as long as their combined
    /// Experience does not exceed your dice roll »). Un nouveau groupe n'y touche pas.</summary>
    public int RemainingVeteranBudget =>
        (int.TryParse(VeteranExperienceRoll, out var roll) ? roll : 0) - LivingHenchmanTopUps.Sum(t => t.AddCount * t.GroupExperience);

    public string RecruitHenchmenExistingHintDisplay => string.Format(Loc["EndOfGameRecruitHenchmenExistingHint"], RemainingVeteranBudget);

    private void LoadHenchmanTopUps()
    {
        foreach (var row in _rows.Where(r => !r.Warrior.IsHero))
            if (RecruitRows.FirstOrDefault(r => r.Archetype.Id == row.Warrior.WarriorArchetypeId) is { } archetypeRow)
                ExistingHenchmanTopUps.Add(new ExistingHenchmanTopUp(row, archetypeRow, Loc));
        RefreshHenchmanTopUps();
    }

    /// <summary>Compteur, équipement et détail de coût de chaque groupe : ils se partagent la réserve, un renfort de l'un change le coût de
    /// l'autre.</summary>
    private void RefreshHenchmanTopUps()
    {
        var plans = PlanTopUps();
        var afterSales = Session.Draft(DraftStage.AfterSales);
        foreach (var topUp in ExistingHenchmanTopUps)
        {
            topUp.CurrentEquipment = EquipmentAfterSales(topUp.Row.Warrior, afterSales);
            topUp.ExistingCountForType = ExistingCountForArchetype(topUp.WarriorArchetypeId);
            topUp.Breakdown = BreakdownOf(topUp, plans.GetValueOrDefault(topUp, []));
        }
    }

    [RelayCommand]
    private void IncrementHenchmanTopUp(ExistingHenchmanTopUp topUp)
    {
        if (!LivingHenchmanTopUps.Contains(topUp) || topUp.GroupExperience > RemainingVeteranBudget) return;
        // isExistingWarband : seuls les maximums comptent ici, le coût dépend de la réserve et un solde négatif bloque Suivant.
        if (!RecruitmentRules.CanRecruit(ExistingCountForArchetype(topUp.WarriorArchetypeId) + topUp.AddCount, topUp.MaxCountForType,
                TotalHeadCount, WarbandArchetype.MaxWarriors, isExistingWarband: true, RemainingTreasury, cost: 0))
            return;

        ChangeTopUp(topUp, +1);
    }

    [RelayCommand]
    private void DecrementHenchmanTopUp(ExistingHenchmanTopUp topUp)
    {
        if (topUp.AddCount > 0) ChangeTopUp(topUp, -1);
    }

    private void ChangeTopUp(ExistingHenchmanTopUp topUp, int delta)
    {
        topUp.AddCount += delta;
        RefreshHenchmanTopUps();
        RefreshEligibility();
        Session.NotifyDecisionsChanged();
        NotifyVeteranBudgetChanged();
    }

    /// <summary>Une mort annule le renfort du groupe ; un retour en arrière qui la défait ne le rend pas.</summary>
    private void OnDeathStateChanged(WarriorOutcomeRow row)
    {
        var cancelled = false;
        if (row.IsDead)
        {
            foreach (var topUp in ExistingHenchmanTopUps.Where(t => ReferenceEquals(t.Row, row) && t.AddCount > 0))
            {
                topUp.AddCount = 0;
                cancelled = true;
            }
        }

        RefreshHenchmanTopUps();
        RefreshEligibility();
        if (!cancelled) return;
        Session.NotifyDecisionsChanged();
        NotifyVeteranBudgetChanged();
    }

    private void NotifyVeteranBudgetChanged()
    {
        OnPropertyChanged(nameof(RemainingVeteranBudget));
        OnPropertyChanged(nameof(RecruitHenchmenExistingHintDisplay));
    }

    /// <summary>Une ligne d'équipement d'un groupe renforcé : ce qu'en veulent les recrues, la part servie par la réserve et le
    /// coût du reste.</summary>
    private sealed record TopUpEquipmentPlan(WarriorEquipment Equipment, int NeededQty, int FromStash, int Cost);

    /// <summary>Ce que les groupes renforcés prennent dans la réserve après ventes, dans l'ordre : un exemplaire n'est jamais compté
    /// deux fois. Seule définition de ce calcul, lue par l'aperçu, le brouillon et Terminer. La quantité d'une ligne d'équipement
    /// d'un groupe vaut pour une figurine.</summary>
    private Dictionary<ExistingHenchmanTopUp, List<TopUpEquipmentPlan>> PlanTopUps()
    {
        var afterSales = Session.Draft(DraftStage.AfterSales);
        var pool = afterSales.Reserve.ToPool();
        var plans = new Dictionary<ExistingHenchmanTopUp, List<TopUpEquipmentPlan>>();
        foreach (var topUp in LivingIn(afterSales).Where(t => t.AddCount > 0))
        {
            var lines = new List<TopUpEquipmentPlan>();
            var daggersBought = 0;
            foreach (var equipment in EquipmentAfterSales(topUp.Row.Warrior, afterSales))
            {
                var neededQty = topUp.AddCount * equipment.Quantity;
                var key = (equipment.Item.Id, equipment.MaterialRule?.Id);
                var fromStash = Math.Min(pool.GetValueOrDefault(key), neededQty);
                if (fromStash > 0) pool[key] -= fromStash;
                var copiesToPay = neededQty - fromStash;
                // Une dague gratuite par recrue, comptée sur toutes les lignes de dagues du groupe, jamais avec un matériau.
                if (equipment.Item.IsFreeDagger && equipment.MaterialRule is null)
                {
                    var bought = daggersBought + copiesToPay;
                    copiesToPay = EquipmentPricing.DaggersToPay(bought, topUp.AddCount) - EquipmentPricing.DaggersToPay(daggersBought, topUp.AddCount);
                    daggersBought = bought;
                }
                var cost = copiesToPay * EquipmentPricing.CalculateCost(equipment.Item.Cost, equipment.MaterialRule?.CostMultiplier, isFree: false);
                lines.Add(new TopUpEquipmentPlan(equipment, neededQty, fromStash, cost));
            }
            plans[topUp] = lines;
        }
        return plans;
    }

    /// <summary>Ce qui reste à une figurine du groupe après les ventes : une ligne vendue en partie garde sa quantité restante.</summary>
    private static IReadOnlyList<WarriorEquipment> EquipmentAfterSales(Warrior group, WarbandDraft afterSales)
    {
        var kept = (afterSales.Warriors.FirstOrDefault(w => w.WarriorId == group.Id)?.Equipment ?? [])
            .GroupBy(e => (e.ItemId, e.MaterialId))
            .ToDictionary(g => g.Key, g => g.Sum(e => e.Quantity));
        var lines = new List<WarriorEquipment>();
        foreach (var line in group.Equipment)
        {
            var key = (line.Item.Id, line.MaterialRule?.Id);
            var quantity = Math.Min(kept.GetValueOrDefault(key), line.Quantity);
            if (quantity == 0) continue;
            kept[key] -= quantity;
            lines.Add(quantity == line.Quantity ? line : new WarriorEquipment
            {
                Id = line.Id,
                WarriorId = line.WarriorId,
                Item = line.Item,
                Quantity = quantity,
                MaterialRule = line.MaterialRule,
                BlessingRule = line.BlessingRule,
                FoundValueOverride = line.FoundValueOverride,
            });
        }
        // Même contenu : même instance, les puces affichées ne sont pas reconstruites.
        return lines.SequenceEqual(group.Equipment) ? group.Equipment : lines;
    }

    /// <summary>Recrutement, équipement et surtaxe de 2 CO par point d'Expérience du groupe, pour chaque recrue.</summary>
    private static HenchmanTopUpCostBreakdown BreakdownOf(ExistingHenchmanTopUp topUp, IReadOnlyList<TopUpEquipmentPlan> plan) => new(
        topUp.AddCount * topUp.ArchetypeCost,
        // Sans le « xN » de NameDisplay, qui est la quantité d'une figurine.
        plan.Select(p => new HenchmanEquipmentCostLine(
            p.Equipment.MaterialRule?.Abbreviation is { Length: > 0 } abbreviation ? $"{p.Equipment.Item.Name} ({abbreviation})" : p.Equipment.Item.Name,
            p.NeededQty, p.Cost, p.FromStash)).ToList(),
        topUp.AddCount * 2 * topUp.GroupExperience,
        plan.Sum(p => p.FromStash));
}

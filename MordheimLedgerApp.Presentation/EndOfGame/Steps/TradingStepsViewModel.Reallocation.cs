using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Réallouer l'équipement (livre, étape 9 : « Swap equipment between models as desired »), dernière étape avant le
/// récapitulatif : objet par objet et gratuitement, entre la réserve, les Héros, les groupes d'Hommes de main et
/// les Héros recrutés. Un groupe donne et reçoit un exemplaire par figurine ; un groupe recruté dans cette Fin de partie s'est
/// déjà servi dans la réserve et n'y figure pas.
/// Un déplacement modifie le Warrior.Equipment d'un Héros et l'équipement des recrues en mémoire (la fiche du récapitulatif les lit) et
/// s'ajoute à <see cref="_moves"/>, que le brouillon rejoue. Une ligne arrivée chez un Héros porte un id provisoire négatif
/// jusqu'à l'enregistrement.</summary>
public sealed partial class TradingStepsViewModel
{
    /// <summary>Un déplacement, dans l'ordre : l'objet, les lignes de réserve ou le guerrier quittés, le guerrier et la réserve qui
    /// le reçoivent. Les quantités d'un groupe valent pour une figurine. Une recrue, absente du brouillon, n'y est pas
    /// nommée.</summary>
    private sealed record EquipmentMove(EquipmentItem Item, SpecialRule? MaterialRule, int? FoundValueOverride,
        IReadOnlyList<(ReserveLineKey Key, int Quantity)> FromReserve, (int WarriorId, int Quantity)? From, (int WarriorId, int Quantity)? To, int ToReserve);

    private readonly List<EquipmentMove> _moves = new();
    private int _nextArrivedLineId = -1;

    /// <summary>Équipement des groupes qu'un déplacement a changé, posé sur leur fiche à Terminer seulement
    /// (<see cref="CommitGroupEquipment"/>) : jusque-là le renvoi d'une figurine, une promotion et le prix d'un renfort relisent
    /// sur la fiche ce que le groupe portait avant.</summary>
    private readonly Dictionary<WarriorOutcomeRow, List<WarriorEquipment>> _groupEquipment = new();

    // Équipement à l'arrivée sur l'étape, rendu par Précédent.
    private List<(WarriorOutcomeRow Row, List<(WarriorEquipment Line, int Quantity)> Lines)> _heroesBefore = new();
    private List<(WarriorNameSlot Recruit, List<EquipmentPick> Picks)> _recruitsBefore = new();

    /// <summary>La réserve d'abord, puis les Héros encore là, les Héros recrutés et les groupes d'Hommes de main.</summary>
    public IReadOnlyList<ReallocationCarrier> ReallocationCarriers
    {
        get
        {
            var draft = Session.Draft(DraftStage.Final);
            return
            [
                ReallocationCarrier.ForReserve(Loc["EndOfGameEquipmentTradingStashSource"], draft.Reserve.Lines),
                .. _rows.Where(IsReallocationHero).Select(row => WithOutOfListWarning(ReallocationCarrier.ForHero(row, carrier => ItemsOf(row, carrier)))),
                .. _recruits.RecruitedHeroes.Select(recruit => WithOutOfListWarning(ReallocationCarrier.ForRecruit(recruit))),
                .. ReallocationGroups(draft).Select(group => WithOutOfListWarning(ReallocationCarrier.ForGroup(group.Row, group.Models,
                    string.Format(Loc["EndOfGameRecapHenchmanGroupFormat"], group.Row.Name, group.Models), carrier => ItemsOf(group.Row, carrier)))),
            ];
        }
    }

    /// <summary>L'étape n'existe qu'avec un guerrier ou une recrue à équiper.</summary>
    public bool HasEligibleReallocationCarriers =>
        _rows.Any(IsReallocationHero) || _recruits.RecruitedHeroes.Count > 0 || ReallocationGroups(Session.Draft(DraftStage.Final)).Any();

    /// <summary>Un Dramatis Persona n'utilise que son propre équipement : ni donneur ni receveur.</summary>
    private static bool IsReallocationHero(WarriorOutcomeRow row) =>
        row.IsHero && !row.IsFullyDismissed && !row.IsDead && !row.Warrior.IsDramatisPersona;

    /// <summary>Groupes encore là, avec leur effectif à Terminer. Un Franc-Tireur garde son propre équipement ; un animal ou un
    /// Zombie n'en porte pas (règle spéciale), sauf s'il en a déjà, pour qu'il puisse le rendre.</summary>
    private IEnumerable<(WarriorOutcomeRow Row, int Models)> ReallocationGroups(WarbandDraft draft)
    {
        foreach (var row in _rows.Where(r => !r.IsHero && !EquipmentEligibility.HasOnlyOwnEquipment(r.Warrior)
                     && (r.HasEquipment || r.SpecialRules.All(rule => rule.Item.OfficialId != OfficialIds.NoEquipmentRule))))
            if (draft.Warriors.FirstOrDefault(w => w.WarriorId == row.Warrior.Id) is { HeadCount: > 0 } group
                && group.Status is not (WarriorStatus.Dead or WarriorStatus.Retired))
                yield return (row, group.HeadCount);
    }

    /// <summary>Équipement du guerrier après les déplacements déjà faits.</summary>
    public IReadOnlyList<WarriorEquipment> ReallocatedEquipmentOf(WarriorOutcomeRow row) =>
        _groupEquipment.TryGetValue(row, out var lines) ? lines : row.Warrior.Equipment;

    /// <summary>Équipement à modifier : la fiche d'un Héros, la copie d'un groupe.</summary>
    private List<WarriorEquipment> EditableEquipmentOf(WarriorOutcomeRow row)
    {
        if (row.IsHero) return row.Warrior.Equipment;
        if (!_groupEquipment.TryGetValue(row, out var lines))
            _groupEquipment[row] = lines = row.Warrior.Equipment.Select(line => new WarriorEquipment
            {
                Id = line.Id,
                WarriorId = line.WarriorId,
                Item = line.Item,
                MaterialRule = line.MaterialRule,
                BlessingRule = line.BlessingRule,
                Quantity = line.Quantity,
                FoundValueOverride = line.FoundValueOverride,
            }).ToList();
        return lines;
    }

    /// <summary>Ce qui n'est ni vendu ni consommé pendant la partie ; un dépouillé n'a plus que ce qu'on lui a donné depuis.</summary>
    private IEnumerable<ReallocatableItem> ItemsOf(WarriorOutcomeRow row, ReallocationCarrier carrier)
    {
        var draft = Session.Draft(DraftStage.AfterExploration);
        foreach (var line in ReallocatedEquipmentOf(row).Where(line => line.Id < 0 || !row.LosesAllEquipment))
            if (draft.CopiesLeft(line) - SoldQuantity(line) is > 0 and var left)
                yield return new ReallocatableItem(carrier, line, left);
    }

    /// <summary>Recharge les porteurs affichés, listes d'équipement chargées pour le message « hors de la liste ».</summary>
    public async Task PrepareReallocationAsync()
    {
        await EnsureEquipmentListsAsync();
        RefreshReallocation();
    }

    /// <summary>Un guerrier ou une recrue a changé : les porteurs affichés se relisent.</summary>
    public void RefreshReallocation() => OnPropertyChanged(nameof(ReallocationCarriers));

    /// <summary>Retient l'équipement de chacun à l'arrivée sur l'étape par Suivant.</summary>
    public void BeginReallocation()
    {
        _heroesBefore = _rows.Where(r => r.IsHero)
            .Select(r => (r, r.Warrior.Equipment.Select(line => (line, line.Quantity)).ToList())).ToList();
        _recruitsBefore = _recruits.RecruitedHeroes.Select(r => (r, r.Equipment.ToList())).ToList();
        _groupEquipment.Clear();
        _moves.Clear();
    }

    private void UndoReallocation()
    {
        foreach (var (row, lines) in _heroesBefore)
        {
            row.Warrior.Equipment.Clear();
            foreach (var (line, quantity) in lines)
            {
                line.Quantity = quantity;
                row.Warrior.Equipment.Add(line);
            }
        }
        foreach (var (recruit, picks) in _recruitsBefore)
        {
            recruit.Equipment.Clear();
            foreach (var pick in picks) recruit.Equipment.Add(pick);
        }
        _heroesBefore.Clear();
        _recruitsBefore.Clear();
        _groupEquipment.Clear();
        _moves.Clear();
        ReallocationChanged();
    }

    private void ReallocationChanged()
    {
        Session.NotifyDecisionsChanged();
        RefreshReallocation();
    }

    private ReallocationCarrier WithOutOfListWarning(ReallocationCarrier carrier)
    {
        if (!_equipmentListsLoaded) return carrier;
        var warrior = carrier.Row?.Warrior ?? new Warrior
        {
            WarriorArchetypeId = carrier.Recruit!.Row.Archetype.Id,
            EquipmentListId = carrier.Recruit.Row.Archetype.EquipmentListId,
            IsHero = true,
        };
        var listItemIds = EquipmentListItemIdsFor(warrior);
        var outOfList = carrier.Items.Where(i => EquipmentEligibility.IsReservedForHeroes(i.Item, warrior, listItemIds)
                || EquipmentEligibility.AccessFor(i.Item, warrior, listItemIds).Kind == EquipmentAccessKind.OutOfList)
            .Select(i => i.Name).Distinct().ToList();
        if (outOfList.Count > 0) carrier.OutOfListWarning = string.Format(Loc["EquipmentOutOfListWarning"], string.Join(", ", outOfList), carrier.Name);
        return carrier;
    }

    [RelayCommand]
    private Task ShowReallocationItemDetail(ReallocatableItem item) =>
        Dialogs.ShowEquipmentDetailAsync(item.Item, item.MaterialRule, item.FoundValueOverride, item.BlessingRule);

    /// <summary>Demande à qui, puis combien (une pile seulement). Un groupe d'Hommes de main donne et reçoit un exemplaire par
    /// figurine, sans rien demander : ce qu'un groupe donne en trop va à la réserve, et rien ne bouge s'il manque un exemplaire à
    /// celui qui reçoit. Dépasser la limite d'armes du livre prévient sans bloquer.</summary>
    [RelayCommand]
    private async Task MoveReallocationItem(ReallocatableItem item)
    {
        var carriers = ReallocationCarriers;
        var destinations = carriers.Where(c => !c.IsSameCarrierAs(item.Carrier)).ToList();

        var index = await Dialogs.ShowActionSheetAsync(Loc["EndOfGameEquipmentReallocationDestinationTitle"], destinations.Select(c => c.Label).ToList());
        if (index < 0 || index >= destinations.Count) return;
        var destination = destinations[index];

        var reserveLines = item.ReserveKey is { } key ? MatchingReserveLines(carriers.Single(c => c.IsReserve), key) : [];
        int taken;
        if (destination.IsGroup)
        {
            var available = item.Carrier.IsGroup ? item.Carrier.Models : item.Carrier.IsReserve ? reserveLines.Sum(l => l.Quantity) : item.Quantity;
            if (available < destination.Models)
            {
                await Dialogs.ShowInfoAsync(Loc["InventoryNotEnoughTitle"],
                    string.Format(Loc["EndOfGameReallocationNotEnoughMessage"], destination.Models, NameOfOne(item), destination.Name, available));
                return;
            }
            taken = item.Carrier.IsGroup ? item.Carrier.Models : destination.Models;
        }
        else if (item.Carrier.IsGroup) taken = item.Carrier.Models;
        else if (await AskQuantityAsync(item) is { } chosen) taken = chosen;
        else return;

        var received = destination.IsReserve ? 0 : destination.IsGroup ? destination.Models : item.Carrier.IsGroup ? 1 : taken;
        var perModelTaken = item.Carrier.IsGroup ? 1 : taken;
        var perModelReceived = destination.IsGroup ? 1 : received;

        Take(item, perModelTaken);
        Give(item, perModelReceived, destination);
        _moves.Add(new EquipmentMove(item.Item, item.MaterialRule, item.FoundValueOverride, Draw(reserveLines, taken),
            item.Carrier.Row is { } from ? (from.Warrior.Id, perModelTaken) : null,
            destination.Row is { } to ? (to.Warrior.Id, perModelReceived) : null,
            taken - received));
        ReallocationChanged();

        var updated = ReallocationCarriers.Single(c => c.IsSameCarrierAs(destination));
        if (!updated.IsReserve && WeaponLimits.ExceedsLimits(updated.Items.Select(i => i.Item)))
            await Dialogs.ShowInfoAsync(Loc["WarbandsWeaponLimitWarningTitle"], string.Format(Loc["WarbandsWeaponLimitWarningMessage"], updated.Name));
    }

    /// <summary>Exemplaires d'une pile à déplacer, 1 sans rien demander pour un objet seul ; null si la réponse n'est pas valable.</summary>
    private async Task<int?> AskQuantityAsync(ReallocatableItem item)
    {
        if (item.Quantity == 1) return 1;
        var input = await Dialogs.ShowPromptAsync(Loc["EndOfGameReallocationQuantityTitle"],
            string.Format(Loc["EndOfGameReallocationQuantityPrompt"], item.Quantity), initialValue: item.Quantity.ToString());
        return int.TryParse(input, out var chosen) && chosen > 0 && chosen <= item.Quantity ? chosen : null;
    }

    private static string NameOfOne(ReallocatableItem item) => new EquipmentPick(item.Item, item.MaterialRule).Name;

    /// <summary>La ligne choisie, puis les autres lignes du même objet, du même matériau et de la même valeur : un groupe peut se
    /// servir dans plusieurs, comme depuis l'inventaire.</summary>
    private static IReadOnlyList<(ReserveLineKey Key, int Quantity)> MatchingReserveLines(ReallocationCarrier reserve, ReserveLineKey chosen) =>
        reserve.Items.Select(i => (Key: i.ReserveKey!, i.Quantity))
            .Where(l => (l.Key.ItemId, l.Key.MaterialRuleId, l.Key.FoundValueOverride) == (chosen.ItemId, chosen.MaterialRuleId, chosen.FoundValueOverride))
            .OrderBy(l => l.Key == chosen ? 0 : 1).ToList();

    private static List<(ReserveLineKey Key, int Quantity)> Draw(IReadOnlyList<(ReserveLineKey Key, int Quantity)> lines, int quantity)
    {
        var drawn = new List<(ReserveLineKey Key, int Quantity)>();
        foreach (var line in lines)
        {
            var part = Math.Min(line.Quantity, quantity);
            if (part == 0) break;
            drawn.Add((line.Key, part));
            quantity -= part;
        }
        return drawn;
    }

    /// <summary>Une ligne vendue ou consommée en partie garde au moins ces exemplaires-là, retirés à Terminer.</summary>
    private void Take(ReallocatableItem item, int quantity)
    {
        if (item.RecruitPick is { } pick) item.Carrier.Recruit!.Equipment.Remove(pick);
        if (item.CarriedLine is not { } shown) return;
        // La copie d'un groupe naît au premier déplacement : l'objet affiché peut encore être celui de la fiche.
        var equipment = EditableEquipmentOf(item.Carrier.Row!);
        var line = equipment.Single(l => l.Id == shown.Id);
        if (quantity >= line.Quantity) equipment.Remove(line);
        else line.Quantity -= quantity;
    }

    private void Give(ReallocatableItem item, int quantity, ReallocationCarrier destination)
    {
        if (destination.Row is { } row)
            EditableEquipmentOf(row).Add(new WarriorEquipment
            {
                Id = _nextArrivedLineId--,
                WarriorId = row.Warrior.Id,
                Item = item.Item,
                MaterialRule = item.MaterialRule,
                BlessingRule = item.BlessingRule,
                Quantity = quantity,
                FoundValueOverride = item.FoundValueOverride,
            });
        if (destination.Recruit is { } recruit)
            for (var i = 0; i < quantity; i++)
                recruit.Equipment.Add(new EquipmentPick(item.Item, item.MaterialRule) { IsReallocated = true });
    }

    /// <summary>Ce qu'une recrue a pris au recrutement, payé ou servi par la réserve : un objet qu'elle cède ensuite n'est ni
    /// remboursé ni rendu à la réserve.</summary>
    public IReadOnlyList<EquipmentPick> RecruitedWith(WarriorNameSlot recruit) =>
        _recruitsBefore.Where(r => ReferenceEquals(r.Recruit, recruit)).Select(r => r.Picks).FirstOrDefault() ?? recruit.Equipment.ToList();

    // --- Brouillon ---------------------------------------------------------------------------------------------------

    private void ContributeMoves(WarbandDraft draft)
    {
        foreach (var move in _moves)
        {
            foreach (var (key, quantity) in move.FromReserve) draft.Reserve.RemoveByKey(key, quantity);
            if (move.From is { } from) draft.UpdateWarrior(from.WarriorId, w => w.Without(move.Item.Id, move.MaterialRule?.Id, from.Quantity));
            if (move.To is { } to) draft.UpdateWarrior(to.WarriorId, w => w.With(move.Item.Id, move.MaterialRule?.Id, to.Quantity));
            draft.Reserve.Add(move.Item, move.MaterialRule, move.ToReserve, ReserveLineOrigin.Reallocation, foundValueOverride: move.FoundValueOverride);
        }
    }

    // --- Enregistrement -----------------------------------------------------------------------------------------------

    /// <summary>Pose sur la fiche des groupes l'équipement que Réallouer leur laisse. Appelée avant les ventes, qui récrivent une ligne
    /// vendue d'après sa quantité restante, et après les renvois et les promotions.</summary>
    private void CommitGroupEquipment()
    {
        foreach (var (row, lines) in _groupEquipment)
        {
            foreach (var line in row.Warrior.Equipment)
                if (lines.FirstOrDefault(l => l.Id == line.Id) is { } kept) line.Quantity = kept.Quantity;
            var before = row.Warrior.Equipment.ToDictionary(l => l.Id);
            row.Warrior.Equipment.Clear();
            foreach (var line in lines) row.Warrior.Equipment.Add(before.GetValueOrDefault(line.Id) ?? line);
        }
        _groupEquipment.Clear();
    }

    /// <summary>Équipement des Héros, et des groupes qu'un déplacement a touchés. Celui des recrues est créé avec elles (étape Recruitment), la réserve est écrite par
    /// ReserveSaveStep ; un mort n'était pas porteur. Une ligne vendue est déjà récrite au reliquat par la vente.</summary>
    private async Task ApplyEquipmentReallocationAsync(SaveContext context)
    {
        CommitGroupEquipment();
        var sentences = context.Sentences;
        var movedWarriorIds = _moves.SelectMany(m => new[] { m.From?.WarriorId, m.To?.WarriorId }).OfType<int>().ToHashSet();
        var rewrittenLineIds = PendingSales.Select(s => s.CarriedItem?.Id).ToHashSet();
        foreach (var row in _rows.Where(r => r.IsHero ? !r.IsDead : movedWarriorIds.Contains(r.Warrior.Id)))
        {
            // Une ligne entamée par un déplacement et par la partie : récrite sans ses exemplaires consommés, comme par une vente.
            foreach (var line in row.Warrior.Equipment.Where(l => !rewrittenLineIds.Contains(l.Id)
                         && row.OriginalEquipmentQuantities.TryGetValue(l.Id, out var original) && l.Quantity != original).ToList())
            {
                if (!context.FinalDraft.ConsumedCopies.TryGetValue(line.Id, out var consumed)) continue;
                await _rosterChanges.SellCarriedAsync(line, consumed);
                rewrittenLineIds.Add(line.Id);
            }
            var opening = row.OriginalEquipmentQuantities.Where(line => !rewrittenLineIds.Contains(line.Key)).ToDictionary(line => line.Key, line => line.Value);
            foreach (var arrived in await _rosterChanges.ApplyEquipmentChangesAsync(row.Warrior, opening))
                sentences.Add(string.Format(Loc["HistoryEquipmentReallocatedSentence"], arrived.NameDisplay, row.Name));
        }

        foreach (var move in _moves.Where(m => m.ToReserve > 0))
            sentences.Add(string.Format(Loc["HistoryEquipmentReallocatedSentence"], new EquipmentPick(move.Item, move.MaterialRule).Name,
                Loc["EndOfGameEquipmentTradingStashSource"]));
    }
}

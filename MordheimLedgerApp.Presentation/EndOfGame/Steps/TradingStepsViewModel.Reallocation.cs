using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Réallouer l'équipement (livre, étape 9 : « Swap equipment between models as desired »), dernière étape avant le
/// récapitulatif : objet par objet et gratuitement, entre la réserve, les Héros et les recrues. Un groupe d'Hommes de main,
/// équipé par modèle, n'y figure pas.
/// Un déplacement modifie Warrior.Equipment et l'équipement des recrues en mémoire (la fiche du récapitulatif les lit) et
/// s'ajoute à <see cref="_moves"/>, que le brouillon rejoue. Une ligne arrivée chez un Héros porte un id provisoire négatif
/// jusqu'à l'enregistrement.</summary>
public sealed partial class TradingStepsViewModel
{
    /// <summary>Un déplacement, dans l'ordre : l'objet, la ligne de réserve ou le Héros quitté, le Héros ou la réserve qui le
    /// reçoit. Une recrue, absente du brouillon, n'y est pas nommée.</summary>
    private sealed record EquipmentMove(EquipmentItem Item, SpecialRule? MaterialRule, int? FoundValueOverride, int Quantity,
        ReserveLineKey? FromReserve, int? FromWarriorId, int? ToWarriorId, bool ToReserve);

    private readonly List<EquipmentMove> _moves = new();
    private int _nextArrivedLineId = -1;

    // Équipement à l'arrivée sur l'étape, rendu par Précédent.
    private List<(WarriorOutcomeRow Row, List<(WarriorEquipment Line, int Quantity)> Lines)> _heroesBefore = new();
    private List<(WarriorNameSlot Recruit, List<EquipmentPick> Picks)> _recruitsBefore = new();

    /// <summary>La réserve d'abord, puis les Héros encore là et les recrues.</summary>
    public IReadOnlyList<ReallocationCarrier> ReallocationCarriers =>
    [
        ReallocationCarrier.ForReserve(Loc["EndOfGameEquipmentTradingStashSource"], Session.Draft(DraftStage.Final).Reserve.Lines),
        .. _rows.Where(IsReallocationHero).Select(row => WithOutOfListWarning(ReallocationCarrier.ForHero(row, carrier => ItemsOf(row, carrier)))),
        .. _recruits.RecruitedHeroes.Select(recruit => WithOutOfListWarning(ReallocationCarrier.ForRecruit(recruit))),
    ];

    /// <summary>L'étape n'existe qu'avec un Héros ou une recrue.</summary>
    public bool HasEligibleReallocationCarriers => _rows.Any(IsReallocationHero) || _recruits.RecruitedHeroes.Count > 0;

    /// <summary>Un Dramatis Persona n'utilise que son propre équipement : ni donneur ni receveur.</summary>
    private static bool IsReallocationHero(WarriorOutcomeRow row) =>
        row.IsHero && !row.IsFullyDismissed && !row.IsDead && !row.Warrior.IsDramatisPersona;

    /// <summary>Ce qui n'est ni vendu ni consommé pendant la partie ; un dépouillé n'a plus que ce qu'on lui a donné depuis.</summary>
    private IEnumerable<ReallocatableItem> ItemsOf(WarriorOutcomeRow row, ReallocationCarrier carrier)
    {
        var draft = Session.Draft(DraftStage.AfterExploration);
        foreach (var line in row.Warrior.Equipment.Where(line => line.Id < 0 || !row.LosesAllEquipment))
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
        var warrior = carrier.Hero?.Warrior ?? new Warrior
        {
            WarriorArchetypeId = carrier.Recruit!.Row.Archetype.Id,
            EquipmentListId = carrier.Recruit.Row.Archetype.EquipmentListId,
        };
        var listItemIds = EquipmentListItemIdsFor(warrior);
        var outOfList = carrier.Items.Where(i => EquipmentEligibility.AccessFor(i.Item, warrior, listItemIds).Kind == EquipmentAccessKind.OutOfList)
            .Select(i => i.Name).Distinct().ToList();
        if (outOfList.Count > 0) carrier.OutOfListWarning = string.Format(Loc["EquipmentOutOfListWarning"], string.Join(", ", outOfList), carrier.Name);
        return carrier;
    }

    [RelayCommand]
    private Task ShowReallocationItemDetail(ReallocatableItem item) =>
        Dialogs.ShowEquipmentDetailAsync(item.Item, item.MaterialRule, item.FoundValueOverride, item.BlessingRule);

    /// <summary>Demande combien (une pile seulement), puis à qui. Dépasser la limite d'armes du livre prévient sans bloquer.</summary>
    [RelayCommand]
    private async Task MoveReallocationItem(ReallocatableItem item)
    {
        var destinations = ReallocationCarriers.Where(c => !c.IsSameCarrierAs(item.Carrier)).ToList();

        var quantity = item.Quantity;
        if (quantity > 1)
        {
            var input = await Dialogs.ShowPromptAsync(Loc["EndOfGameReallocationQuantityTitle"],
                string.Format(Loc["EndOfGameReallocationQuantityPrompt"], quantity), initialValue: quantity.ToString());
            if (!int.TryParse(input, out var chosen) || chosen <= 0 || chosen > quantity) return;
            quantity = chosen;
        }

        var index = await Dialogs.ShowActionSheetAsync(Loc["EndOfGameEquipmentReallocationDestinationTitle"], destinations.Select(c => c.Name).ToList());
        if (index < 0 || index >= destinations.Count) return;
        var destination = destinations[index];

        Take(item, quantity);
        Give(item, quantity, destination);
        _moves.Add(new EquipmentMove(item.Item, item.MaterialRule, item.FoundValueOverride, quantity,
            item.ReserveKey, item.Carrier.Hero?.Warrior.Id, destination.Hero?.Warrior.Id, destination.IsReserve));
        ReallocationChanged();

        var received = ReallocationCarriers.Single(c => c.IsSameCarrierAs(destination));
        if (!received.IsReserve && WeaponLimits.ExceedsLimits(received.Items.Select(i => i.Item)))
            await Dialogs.ShowInfoAsync(Loc["WarbandsWeaponLimitWarningTitle"], string.Format(Loc["WarbandsWeaponLimitWarningMessage"], received.Name));
    }

    /// <summary>Une ligne vendue ou consommée en partie garde au moins ces exemplaires-là, retirés à Terminer.</summary>
    private static void Take(ReallocatableItem item, int quantity)
    {
        if (item.RecruitPick is { } pick) item.Carrier.Recruit!.Equipment.Remove(pick);
        if (item.HeroLine is not { } line) return;
        if (quantity >= line.Quantity) item.Carrier.Hero!.Warrior.Equipment.Remove(line);
        else line.Quantity -= quantity;
    }

    private void Give(ReallocatableItem item, int quantity, ReallocationCarrier destination)
    {
        if (destination.Hero is { } hero)
            hero.Warrior.Equipment.Add(new WarriorEquipment
            {
                Id = _nextArrivedLineId--,
                WarriorId = hero.Warrior.Id,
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
            if (move.FromReserve is { } key) draft.Reserve.RemoveByKey(key, move.Quantity);
            if (move.FromWarriorId is { } from) draft.UpdateWarrior(from, w => w.Without(move.Item.Id, move.MaterialRule?.Id, move.Quantity));
            if (move.ToWarriorId is { } to) draft.UpdateWarrior(to, w => w.With(move.Item.Id, move.MaterialRule?.Id, move.Quantity));
            if (move.ToReserve) draft.Reserve.Add(move.Item, move.MaterialRule, move.Quantity, ReserveLineOrigin.Reallocation, foundValueOverride: move.FoundValueOverride);
        }
    }

    // --- Enregistrement -----------------------------------------------------------------------------------------------

    /// <summary>Équipement des Héros. Celui des recrues est créé avec elles (étape Recruitment), la réserve est écrite par
    /// ReserveSaveStep ; un mort n'était pas porteur. Une ligne vendue est déjà récrite au reliquat par la vente.</summary>
    private async Task ApplyEquipmentReallocationAsync(SaveContext context)
    {
        var sentences = context.Sentences;
        var rewrittenLineIds = PendingSales.Select(s => s.CarriedItem?.Id).ToHashSet();
        foreach (var row in _rows.Where(r => r.IsHero && !r.IsDead))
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

        foreach (var move in _moves.Where(m => m.ToReserve))
            sentences.Add(string.Format(Loc["HistoryEquipmentReallocatedSentence"], new EquipmentPick(move.Item, move.MaterialRule).Name,
                Loc["EndOfGameEquipmentTradingStashSource"]));
    }
}

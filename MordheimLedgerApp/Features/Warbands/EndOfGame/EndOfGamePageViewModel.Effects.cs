using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Effects;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Effets de compétences et d'objets que la page prépare encore à l'entrée d'une étape : relance d'une Blessure
/// grave (Increvable), et qui peut porter quoi à l'achat et à Réallouer. L'Exploration, les objets rares et le Marchandage
/// préparent les leurs dans leur groupe. Règles : Core.Rules.RuleEffectResolver, EquipmentEligibility.</summary>
public partial class EndOfGamePageViewModel
{
    // --- Sujets : un guerrier tel que Core le voit à cet instant du wizard -------------------------------

    private EffectSubject SubjectFor(WarriorOutcomeRow row) => new(
        row.Warrior,
        row.IsSpellcaster,
        row.IsOutOfAction,
        row.IsDead,
        string.IsNullOrEmpty(_warbandArchetypeOfficialId) ? null : _warbandArchetypeOfficialId,
        _warriorArchetypesByOfficialId.FirstOrDefault(kv => kv.Value.Id == row.Warrior.WarriorArchetypeId).Key);

    /// <summary>Guerriers dont les effets comptent encore : un guerrier tué n'en propose plus aucun (un hors de
    /// combat, si : sa condition dira s'il en profite).</summary>
    private IEnumerable<WarriorOutcomeRow> LivingRows => WarriorRows.Where(r => !r.IsDead && !r.IsFullyDismissed);

    /// <summary>Appelée à chaque changement d'étape : construit les lignes de l'étape qui s'ouvre, une seule
    /// fois (revenir en arrière garde ce que le joueur a coché ou utilisé).</summary>
    private void PrepareEffectsForCurrentStep()
    {
        switch (Current.Kind)
        {
            case StepKind.Injury when CurrentInjuryWarrior is { } row:
                PrepareInjuryEffects(row);
                break;
            case StepKind.ExplorationRoll:
                Exploration.PrepareRollStep();
                break;
            case StepKind.RareItems:
                Trading.PrepareRareItemsStep();
                break;
            case StepKind.RareItemPurchase or StepKind.EquipmentTrading or StepKind.RecruitHeroDetail or StepKind.RecruitHenchmenEquipment:
                Trading.PrepareHaggle();
                break;
            case StepKind.EquipmentReallocation:
                _ = Services.UiErrors.RunAsync(RefreshReallocationAfterListsLoadAsync, nameof(EndOfGamePageViewModel));
                break;
        }
    }

    // --- Listes d'équipement : qui peut porter quoi (achat pour la Réserve, Réallouer) ----------------------

    private readonly Dictionary<int, IReadOnlySet<int>> _equipmentListItemIds = new();
    private bool _equipmentListsLoaded;

    /// <summary>Charge une fois les listes d'équipement des types de guerriers de la bande (une poignée de
    /// lectures). Tant qu'elles ne sont pas là, rien n'est signalé hors liste.</summary>
    private async Task EnsureEquipmentListsAsync()
    {
        if (_equipmentListsLoaded) return;
        var listIds = _warriorArchetypesByOfficialId.Values.Select(a => a.EquipmentListId)
            .Concat(WarriorRows.Select(r => r.Warrior.EquipmentListId))
            .OfType<int>().Distinct().ToList();
        foreach (var listId in listIds.Where(id => !_equipmentListItemIds.ContainsKey(id)))
            _equipmentListItemIds[listId] = await _libraryService.GetEquipmentListItemIdsAsync(listId);
        _equipmentListsLoaded = true;
    }

    /// <summary>Liste du guerrier, sinon celle de son type (même repli que le recrutement).</summary>
    private IReadOnlySet<int>? EquipmentListItemIdsFor(Warrior warrior)
    {
        var listId = warrior.EquipmentListId
            ?? _warriorArchetypesByOfficialId.Values.FirstOrDefault(a => a.Id == warrior.WarriorArchetypeId)?.EquipmentListId;
        return listId is { } id ? _equipmentListItemIds.GetValueOrDefault(id) : null;
    }

    /// <summary>La bande telle qu'elle est à l'achat : guerriers encore là, avec leurs compétences. Sans les Dramatis
    /// Personae, qui n'utilisent que leur propre équipement (décision de l'utilisateur, recette 1.6).</summary>
    private List<EquipmentCarrier> RosterCarriers() =>
        LivingRows.Where(r => !r.Warrior.IsDramatisPersona).Select(r => new EquipmentCarrier(r.Warrior, EquipmentListItemIdsFor(r.Warrior))).ToList();

    private async Task RefreshReallocationAfterListsLoadAsync()
    {
        await EnsureEquipmentListsAsync();
        OnPropertyChanged(nameof(ReallocationCarriers));
    }

    /// <summary>Message ambre de Réallouer (maquette « Réallouer l'équipement ») : les objets qu'un Héros porte
    /// hors de sa liste d'équipement, compétences comprises (Core.Rules.EquipmentEligibility). Jamais bloquant.</summary>
    private string? OutOfListWarning(ReallocationCarrier carrier)
    {
        if (!_equipmentListsLoaded || carrier.Kind == ReallocationCarrierKind.Reserve) return null;
        var warrior = carrier.ExistingHeroRow?.Warrior ?? new Warrior
        {
            Name = carrier.Name,
            WarriorArchetypeId = carrier.NewRecruitSlot!.Row.Archetype.Id,
            EquipmentListId = carrier.NewRecruitSlot.Row.Archetype.EquipmentListId,
        };
        var listIds = EquipmentListItemIdsFor(warrior);
        var outOfList = carrier.Items
            .Where(i => EquipmentEligibility.AccessFor(i.Item, warrior, listIds).Kind == EquipmentAccessKind.OutOfList)
            .Select(i => i.Name).Distinct().ToList();
        return outOfList.Count == 0 ? null : string.Format(Loc["EquipmentOutOfListWarning"], string.Join(", ", outOfList), carrier.Name);
    }

    // --- Blessure grave : relance (Increvable) ------------------------------------------------------------

    private void PrepareInjuryEffects(WarriorOutcomeRow row)
    {
        if (row.HasPreparedInjuryEffects || !row.Warrior.IsHero) return;
        row.HasPreparedInjuryEffects = true;
        foreach (var effect in RuleEffectResolver.For(EffectMoment.SeriousInjuryRoll, SubjectFor(row)).Where(e => e.Effect.Kind == EffectKind.Reroll))
            row.InjuryEffectActions.Add(new EffectActionRow(effect, Loc["EffectRerollRollDescription"], Loc["EffectRerollAction"],
                Loc["EffectUndoReroll"], Loc, act => RerollInjuryAsync(row, act), undo => UndoInjuryReroll(row, undo)));
        row.NotifyInjuryEffectsChanged();
    }

    private async Task RerollInjuryAsync(WarriorOutcomeRow row, EffectActionRow action)
    {
        if (!int.TryParse(row.ManualRoll, out _))
        {
            await ShowInfoAsync(action.Title, Loc["EffectRollFirst"]);
            return;
        }
        action.Previous = row.ManualRoll;
        var reroll = $"{Random.Shared.Next(1, 7)}{Random.Shared.Next(1, 7)}";
        row.ManualRoll = reroll;
        action.DoneText = string.Format(Loc["EffectRerollDoneFormat"], action.Previous, reroll);
        action.IsDone = true;
    }

    private static void UndoInjuryReroll(WarriorOutcomeRow row, EffectActionRow action)
    {
        if (action.Previous is string previous) row.ManualRoll = previous;
        action.Previous = null;
        action.IsDone = false;
    }
}

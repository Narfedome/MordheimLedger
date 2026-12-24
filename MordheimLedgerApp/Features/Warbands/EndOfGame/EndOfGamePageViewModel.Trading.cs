using System.ComponentModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Commerce (objets rares, personnages spéciaux, Grimoire, Achat/Vente, Réallouer, Marchandage) : sa logique vit dans
/// <see cref="TradingStepsViewModel"/> (Presentation). La page le construit sur sa session, lui fournit ce qu'elle tient
/// encore (<see cref="ITradingRoster"/>, provisoire) et réagit à ce qui touche ses propres étapes : l'étape Achat n'existe
/// qu'avec une recherche réussie, et un personnage recruté change la corruption proposée.</summary>
public partial class EndOfGamePageViewModel : ITradingRoster
{
    private TradingStepsViewModel _trading = null!;

    /// <summary>Notifiée : réaffectée à chaque nouvelle session (StartSession), et les vues d'étape y lient leur
    /// BindingContext.</summary>
    public TradingStepsViewModel Trading
    {
        get => _trading;
        private set => SetProperty(ref _trading, value);
    }

    private TradingStepsViewModel CreateTrading(EndOfGameSession session)
    {
        var trading = new TradingStepsViewModel(session, Loc, _dialogs, _services.Trading, _services.SpellLearning, _services.Roster);
        trading.PropertyChanged += OnTradingPropertyChanged;
        return trading;
    }

    private void OnTradingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TradingStepsViewModel.RareItemsWithResults):
                OnPropertyChanged(nameof(StepLabel));
                OnPropertyChanged(nameof(IsLastStep));
                break;
            // Une bande qui vient d'engager la paire ne se voit plus proposer de la corrompre.
            case nameof(TradingStepsViewModel.RareItemPurchaseTotalCost):
                Mercenaries.RefreshRoster();
                break;
        }
    }

    private TradingCatalog TradingCatalogOf(EndOfGameData data) => new(data.Warband.WarbandArchetypeId, data.LocalizedEquipment, data.CooldownDramatisPersonaIds)
    {
        EquipmentListIdsByArchetypeId = _warriorArchetypesByOfficialId.Values.ToDictionary(a => a.Id, a => a.EquipmentListId),
        GetListItemIdsAsync = async listId => await _libraryService.GetEquipmentListItemIdsAsync(listId),
        GetEquipmentListItemIdsAsync = GetWarbandEquipmentListItemIdsAsync,
        GetSpellsAsync = async () => await _libraryService.GetSpellsAsync(LocalizationService.Instance.Language),
        GetMagicSchoolsAsync = async () => await _libraryService.GetMagicSchoolsAsync(LocalizationService.Instance.Language),
    };

    /// <summary>Objets des listes d'équipement de tous les types de guerriers de la bande, Héros qui cherche ou non.</summary>
    private async Task<HashSet<int>> GetWarbandEquipmentListItemIdsAsync()
    {
        var itemIds = new HashSet<int>();
        foreach (var listId in _warriorArchetypesByOfficialId.Values.Select(a => a.EquipmentListId).OfType<int>().Distinct())
            itemIds.UnionWith(await _libraryService.GetEquipmentListItemIdsAsync(listId));
        return itemIds;
    }

    // --- ITradingRoster (provisoire, jusqu'à l'extraction du reste de l'assistant) ------------------------------------

    bool ITradingRoster.HasPromotedHeroes => PromotedHeroes.Any();

    IReadOnlyList<TradingWarrior> ITradingRoster.LivingWarriors => _allActiveWarriorRows
        .Where(r => r.Warrior.Status != WarriorStatus.Dead && !IsDeadThisBattle(r.Warrior))
        .Select(r => new TradingWarrior(r.Warrior, r.RoleName, r.MagicSchools.ToList())).ToList();

    IReadOnlyList<IRecruitedHero> ITradingRoster.RecruitedHeroes => RecruitedHeroRows.SelectMany(r => r.NameSlots).ToList();

    IEnumerable<EquipmentPick> ITradingRoster.RecruitPurchases =>
        HeroRecruitRows.SelectMany(r => r.NameSlots).SelectMany(Trading.RecruitedWith)
            .Concat(HenchmanRecruitRows.SelectMany(r => r.HenchmanGroupDrafts).SelectMany(g => g.Equipment));

    int ITradingRoster.RecruitPurchaseCost(EquipmentPick pick) => RecruitPicks.Cost(pick, ServedReservePicks());

    EffectSubject ITradingRoster.SubjectFor(WarriorOutcomeRow row) => SubjectFor(row);
}

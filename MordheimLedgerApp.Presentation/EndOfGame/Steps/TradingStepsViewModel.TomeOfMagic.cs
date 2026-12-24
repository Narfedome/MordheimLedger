using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Étape Grimoire (livre + FAQ) : une carte par Grimoire acquis pendant cette Fin de partie. Un lanceur gagne un
/// sort de plus, de sa liste ou de la Magie Mineure ; sans lanceur, un Héros avec Savoir Arcanique apprend la Magie Mineure
/// et tire son premier sort ; sinon l'effet est perdu. Un seul guerrier par Grimoire, une seule fois. Règles :
/// Core.Rules.TomeOfMagicRules.</summary>
public sealed partial class TradingStepsViewModel
{
    private IReadOnlyList<Spell>? _spellCatalog;
    private IReadOnlyList<MagicSchool>? _magicSchoolCatalog;

    public ObservableCollection<TomeUseEntry> TomeEntries { get; } = new();

    /// <summary>Grimoires acquis pendant cette Fin de partie : l'étape n'existe que s'il y en a.</summary>
    public int TomeAcquiredCount => AcquiredTomesIn(Session.Draft(DraftStage.BeforeSales));

    /// <summary>Ceux que cette partie apporte ; un Grimoire déjà en réserve, ou rendu par un renvoi, a déjà servi.</summary>
    private static int AcquiredTomesIn(WarbandDraft draft) => TomeOfMagicRules.AcquiredCount(draft.Reserve.Lines
        .Where(l => l.Origin is ReserveLineOrigin.Exploration or ReserveLineOrigin.Scenario or ReserveLineOrigin.RarePurchase)
        .Select(l => (l.Item.OfficialId, l.Quantity)));

    /// <summary>Cartes dont le Grimoire est toujours acquis : un achat décoché après coup laisse la sienne sans effet.</summary>
    public IEnumerable<TomeUseEntry> UsedTomes => TomeEntries.Take(TomeAcquiredCount);

    /// <summary>Construit les cartes à l'ouverture de l'étape ; rouverte avec autant de Grimoires et les mêmes
    /// guerriers pour les lire, elle garde les choix.</summary>
    public async Task BuildTomeEntriesAsync()
    {
        _spellCatalog ??= await _catalog.GetSpellsAsync();
        _magicSchoolCatalog ??= await _catalog.GetMagicSchoolsAsync();

        var living = _roster.LivingWarriors;
        var (kind, users) = TomeOfMagicRules.Users(living.Select(w => new TomeCandidate(w.Warrior, w.MagicSchools.Count > 0,
            w.Warrior.Skills.Any(s => s.Item.OfficialId == OfficialIds.ArcaneLoreSkill))).ToList());
        var count = TomeAcquiredCount;
        if (TomeEntries.Count == count && TomeEntries.All(e => e.Kind == kind && e.Users.Select(u => u.Warrior).SequenceEqual(users))) return;

        var lesserMagic = _magicSchoolCatalog.FirstOrDefault(s => s.OfficialId == OfficialIds.LesserMagicSchool);
        TomeEntries.Clear();
        for (var i = 0; i < count; i++)
        {
            var options = living.Where(w => users.Contains(w.Warrior))
                .Select(w => new TomeUserOption(w.Warrior, w.RoleName, kind == TomeUseKind.ExtraSpell ? w.MagicSchools : [])).ToList();
            TomeEntries.Add(new TomeUseEntry(i + 1, kind, options, lesserMagic, _spellCatalog, Loc));
        }
    }

    [RelayCommand]
    private void SelectTomeUser(TomeUserOption option) => TomeEntries.FirstOrDefault(e => e.Users.Contains(option))?.SelectUser(option);

    [RelayCommand]
    private void SelectTomeList(TomeListOption option) => TomeEntries.FirstOrDefault(e => e.Lists.Contains(option))?.SelectList(option);

    [RelayCommand]
    private void AutoRollTome(TomeUseEntry entry) => entry.Roll = SpellRules.RollDice().ToString();

    /// <summary>Enregistré après les objets achetés : le brouillon contient déjà les Grimoires de cette partie.</summary>
    private void ContributeTomeSpells(WarbandDraft draft)
    {
        foreach (var entry in TomeEntries.Take(AcquiredTomesIn(draft)))
            if (entry is { SelectedUser: { } user, ResolvedSpell: { } spell })
                draft.UpdateWarrior(user.Warrior.Id, w => w.WithLearnedSpell(spell.Id));
    }
}

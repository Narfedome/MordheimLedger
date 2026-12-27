using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Héros promus pendant cette Fin de partie (« The lad's got talent ») : Héros dès l'étape Expérience, ils
/// comptent pour l'Exploration (un dé de plus), peuvent être désignés quand un résultat vise « un de vos Héros » et font
/// leur recherche d'objet rare, comme les autres Héros (séquence d'après-bataille retenue par l'utilisateur le
/// 2026-11-11). Chacun a sa ligne (<see cref="PromotedHeroRows"/>), jamais ajoutée aux lignes des guerriers engagés :
/// elle referait les étapes Expérience, Blessures… et compterait deux fois.</summary>
public sealed partial class AdvanceStepsViewModel
{
    /// <summary>Une ligne par Héros promu (le Warrior en attente de création, PromotedWarriorPreview), reconstruite si
    /// l'aperçu change (nouveau jet ou nouvelles listes = nouvel objet).</summary>
    private readonly Dictionary<AdvanceRollEntry, WarriorOutcomeRow> _promotedHeroRows = new();

    public IEnumerable<WarriorOutcomeRow> PromotedHeroRows => _promotedHeroRows.Values;

    /// <summary>Lignes des guerriers engagés, puis celles des Héros promus : tout ce qui peut porter un jet de
    /// Progression.</summary>
    public IEnumerable<WarriorOutcomeRow> AllOutcomeRows => _rows.Concat(PromotedHeroRows);

    /// <summary>Promotions dont le Héros est déjà constitué (nom et deux listes choisis).</summary>
    public IEnumerable<(AdvanceRollEntry Entry, Warrior Hero)> PromotedHeroes =>
        _catalog.Promotion.Promotions
            .Where(e => e.PromotedWarriorPreview is not null)
            .Select(e => (e, e.PromotedWarriorPreview!));

    /// <summary>Promotions acceptées dans cette Fin de partie, sans celles d'un groupe anéanti depuis.</summary>
    public int PromotionCount => _catalog.Promotion.Promotions.Count;

    /// <summary>Ligne du Héros promu par cette entrée, si elle correspond toujours à son aperçu actuel.</summary>
    public WarriorOutcomeRow? PromotedHeroRowFor(AdvanceRollEntry entry, Warrior promoted) =>
        _promotedHeroRows.TryGetValue(entry, out var row) && row.Warrior == promoted ? row : null;

    /// <summary>Id provisoire, dans le brouillon, du promu de cette ligne (voir PromotedDraftId).</summary>
    public int PromotedDraftIdOf(WarriorOutcomeRow promotedRow) =>
        PromotedDraftId(_promotedHeroRows.Single(kv => ReferenceEquals(kv.Value, promotedRow)).Key);

    /// <summary>Ligne d'un Héros promu créée : l'assistant y attache sa recherche d'objet rare.</summary>
    public event Action<WarriorOutcomeRow>? PromotedHeroRowAdded;

    /// <summary>Ligne d'un Héros promu retirée (promotion annulée ou refaite) : l'assistant retire ce qui la désignait.</summary>
    public event Action<WarriorOutcomeRow>? PromotedHeroRowRemoved;

    /// <summary>Crée la ligne de chaque Héros promu, retire celles d'une promotion annulée ou refaite, ou dont le groupe
    /// est mort, en revenant en arrière - appelée à chaque changement d'étape. Vrai si une ligne a été ajoutée ou retirée.</summary>
    public bool SyncPromotedHeroRows()
    {
        var current = PromotedHeroes.ToList();
        var changed = false;
        foreach (var stale in _promotedHeroRows.Where(kv => current.All(c => c.Entry != kv.Key || c.Hero != kv.Value.Warrior)).ToList())
        {
            _promotedHeroRows.Remove(stale.Key);
            PromotedHeroRowRemoved?.Invoke(stale.Value);
            changed = true;
        }

        foreach (var (entry, hero) in current)
        {
            if (_promotedHeroRows.ContainsKey(entry)) continue;
            var groupRow = _rows.First(r => r.AdvanceRolls.Contains(entry) || r.ExplorationAdvanceRolls.Contains(entry));
            // XP de départ = celle du groupe après la bataille : c'est d'elle que partent les paliers de Héros franchis
            // grâce à l'XP d'Exploration (les jets de la partie, eux, sont ceux du groupe).
            var row = new WarriorOutcomeRow(Loc, hero, groupRow.ArchetypeName, gainsExperience: true)
            {
                ExperienceGainedText = groupRow.ExperienceGainedText,
                IsPromotedHero = true,
            };
            _promotedHeroRows[entry] = row;
            PromotedHeroRowAdded?.Invoke(row);
            changed = true;
        }
        return changed;
    }
}

using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Un guerrier dans le brouillon : ce que la Fin de partie peut changer de lui. Un record : une étape le remplace
/// par une copie (<c>with</c>), jamais l'instantané d'ouverture. Blessures, compétences et sorts sont des ids du
/// catalogue ; l'équipement porté, des lignes objet, matériau et quantité.</summary>
public sealed record WarriorDraft(int WarriorId, WarriorStatus Status, int Experience, int HeadCount, IReadOnlyList<int> InjuryIds,
    IReadOnlyList<int> SkillIds, IReadOnlyList<int> SpellIds, IReadOnlyList<(int ItemId, int? MaterialId, int Quantity)> Equipment,
    CharacteristicProfile Profile)
{
    /// <summary>Réduction de difficulté de chaque sort connu tiré en double (WarriorSpell.DifficultyReduction), par id de
    /// sort ; un sort sans réduction n'y figure pas.</summary>
    public IReadOnlyDictionary<int, int> SpellDifficultyReductions { get; init; } = new Dictionary<int, int>();

    /// <summary>Type de guerrier et nom : ce qui retrouve en base un guerrier créé pendant la Fin de partie (promu, recruté,
    /// gagné à l'Exploration ou captif devenu Zombie), qui n'a dans le brouillon qu'un id provisoire.</summary>
    public (int? WarriorArchetypeId, string Name) CreationKey { get; init; }

    /// <summary>Chef de la bande (règle Chef).</summary>
    public bool IsLeader { get; init; }

    /// <summary>Héros de la bande au sens de la limite de 6 (PromotionRules.IsWarbandHero), quel que soit son statut.</summary>
    public bool IsWarbandHero { get; init; }

    /// <summary>Prend une des 6 places de Héros, d'après son statut dans ce brouillon.</summary>
    public bool CountsTowardHeroLimit => PromotionRules.CountsTowardHeroLimit(IsWarbandHero, Status);

    /// <summary>Ce que la valeur de bande lit du guerrier.</summary>
    public required WarriorRatingTraits RatingTraits { get; init; }

    public static WarriorDraft From(Warrior warrior) => new(warrior.Id, warrior.Status, warrior.Experience, warrior.HeadCount,
        warrior.Injuries.Select(i => i.Item.Id).ToList(),
        warrior.Skills.Select(s => s.Item.Id).ToList(),
        warrior.Spells.Select(s => s.Item.Id).ToList(),
        warrior.Equipment.Select(e => (e.Item.Id, e.MaterialRule?.Id, e.Quantity)).ToList(),
        CharacteristicProfile.Of(warrior))
    {
        // Groupés par sort : une fiche qui porterait deux fois le même sort ne fait pas échouer l'ouverture.
        SpellDifficultyReductions = warrior.Spells.Where(s => s.DifficultyReduction > 0)
            .GroupBy(s => s.Item.Id).ToDictionary(g => g.Key, g => g.Sum(s => s.DifficultyReduction)),
        CreationKey = (warrior.WarriorArchetypeId, warrior.Name),
        IsLeader = warrior.IsLeader,
        IsWarbandHero = PromotionRules.IsWarbandHero(warrior),
        RatingTraits = WarriorRatingTraits.Of(warrior),
    };

    /// <summary>Un sort appris, comme SpellLearningService l'écrit : déjà connu, il ne s'ajoute pas, sa difficulté baisse de 1,
    /// cumulable.</summary>
    public WarriorDraft WithLearnedSpell(int spellId)
    {
        if (SpellRules.Learn(SpellIds, spellId) == SpellLearningOutcome.NewSpell)
            return this with { SpellIds = SpellIds.Append(spellId).ToList() };

        var reductions = new Dictionary<int, int>(SpellDifficultyReductions);
        reductions[spellId] = reductions.GetValueOrDefault(spellId) + 1;
        return this with { SpellDifficultyReductions = reductions };
    }

    /// <summary>Un exemplaire de moins sur la ligne de cet objet et de ce matériau, qui disparaît à zéro, comme
    /// WarbandService.ConsumeOneWarriorEquipmentAsync. Sans effet si l'objet n'est plus porté.</summary>
    public WarriorDraft WithoutOne(int itemId, int? materialId) => Without(itemId, materialId, 1);

    /// <summary>Une ligne de plus.</summary>
    public WarriorDraft With(int itemId, int? materialId, int quantity) =>
        this with { Equipment = Equipment.Append((itemId, materialId, quantity)).ToList() };

    /// <summary>Exemplaires de cet objet et de ce matériau en moins, ligne après ligne ; une ligne vidée disparaît.</summary>
    public WarriorDraft Without(int itemId, int? materialId, int quantity)
    {
        var equipment = new List<(int ItemId, int? MaterialId, int Quantity)>();
        foreach (var line in Equipment)
        {
            var taken = line.ItemId == itemId && line.MaterialId == materialId ? Math.Min(quantity, line.Quantity) : 0;
            quantity -= taken;
            if (line.Quantity > taken) equipment.Add(line with { Quantity = line.Quantity - taken });
        }
        return this with { Equipment = equipment };
    }
}

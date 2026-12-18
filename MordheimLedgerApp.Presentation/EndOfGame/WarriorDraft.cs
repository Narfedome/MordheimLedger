using MordheimLedgerApp.Core.Models;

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

    /// <summary>Type de guerrier et nom : ce qui retrouve en base un guerrier créé pendant la Fin de partie (un promu, qui
    /// n'a dans le brouillon qu'un id provisoire), la base ne gardant aucun lien vers son groupe d'origine.</summary>
    public (int? WarriorArchetypeId, string Name) CreationKey { get; init; }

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
    };

    /// <summary>Un exemplaire de moins sur la ligne de cet objet et de ce matériau, qui disparaît à zéro, comme
    /// WarbandService.ConsumeOneWarriorEquipmentAsync. Sans effet si l'objet n'est plus porté.</summary>
    public WarriorDraft WithoutOne(int itemId, int? materialId)
    {
        var equipment = Equipment.ToList();
        var index = equipment.FindIndex(e => e.ItemId == itemId && e.MaterialId == materialId);
        if (index < 0) return this;
        var line = equipment[index];
        if (line.Quantity > 1) equipment[index] = line with { Quantity = line.Quantity - 1 };
        else equipment.RemoveAt(index);
        return this with { Equipment = equipment };
    }
}

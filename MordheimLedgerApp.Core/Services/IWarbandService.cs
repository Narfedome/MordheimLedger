using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Core.Services;

/// <summary>The campaign side: a player's warbands and their rosters, as opposed to the editable Library catalogs.</summary>
public interface IWarbandService
{
    /// <summary>Voir AppDatabase.DataVersion : change à chaque écriture en base. Un écran qui note cette valeur
    /// à son chargement sait, en revenant dessus, s'il doit relire.</summary>
    int DataVersion { get; }

    /// <summary>Exécute toutes les écritures de work (tous services confondus, même connexion) en une seule
    /// transaction : une exception annule tout. Ne pas en imbriquer, ni lancer d'autres écritures en parallèle.</summary>
    Task RunInTransactionAsync(Func<Task> work);

    Task<List<Warband>> GetWarbandsAsync();
    Task<Warband?> GetWarbandAsync(int id);
    Task<string> GetWarbandArchetypeNameAsync(int id, string languageCode);

    /// <summary>Pre-fills Treasury from archetype.StartingTreasury.</summary>
    Task<Warband> CreateWarbandAsync(string name, WarbandArchetype archetype);
    Task SaveWarbandAsync(Warband warband);
    Task DeleteWarbandAsync(int warbandId);

    Task<List<Warrior>> GetWarriorsAsync(int warbandId, string languageCode);

    /// <summary>Rulebook "calculate the warband rating" - sum over every non-Dead/non-Retired warrior
    /// (Sick included) of Core.Rules.WarbandRatingRules.WarriorContribution (single source of truth,
    /// shared with WarbandDetailViewModel's own copy of this sum). Lightweight (WarriorEntity columns
    /// only, no equipment/skills/spells joins) so it's cheap to call once per row in a warband list.</summary>
    Task<int> GetWarbandRatingAsync(int warbandId);

    /// <summary>Copies archetype.Cost/stats onto a new Warrior via WarriorArchetype.ToWarrior().</summary>
    /// <param name="headCount">Always 1 for a Hero. For a Henchman group, how many models it starts with
    /// - see Models.Warrior.HeadCount.</param>
    Task<Warrior> RecruitWarriorAsync(int warbandId, WarriorArchetype archetype, string name, int headCount = 1);

    /// <summary>Recruits a Hired Sword (see Models.Library.HiredSword) via HiredSword.ToWarrior() -
    /// mirrors RecruitWarriorAsync above, always HeadCount 1 (only one of each type per warband, never a
    /// group). Also inserts his fixed starting gear as real WarriorEquipment rows (startingEquipment,
    /// already resolved by the caller from HiredSword.StartingEquipmentIds) - CanUseEquipment is false on
    /// the resulting Warrior so no more can ever be added/removed from the roster UI afterwards. Does NOT
    /// touch Warband.Treasury - the caller deducts HireCost (or skips it entirely for "Returning a
    /// Favour"'s free grant) using the same inline idiom as every other cost in this codebase.</summary>
    Task<Warrior> RecruitHiredSwordAsync(int warbandId, HiredSword hiredSword, string name, IReadOnlyList<EquipmentItem> startingEquipment);

    /// <summary>Same shape as RecruitHiredSwordAsync, for a Dramatis Persona (see
    /// Models.Library.DramatisPersona) - also inserts the character's fixed Skills as real WarriorSkill
    /// rows (startingSkills, DramatisPersona.Skills as-is - a Dramatis Persona already knows these, no
    /// Advance-roll pick involved). Does NOT touch Warband.Treasury or apply a hire fee - deliberately
    /// deferred, see Models.Warrior.DramatisPersonaId's own doc.</summary>
    Task<Warrior> RecruitDramatisPersonaAsync(int warbandId, DramatisPersona dramatisPersona, string name, IReadOnlyList<EquipmentItem> startingEquipment, IReadOnlyList<Skill> startingSkills);

    /// <summary>See Models.Library.DramatisPersona.RequiresCooldownBeforeResearch's own doc.</summary>
    Task<List<int>> GetDramatisPersonaCooldownIdsAsync(int warbandId);
    Task AddDramatisPersonaCooldownAsync(int warbandId, int dramatisPersonaId);
    Task ClearAllDramatisPersonaCooldownsAsync(int warbandId);

    /// <summary>Inserts an already fully-built Warrior as-is (no WarriorArchetype involved) - for the
    /// Henchman-to-Hero promotion (Advance roll 10-12), whose new Hero is cloned from the live group's
    /// own stats/XP (see EntityMapping.CloneAsPromotedHero) rather than seeded from a catalog template.</summary>
    Task InsertWarriorAsync(Warrior warrior);

    Task SaveWarriorAsync(Warrior warrior);

    /// <summary>± un ennemi au compteur d'un Héros. Seule cette colonne est écrite, en relatif : des appuis rapides
    /// s'additionnent quel que soit leur ordre d'arrivée. À l'appelant de ne pas descendre sous zéro et de
    /// mettre à jour ce qu'il affiche : DataVersion ne bouge pas.</summary>
    Task AddEnemiesOutOfActionAsync(int warriorId, int delta);

    /// <summary>Début de partie : remet à zéro le compteur de tous les guerriers de la bande.</summary>
    Task ResetEnemiesOutOfActionAsync(int warbandId);

    Task DeleteWarriorAsync(int warriorId);

    /// <param name="materialRule">Optional material (e.g. "Gromril") chosen for this specific carried
    /// weapon - see WarriorEquipment.MaterialRule.</param>
    /// <param name="foundValueOverride">Carries a stashed find's rolled resale value onto the warrior
    /// (see WarriorEquipment.FoundValueOverride) - only meaningful when called via
    /// EquipWarbandItemToWarriorAsync, null for a normal purchase.</param>
    Task<WarriorEquipment> AddWarriorEquipmentAsync(int warriorId, EquipmentItem item, int quantity = 1, SpecialRule? materialRule = null, int? foundValueOverride = null);
    Task RemoveWarriorEquipmentAsync(int warriorEquipmentId);

    /// <summary>Sets/clears BlessingRule on an ALREADY-carried weapon after the fact - so far only the
    /// Shrine's blessing (Sisters of Sigmar/Witch Hunters, see ExplorationOutcome.GrantsWeaponBlessing),
    /// which attaches the "Blessed Weapon" SpecialRule to a Hero's already-owned weapon rather than a
    /// material chosen at purchase time (see AddWarriorEquipmentAsync). A SEPARATE slot from MaterialRule
    /// (never touches it) - a weapon already Gromril/Ithilmar that also gets blessed keeps both.</summary>
    Task SetWarriorEquipmentBlessingRuleAsync(int warriorEquipmentId, int? blessingSpecialRuleId);

    /// <summary>Equipment held by the warband itself, not yet assigned to a warrior - see
    /// Models.WarbandEquipment. Fed by the End of Game wizard's Exploration step (loot found this way
    /// isn't tied to a specific warrior at the table either) and drained by EquipWarbandItemToWarriorAsync
    /// once the player decides who carries it.</summary>
    Task<List<WarbandEquipment>> GetWarbandEquipmentAsync(int warbandId, string languageCode);

    /// <param name="foundValueOverride">Optional fixed resale value for this specific find, overriding
    /// the usual Cost/MaterialRule.CostMultiplier computation - see WarbandEquipment.FoundValueOverride
    /// (e.g. the Jewelsmith's Quartz Stones/Ruby, whose value is rolled once at find time rather than
    /// fixed in the catalog).</param>
    Task<WarbandEquipment> AddWarbandEquipmentAsync(int warbandId, EquipmentItem item, int quantity = 1, SpecialRule? materialRule = null, int? foundValueOverride = null);
    Task RemoveWarbandEquipmentAsync(int warbandEquipmentId);

    /// <summary>Un exemplaire consommé (objet à usage unique) : quantité - 1, ligne supprimée au dernier. Ligne déjà
    /// disparue (vendue, donnée entre-temps) : rien.</summary>
    Task ConsumeOneWarriorEquipmentAsync(int warriorEquipmentId);
    Task ConsumeOneWarbandEquipmentAsync(int warbandEquipmentId);

    /// <summary>Objets à usage unique pris pour la partie en cours (voir Models.GameItemUse).</summary>
    Task<List<GameItemUse>> GetGameItemUsesAsync(int warbandId);

    /// <summary>Remplace ceux de la bande (une seule partie en cours à la fois) ; liste vide = efface.</summary>
    Task ReplaceGameItemUsesAsync(int warbandId, IReadOnlyList<GameItemUse> uses);

    /// <summary>Hero: moves an entire WarbandEquipment row (its full Quantity) onto him - deletes the stash
    /// row, creates the equivalent WarriorEquipment row. Henchman group: takes ONE identical item (same
    /// item, material and found value) PER MODEL from the stash, across rows if needed, and creates a
    /// quantity-1 (per model) WarriorEquipment row; returns null and changes nothing when the stash holds
    /// fewer than HeadCount (decision 2026-11-11: three swords to equip a group of three).</summary>
    Task<WarriorEquipment?> EquipWarbandItemToWarriorAsync(int warbandEquipmentId, int warriorId);

    /// <summary>Sells an entire WarbandEquipment row (its full Quantity) back for FoundValueOverride, or
    /// Core.Rules.EquipmentPricing.CalculateCost(Item.Cost, MaterialRule.CostMultiplier) * Quantity gc
    /// when unset - same formula as a purchase, applied in reverse - credited to the warband's Treasury.
    /// Only meaningful for a row whose MaterialRule has SpecialRule.IsResaleUpgrade set (e.g. "Ornate
    /// Weapon" from Overturned Cart) or whose Item itself has EquipmentItem.IsSellable set (e.g. the
    /// Jewelsmith's gems - see WarbandEquipment.IsSellable, which checks both) - throws if called on one
    /// without, since the app never lets the player initiate this for an ordinary find or a normal
    /// Gromril/Ithilmar purchase (no generic "sell any equipment" mechanic). Returns the gold amount
    /// credited, for the caller's History sentence/UI feedback.</summary>
    Task<int> SellWarbandItemAsync(int warbandEquipmentId);

    Task<WarriorSkill> AddWarriorSkillAsync(int warriorId, Skill skill);
    Task RemoveWarriorSkillAsync(int warriorSkillId);

    /// <param name="isTemporary">See Models.WarriorInjury.IsTemporary - true only for the "misses next
    /// game(s)" Palier 1 outcomes, cleaned up automatically by RemoveTemporaryInjuriesAsync once the
    /// warrior recovers.</param>
    Task<WarriorInjury> AddWarriorInjuryAsync(int warriorId, Injury injury, bool isTemporary = false);
    Task RemoveWarriorInjuryAsync(int warriorInjuryId);

    /// <summary>Deletes every WarriorInjury row on this warrior flagged IsTemporary - called once
    /// Warrior.SickGamesRemaining reaches 0 (PostBattleSequenceService.
    /// ApplySicknessAsync), so the "légère"/temporary chip disappears the same moment the
    /// warrior becomes Active again. A no-op if none are flagged.</summary>
    Task RemoveTemporaryInjuriesAsync(int warriorId);

    /// <summary>"Rancune"/Bitter Enmity target (see Models.WarriorHatred) - exactly one of the two target
    /// parameters should be non-null/non-empty, matching the resolved HatredTargetKind.</summary>
    Task<WarriorHatred> AddWarriorHatredAsync(int warriorId, int? targetWarbandArchetypeId, string? targetFreeText);
    Task RemoveWarriorHatredAsync(int warriorHatredId);

    Task<WarriorSpell> AddWarriorSpellAsync(int warriorId, Spell spell);
    Task RemoveWarriorSpellAsync(int warriorSpellId);

    /// <summary>Met à jour un sort appris (réduction de difficulté d'un doublon, voir WarriorSpell.DifficultyReduction).</summary>
    Task SaveWarriorSpellAsync(WarriorSpell spell);

    Task<WarriorMutation> AddWarriorMutationAsync(int warriorId, Mutation mutation);
    Task RemoveWarriorMutationAsync(int warriorMutationId);

    /// <summary>Most recent first.</summary>
    Task<List<HistoryEntry>> GetHistoryEntriesAsync(int warbandId);

    /// <summary>Stamps Date = DateTime.Now.</summary>
    Task AddHistoryEntryAsync(int warbandId, string text);
}

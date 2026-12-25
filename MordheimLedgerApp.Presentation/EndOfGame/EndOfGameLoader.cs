using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.Text;
using MordheimLedgerApp.Presentation.Warbands;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Lit en base tout ce qu'une Fin de partie demande à son ouverture, et répartit le Codex entre les groupes d'étapes. Sans
/// état ni propriété liée : à appeler hors du thread d'interface, que ces lectures bloqueraient (0,7 s sur Android).</summary>
public sealed class EndOfGameLoader(IWarbandService warbands, ILibraryReader library, ILocalizer loc)
{
    /// <summary>Null si la bande n'existe plus.</summary>
    public async Task<EndOfGameData?> LoadAsync(int warbandId, string language)
    {
        var warband = await warbands.GetWarbandAsync(warbandId);
        if (warband is null) return null;

        var explorationResults = await library.GetExplorationResultsAsync(language);
        var equipment = await library.GetEquipmentItemsAsync(language);
        var specialRules = await library.GetSpecialRulesAsync(language);
        var specialRulesByOfficialId = ByOfficialId(specialRules, r => r.OfficialId);
        var skillIdsByOfficialId = ByOfficialId(await library.GetSkillsAsync(language), s => s.OfficialId).ToDictionary(kv => kv.Key, kv => kv.Value.Id);

        var warbandArchetype = (await library.GetWarbandArchetypeAsync(warband.WarbandArchetypeId, language))!;
        var allWarbandArchetypes = await library.GetWarbandArchetypesAsync(language);
        // Limité aux types de CETTE bande : une branche d'Exploration réservée à une bande ne cite jamais ceux d'une autre.
        var warriorArchetypes = await library.GetWarriorArchetypesAsync(warband.WarbandArchetypeId, language);
        var warriorArchetypesByOfficialId = ByOfficialId(warriorArchetypes, a => a.OfficialId);

        var injuries = await library.GetInjuriesAsync(language);
        var hiredSwords = await library.GetHiredSwordsAsync(language);
        var pitFighter = hiredSwords.FirstOrDefault(h => h.OfficialId == OfficialIds.PitFighterHiredSword);
        var dramatisPersonae = await library.GetDramatisPersonaeAsync(language);

        var opening = await WarbandSnapshot.LoadAsync(warbands, warbandId, language);
        var gameItemUses = warband.GameInProgress ? await warbands.GetGameItemUsesAsync(warbandId) : [];
        var cooldownPersonaIds = await warbands.GetDramatisPersonaCooldownIdsAsync(warbandId);

        var warriors = new WarriorRosterBuilder(loc, warriorArchetypes, hiredSwords, dramatisPersonae, warbandArchetype.SpecialRules,
                warbandArchetype.MagicSchools, allWarbandArchetypes.ToDictionary(a => a.Id, a => a.Name), await library.GetMagicSchoolsAsync(language),
                specialRulesByOfficialId.GetValueOrDefault(OfficialIds.LeaderRule))
            .Build(await warbands.GetWarriorsAsync(warbandId, language));

        return new EndOfGameData(warband, opening, warriors, skillIdsByOfficialId, pitFighter,
            equipment.Where(e => pitFighter?.StartingEquipmentIds.Contains(e.Id) == true).ToList(),
            new ResultCatalog(equipment, specialRules, gameItemUses),
            new InjuryCatalog(injuries, async current => await library.GetWarbandArchetypesAsync(current),
                warriorArchetypesByOfficialId.GetValueOrDefault(OfficialIds.ZombieWarrior),
                warbandArchetype.OfficialId == OfficialIds.UndeadWarband, warbandArchetype.OfficialId == OfficialIds.CultOfThePossessedWarband),
            new ExplorationCatalog(explorationResults, ByOfficialId(equipment, e => e.OfficialId), specialRulesByOfficialId, warriorArchetypesByOfficialId,
                ByOfficialId(allWarbandArchetypes, a => a.OfficialId).ToDictionary(kv => kv.Key, kv => kv.Value.Name),
                warbandArchetype.OfficialId ?? string.Empty, equipment, FindWarriorArchetypeAsync),
            new MercenaryCatalog(hiredSwords, dramatisPersonae, specialRulesByOfficialId.GetValueOrDefault(OfficialIds.FistfulOfCrownsRule)?.Id,
                dramatisPersonae.ToDictionary(p => p.Id, p => EquipmentQuantityChip.GroupFrom(p.StartingEquipmentIds, equipment)), equipment),
            new RecruitmentCatalog(warbandArchetype, warriorArchetypes),
            new TradingCatalog(warband.WarbandArchetypeId, equipment, cooldownPersonaIds)
            {
                EquipmentListIdsByArchetypeId = warriorArchetypes.ToDictionary(a => a.Id, a => a.EquipmentListId),
                GetListItemIdsAsync = async listId => await library.GetEquipmentListItemIdsAsync(listId),
                // Lus à la demande, dans la langue du moment.
                GetSpellsAsync = async () => await library.GetSpellsAsync(loc.Language),
                GetMagicSchoolsAsync = async () => await library.GetMagicSchoolsAsync(loc.Language),
            });
    }

    /// <summary>Les tables du livre désignent le Codex par id officiel. Une entrée personnalisée n'en a pas : elles ne la citent
    /// jamais.</summary>
    private static Dictionary<string, T> ByOfficialId<T>(IEnumerable<T> items, Func<T, string?> officialId) =>
        items.Where(i => officialId(i) is not null).ToDictionary(i => officialId(i)!);

    /// <summary>Type de guerrier d'une autre bande (Zombie offert à une bande qui n'est pas Morts-Vivants), cherché dans tout le Codex
    /// à la demande ; null s'il n'existe pas.</summary>
    private async Task<WarriorArchetype?> FindWarriorArchetypeAsync(string officialId, string language)
    {
        var allWarbandIds = (await library.GetWarbandArchetypesAsync(language)).Select(w => w.Id);
        return (await library.GetWarriorArchetypesAsync(allWarbandIds, language)).FirstOrDefault(a => a.OfficialId == officialId);
    }
}

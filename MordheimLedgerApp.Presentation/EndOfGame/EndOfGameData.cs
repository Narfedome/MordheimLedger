using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Exploration;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Injuries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;
using MordheimLedgerApp.Presentation.Warbands;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Ce que <see cref="EndOfGameLoader"/> lit à l'ouverture d'une Fin de partie.</summary>
/// <param name="Opening">Instantané d'ouverture, point de départ du brouillon.</param>
/// <param name="Warriors">Tous les guerriers de la bande, morts et partis compris.</param>
/// <param name="SkillIdsByOfficialId">Id en base de chaque compétence officielle.</param>
/// <param name="PitFighterProfile">L'adversaire de Vendu aux Fosses, jamais recruté ; null s'il a été supprimé du Codex.</param>
/// <param name="PitFighterEquipment">Son équipement de départ.</param>
public sealed record EndOfGameData(
    Warband Warband,
    WarbandSnapshot Opening,
    IReadOnlyList<RosterWarrior> Warriors,
    IReadOnlyDictionary<string, int> SkillIdsByOfficialId,
    HiredSword? PitFighterProfile,
    IReadOnlyList<EquipmentItem> PitFighterEquipment,
    ResultCatalog Result,
    InjuryCatalog Injuries,
    ExplorationCatalog Exploration,
    MercenaryCatalog Mercenaries,
    RecruitmentCatalog Recruitment,
    TradingCatalog Trading);

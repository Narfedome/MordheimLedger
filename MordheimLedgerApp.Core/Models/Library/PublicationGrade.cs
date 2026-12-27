namespace MordheimLedgerApp.Core.Models.Library;

/// <summary>
/// Grade de la publication d'où vient une entrée du Codex (classement de mordheimer.net, seule source de
/// référence retenue, voir CLAUDE.md) - porté par la bande (WarbandArchetype.Grade) et par chaque entrée du
/// catalogue à côté de sa Publication. Core = the original Mordheim
/// Rulebook; Grade1a = GW/Fanatic material deemed "official" in the 2005 Rules Review; Grade1b/1c/2a
/// are progressively less official (fan-made, tested by the community).
/// </summary>
public enum PublicationGrade
{
    Core = 0,
    Grade1a = 1,
    Grade1b = 2,
    Grade1c = 3,
    Grade2a = 4
}

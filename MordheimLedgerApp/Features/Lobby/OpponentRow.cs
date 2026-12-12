namespace MordheimLedgerApp.Features.Lobby;

/// <summary>Une bande adverse dans l'onglet Adversaires de la fiche (partie connectée, v2 lot 4a), avec la présence de son
/// joueur : point vert « Connecté » ou ambre « Déconnecté depuis n min ».</summary>
public sealed record OpponentRow(string PlayerId, string WarbandName, string Detail, bool IsConnected, string PresenceText);

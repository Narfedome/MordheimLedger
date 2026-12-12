namespace MordheimLedgerApp.Features.Lobby;

/// <summary>Une bande adverse dans l'onglet Adversaires de la fiche (partie connectée, v2 lot 4a), avec la présence de son
/// joueur : point vert « Connecté » ou ambre « Déconnecté depuis n min ». ShowPresence faux pendant la reconnexion de cet
/// appareil : la présence des autres n'est plus à jour. CanRemove : chez l'hôte, joueur déconnecté qu'il peut « Retirer ».</summary>
public sealed record OpponentRow(string PlayerId, string PlayerName, string WarbandName, string Detail, bool IsConnected,
    string PresenceText, bool ShowPresence, bool CanRemove);

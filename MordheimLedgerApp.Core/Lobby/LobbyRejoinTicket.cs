using System.Text.Json;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>De quoi reprendre sa place dans une partie connectée après une coupure ou un relancement de l'appli : adresse
/// de l'hôte, joueur et jeton secret remis par l'hôte à l'arrivée. WarbandId = bande de l'appli qui joue la partie ;
/// GameStarted = l'hôte a commencé la partie, il garde donc la place d'un joueur coupé.</summary>
public sealed record LobbyRejoinTicket(string Host, int Port, string Code, string PlayerId, string Token, string HostName, int WarbandId,
    bool GameStarted = false)
{
    public string ToJson() => JsonSerializer.Serialize(this, LobbyProtocol.Options);

    /// <summary>Ticket gardé par l'appli, ou null s'il est absent ou illisible.</summary>
    public static LobbyRejoinTicket? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var ticket = JsonSerializer.Deserialize<LobbyRejoinTicket>(json, LobbyProtocol.Options);
            return ticket is { Host: not null, Code: not null, PlayerId: not null, Token: not null } ? ticket : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Vrai si ce ticket reprend la partie de cette bande.</summary>
    public bool IsFor(int warbandId) => WarbandId == warbandId;
}

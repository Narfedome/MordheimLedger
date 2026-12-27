namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Contrôle de ce qui arrive du réseau, avant que l'appli s'en serve : la lecture du JSON laisse passer des champs
/// absents ou null que les types annoncent toujours remplis. Une partie mal formée est retirée du message, qui est alors
/// ignoré par son lecteur (LobbyHost, LobbyClient) sans couper la connexion.</summary>
internal static class LobbyValidation
{
    private const int MaxPlayerIdLength = 64;

    public static LobbyMessage? Clean(LobbyMessage? message)
    {
        if (message is null) return null;
        if (!IsValid(message.Event)) message.Event = null;
        if (!IsValid(message.Summary)) message.Summary = null;
        if (!IsValid(message.Snapshot)) message.Snapshot = null;
        return message;
    }

    public static bool IsValid(LobbyAnnouncement? announcement) =>
        announcement is { App: LobbyAnnouncement.AppName, HostName: not null, Code: { } code, Port: > 0 and <= 65535 }
        && LobbyAddress.NormalizeCode(code) == code;

    private static bool IsValid(LobbyEvent? message) =>
        message is { Kind: not null, Payload: not null } && IsPlayerId(message.From);

    private static bool IsValid(LobbyWarbandSummary? summary) =>
        summary is { Name: not null, ArchetypeName: not null, WarriorCount: >= 0, Rating: >= 0 };

    private static bool IsValid(LobbySnapshot? snapshot) =>
        snapshot is { Players: not null, Packages: not null }
        && snapshot.Players.All(p => p is { Name: not null } && IsPlayerId(p.Id) && (p.Warband is null || IsValid(p.Warband)))
        && snapshot.Players.DistinctBy(p => p.Id).Count() == snapshot.Players.Count
        && snapshot.Packages.Values.All(package => package is not null);

    /// <summary>Lettres et chiffres seulement : l'identifiant nomme aussi le fichier temporaire de la bande adverse.</summary>
    private static bool IsPlayerId(string? id) =>
        id is { Length: > 0 and <= MaxPlayerIdLength } && id.All(char.IsAsciiLetterOrDigit);
}

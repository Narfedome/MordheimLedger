using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Où joindre une partie : adresse de l'hôte sur le réseau local, port, et code de la partie (exigé à la
/// connexion, il empêche un appareil voisin d'entrer par hasard). Le QR de la salle d'attente porte les trois
/// (« MLL1:192.168.1.23:50123:K7Q482 ») ; le code seul, à saisir sous Windows, retrouve l'hôte par l'annonce UDP
/// (LobbyDiscovery).</summary>
public sealed record LobbyAddress(string Host, int Port, string Code)
{
    private const string QrPrefix = "MLL1:";

    /// <summary>Lettres et chiffres sans ambiguïté à la lecture (pas de 0/O, 1/I/L).</summary>
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public string ToQrText() => $"{QrPrefix}{Host}:{Port}:{Code}";

    public static bool TryParseQr(string text, out LobbyAddress? address)
    {
        address = null;
        text = text.Trim();
        if (!text.StartsWith(QrPrefix, StringComparison.Ordinal)) return false;
        var parts = text[QrPrefix.Length..].Split(':');
        if (parts.Length != 3 || !IPAddress.TryParse(parts[0], out _) || !int.TryParse(parts[1], out var port)
            || port is <= 0 or > 65535 || NormalizeCode(parts[2]) is not { } code)
            return false;
        address = new LobbyAddress(parts[0], port, code);
        return true;
    }

    public static string NewCode() => string.Concat(Enumerable.Range(0, 6).Select(_ => CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)]));

    /// <summary>Code tel qu'affiché (« K7Q-482 »).</summary>
    public static string FormatCode(string code) => code.Length == 6 ? $"{code[..3]}-{code[3..]}" : code;

    /// <summary>Code saisi par le joueur (espaces, tiret, minuscules tolérés), null s'il n'a pas la bonne forme.</summary>
    public static string? NormalizeCode(string? input)
    {
        var code = new string((input ?? string.Empty).ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        return code.Length == 6 && code.All(CodeAlphabet.Contains) ? code : null;
    }

    /// <summary>Adresses IPv4 privées de cet appareil (Wi-Fi, point d'accès, Ethernet), avec leur adresse de diffusion,
    /// la plus probable d'abord (LanOrder). Sans les liens d'un seul appareil (VPN) : personne d'autre ne s'y trouve.
    /// Vide en 4G seule : pas de réseau local, pas de partie connectée.</summary>
    public static IReadOnlyList<(IPAddress Address, IPAddress Broadcast, IPAddress Mask)> LocalNetworks()
    {
        var result = new List<(IPAddress Address, IPAddress Broadcast, IPAddress Mask, int Order)>();
        NetworkInterface[] interfaces;
        try
        {
            interfaces = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
        foreach (var networkInterface in interfaces)
        {
            if (networkInterface.OperationalStatus != OperationalStatus.Up
                || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            IPInterfaceProperties properties;
            try
            {
                properties = networkInterface.GetIPProperties();
            }
            catch (NetworkInformationException)
            {
                continue;
            }
            var order = LanOrder(networkInterface.NetworkInterfaceType, Gateways(properties));
            foreach (var unicast in properties.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || !IsPrivate(unicast.Address)
                    || IsSingleHost(unicast.IPv4Mask)) continue;
                var mask = unicast.IPv4Mask is { } m && !m.Equals(IPAddress.Any) ? m : IPAddress.Parse("255.255.255.0");
                var address = unicast.Address.GetAddressBytes();
                var maskBytes = mask.GetAddressBytes();
                var broadcast = new byte[4];
                for (var i = 0; i < 4; i++) broadcast[i] = (byte)(address[i] | ~maskBytes[i]);
                result.Add((unicast.Address, new IPAddress(broadcast), mask, order));
            }
        }
        return result.OrderBy(n => n.Order).Select(n => (n.Address, n.Broadcast, n.Mask)).ToList();
    }

    /// <summary>Adresse de cet appareil sur le réseau de l'hôte, d'où ouvrir la connexion. Sans elle, Windows essaie l'hôte
    /// absent à travers un VPN actif et s'y tient après son retour (recette du 2026-12-28). Null si aucun réseau local ne
    /// contient l'hôte : le système choisit.</summary>
    internal static IPAddress? LocalAddressFor(string host, IEnumerable<(IPAddress Address, IPAddress Broadcast, IPAddress Mask)> networks)
    {
        if (!IPAddress.TryParse(host, out var target) || target.AddressFamily != AddressFamily.InterNetwork) return null;
        return networks.FirstOrDefault(n => SameNetwork(n.Address, target, n.Mask)).Address;
    }

    private static bool SameNetwork(IPAddress a, IPAddress b, IPAddress mask)
    {
        var (first, second, bits) = (a.GetAddressBytes(), b.GetAddressBytes(), mask.GetAddressBytes());
        return Enumerable.Range(0, 4).All(i => (first[i] & bits[i]) == (second[i] & bits[i]));
    }

    /// <summary>Lien d'un seul appareil (masque /32, un VPN le plus souvent) : aucun joueur ne peut y être.</summary>
    internal static bool IsSingleHost(IPAddress? mask) => IPAddress.Broadcast.Equals(mask);

    /// <summary>0 pour un Wi-Fi ou un Ethernet relié à une box, celui que les autres joueurs partagent ; 1 pour le reste
    /// (VPN, commutateur virtuel, point d'accès de cet appareil), gardé pour le cas où il n'y a que lui.</summary>
    internal static int LanOrder(NetworkInterfaceType type, IEnumerable<IPAddress> gateways) =>
        type is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet
        && gateways.Any(g => g.AddressFamily == AddressFamily.InterNetwork && !g.Equals(IPAddress.Any)) ? 0 : 1;

    private static IReadOnlyList<IPAddress> Gateways(IPInterfaceProperties properties)
    {
        try
        {
            return properties.GatewayAddresses.Select(g => g.Address).ToList();
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException)
        {
            // Android peut refuser la table de routage : l'ordre du système suffit.
            return [];
        }
    }

    /// <summary>Réseaux privés (RFC 1918) : un réseau local de maison ou un point d'accès de téléphone. Exclut l'adresse
    /// 4G (opérateur) et les adresses autoconfigurées (169.254.x.x).</summary>
    internal static bool IsPrivate(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
    }
}

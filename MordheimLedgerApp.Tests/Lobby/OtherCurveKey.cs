using System.Security.Cryptography;
using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests.Lobby;

/// <summary>Faux hôte d'un échange de clés : clé publique P-384 (autre courbe que celle du protocole), cadrée comme
/// une vraie.</summary>
internal static class OtherCurveKey
{
    public static async Task WriteAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        using var otherCurve = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP384);
        await LobbyProtocol.WriteFrameAsync(stream, otherCurve.ExportSubjectPublicKeyInfo(), cancellationToken);
    }
}

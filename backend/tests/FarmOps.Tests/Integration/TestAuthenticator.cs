using System.Formats.Cbor;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FarmOps.Tests.Integration;

/// <summary>
/// A phone's face or fingerprint unlock, in software: makes the same answers a real authenticator does, so the server's
/// checks (challenge, origin, domain, signature, user verification, counter) run against genuine WebAuthn data.
/// </summary>
public sealed class TestAuthenticator
{
    public const string Origin = "http://localhost:4281";
    public const string RpId = "localhost";

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public byte[] CredentialId { get; } = RandomNumberGenerator.GetBytes(32);
    public byte[] UserHandle { get; private set; } = [];

    public static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] FromB64(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    public Dictionary<string, object?> Register(JsonElement options, string origin = Origin, string? challengeOverride = null, bool userVerified = true)
    {
        var challenge = challengeOverride ?? options.GetProperty("challenge").GetString()!;
        UserHandle = FromB64(options.GetProperty("user").GetProperty("id").GetString()!);
        var client = ClientData("webauthn.create", challenge, origin);

        var p = _key.ExportParameters(false);
        var cose = new CborWriter(CborConformanceMode.Ctap2Canonical);
        cose.WriteStartMap(5);
        cose.WriteInt32(1); cose.WriteInt32(2);
        cose.WriteInt32(3); cose.WriteInt32(-7);
        cose.WriteInt32(-1); cose.WriteInt32(1);
        cose.WriteInt32(-2); cose.WriteByteString(p.Q.X!);
        cose.WriteInt32(-3); cose.WriteByteString(p.Q.Y!);
        cose.WriteEndMap();

        var authData = new List<byte>(SHA256.HashData(Encoding.UTF8.GetBytes(RpId)));
        authData.Add((byte)(0x01 | 0x40 | (userVerified ? 0x04 : 0)));
        authData.AddRange(new byte[4]);
        authData.AddRange(new byte[16]);
        authData.Add((byte)(CredentialId.Length >> 8));
        authData.Add((byte)(CredentialId.Length & 0xff));
        authData.AddRange(CredentialId);
        authData.AddRange(cose.Encode());

        var attestation = new CborWriter(CborConformanceMode.Ctap2Canonical);
        attestation.WriteStartMap(3);
        attestation.WriteTextString("fmt"); attestation.WriteTextString("none");
        attestation.WriteTextString("attStmt"); attestation.WriteStartMap(0); attestation.WriteEndMap();
        attestation.WriteTextString("authData"); attestation.WriteByteString(authData.ToArray());
        attestation.WriteEndMap();

        return new()
        {
            ["id"] = B64(CredentialId),
            ["rawId"] = B64(CredentialId),
            ["type"] = "public-key",
            ["response"] = new Dictionary<string, object?>
            {
                ["attestationObject"] = B64(attestation.Encode()),
                ["clientDataJSON"] = B64(client),
            },
        };
    }

    public Dictionary<string, object?> Assert(
        JsonElement options, uint signCount = 1, string origin = Origin, bool userVerified = true, ECDsa? signWith = null, byte[]? credentialId = null)
    {
        var challenge = options.GetProperty("challenge").GetString()!;
        var client = ClientData("webauthn.get", challenge, origin);

        var authData = new List<byte>(SHA256.HashData(Encoding.UTF8.GetBytes(RpId)));
        authData.Add((byte)(0x01 | (userVerified ? 0x04 : 0)));
        authData.Add((byte)(signCount >> 24)); authData.Add((byte)(signCount >> 16)); authData.Add((byte)(signCount >> 8)); authData.Add((byte)signCount);

        var signed = authData.Concat(SHA256.HashData(client)).ToArray();
        var signature = (signWith ?? _key).SignData(signed, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        var id = credentialId ?? CredentialId;

        return new()
        {
            ["id"] = B64(id),
            ["rawId"] = B64(id),
            ["type"] = "public-key",
            ["response"] = new Dictionary<string, object?>
            {
                ["authenticatorData"] = B64(authData.ToArray()),
                ["clientDataJSON"] = B64(client),
                ["signature"] = B64(signature),
                ["userHandle"] = B64(UserHandle),
            },
        };
    }

    public static ECDsa StrangerKey() => ECDsa.Create(ECCurve.NamedCurves.nistP256);

    private static byte[] ClientData(string type, string challenge, string origin) =>
        JsonSerializer.SerializeToUtf8Bytes(new { type, challenge, origin, crossOrigin = false });
}

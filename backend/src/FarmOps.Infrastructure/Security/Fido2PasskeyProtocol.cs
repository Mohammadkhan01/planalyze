using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.Extensions.Options;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;

namespace FarmOps.Infrastructure.Security;

public sealed class PasskeyOptions
{
    public const string SectionName = "Passkeys";

    /// <summary>
    /// The domain people sign in from, for example "farm.example.com" (no https://, no port). A passkey only works on this
    /// domain and its subdomains. Leave empty to switch face and fingerprint sign-in off.
    /// </summary>
    public string? RelyingPartyId { get; set; }

    [StringLength(100)]
    public string RelyingPartyName { get; set; } = "FarmOps";

    /// <summary>The full addresses the web app is served from, such as "https://farm.example.com".</summary>
    public string[] Origins { get; set; } = [];
}

public sealed class Fido2PasskeyProtocol : IPasskeyProtocol
{
    private readonly Fido2? _fido2;

    public Fido2PasskeyProtocol(IOptions<PasskeyOptions> options)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.RelyingPartyId) || o.Origins.Length == 0) return;

        _fido2 = new Fido2(new Fido2Configuration
        {
            ServerDomain = o.RelyingPartyId.Trim(),
            ServerName = o.RelyingPartyName,
            Origins = o.Origins.Select(x => x.TrimEnd('/')).ToHashSet(StringComparer.Ordinal),
        });
    }

    public bool Enabled => _fido2 is not null;

    public string BeginRegistration(PasskeyUser user, IReadOnlyList<byte[]> existingCredentialIds)
    {
        var options = Required.RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User { Id = user.Id.ToByteArray(), Name = user.Email, DisplayName = user.DisplayName },
            ExcludeCredentials = existingCredentialIds.Select(id => new PublicKeyCredentialDescriptor(id)).ToList(),
            AuthenticatorSelection = new AuthenticatorSelection
            {
                // The device's own face, fingerprint or screen lock, found again without typing an email.
                AuthenticatorAttachment = AuthenticatorAttachment.Platform,
                ResidentKey = ResidentKeyRequirement.Required,
                UserVerification = UserVerificationRequirement.Required,
            },
            AttestationPreference = AttestationConveyancePreference.None,
        });
        return options.ToJson();
    }

    public async Task<Result<NewPasskey>> CompleteRegistrationAsync(string responseJson, string optionsJson, CancellationToken ct)
    {
        try
        {
            var response = JsonSerializer.Deserialize<AuthenticatorAttestationRawResponse>(responseJson);
            var options = CredentialCreateOptions.FromJson(optionsJson);
            if (response is null || options is null) return Errors.Validation("That device did not answer correctly.");

            var created = await Required.MakeNewCredentialAsync(new MakeNewCredentialParams
            {
                AttestationResponse = response,
                OriginalOptions = options,
                IsCredentialIdUniqueToUserCallback = (_, _) => Task.FromResult(true),
            }, ct);

            return Result<NewPasskey>.Success(new NewPasskey(created.Id, created.PublicKey, created.User.Id, created.SignCount));
        }
        catch (Exception e) when (e is Fido2VerificationException or JsonException or FormatException or ArgumentException)
        {
            return Errors.Validation("This device could not be set up. Try again, and make sure the screen lock is on.");
        }
    }

    public string BeginLogin() =>
        Required.GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = [],
            UserVerification = UserVerificationRequirement.Required,
        }).ToJson();

    public async Task<Result<VerifiedPasskeyLogin>> CompleteLoginAsync(
        string responseJson, string optionsJson, Func<byte[], CancellationToken, Task<StoredPasskey?>> find, CancellationToken ct)
    {
        try
        {
            var response = JsonSerializer.Deserialize<AuthenticatorAssertionRawResponse>(responseJson);
            var options = AssertionOptions.FromJson(optionsJson);
            if (response is null || options is null) return Errors.Unauthorized("Not recognised.");

            var stored = await find(response.RawId, ct);
            if (stored is null) return Errors.Unauthorized("Not recognised.");

            var result = await Required.MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = response,
                OriginalOptions = options,
                StoredPublicKey = stored.PublicKey,
                StoredSignatureCounter = stored.SignCount,
                IsUserHandleOwnerOfCredentialIdCallback = (args, _) => Task.FromResult(args.UserHandle.AsSpan().SequenceEqual(stored.UserHandle)),
            }, ct);

            return Result<VerifiedPasskeyLogin>.Success(new VerifiedPasskeyLogin(response.RawId, result.SignCount));
        }
        catch (Exception e) when (e is Fido2VerificationException or JsonException or FormatException or ArgumentException)
        {
            return Errors.Unauthorized("Not recognised.");
        }
    }

    private Fido2 Required => _fido2 ?? throw new InvalidOperationException("Face and fingerprint sign-in is not configured.");
}

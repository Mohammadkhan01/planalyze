using FarmOps.Application.Common;

namespace FarmOps.Application.Abstractions;

public sealed record PasskeyUser(Guid Id, string Email, string DisplayName);

public sealed record NewPasskey(byte[] CredentialId, byte[] PublicKey, byte[] UserHandle, uint SignCount);

public sealed record StoredPasskey(byte[] PublicKey, byte[] UserHandle, uint SignCount);

public sealed record VerifiedPasskeyLogin(byte[] CredentialId, uint SignCount);

/// <summary>
/// The WebAuthn part of face and fingerprint sign-in: building the request a device must answer, and checking its answer.
/// Everything crosses this boundary as the JSON a browser produces, so the use case stays free of any library types.
/// </summary>
public interface IPasskeyProtocol
{
    /// <summary>False until the server has been told which web address people sign in from.</summary>
    bool Enabled { get; }

    string BeginRegistration(PasskeyUser user, IReadOnlyList<byte[]> existingCredentialIds);

    Task<Result<NewPasskey>> CompleteRegistrationAsync(string responseJson, string optionsJson, CancellationToken ct);

    string BeginLogin();

    Task<Result<VerifiedPasskeyLogin>> CompleteLoginAsync(
        string responseJson, string optionsJson, Func<byte[], CancellationToken, Task<StoredPasskey?>> find, CancellationToken ct);
}

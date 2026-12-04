using FarmOps.Domain.Common;

namespace FarmOps.Domain.Entities;

/// <summary>
/// A phone or computer that can sign this person in with its own face, fingerprint or screen lock (a passkey).
/// FarmOps stores only the public half of the key; the face or fingerprint never leaves the device.
/// Not <see cref="ITenantOwned"/>: like a password, it is looked up before any tenant is known.
/// </summary>
public sealed class PasskeyCredential : Entity
{
    private PasskeyCredential() { }

    public PasskeyCredential(Guid userId, byte[] credentialId, byte[] publicKey, byte[] userHandle, uint signCount, string label, DateTime nowUtc)
    {
        UserId = userId;
        CredentialId = credentialId;
        PublicKey = publicKey;
        UserHandle = userHandle;
        SignCount = signCount;
        Label = label.Trim();
        CreatedAtUtc = nowUtc;
    }

    public Guid UserId { get; private set; }
    public byte[] CredentialId { get; private set; } = [];
    public byte[] PublicKey { get; private set; } = [];
    public byte[] UserHandle { get; private set; } = [];
    public uint SignCount { get; private set; }

    /// <summary>What the person sees in the list, such as "Chrome on Android".</summary>
    public string Label { get; private set; } = string.Empty;

    public DateTime? LastUsedAtUtc { get; private set; }

    public void RecordUse(uint signCount, DateTime nowUtc)
    {
        SignCount = signCount;
        LastUsedAtUtc = nowUtc;
    }
}

public enum PasskeyPurpose
{
    Register = 1,
    Login = 2,
}

/// <summary>
/// A challenge handed to a device and waiting for its signed answer. It works once and only for a few minutes, so a
/// recorded answer cannot be replayed.
/// </summary>
public sealed class PasskeyChallenge : Entity
{
    private PasskeyChallenge() { }

    public PasskeyChallenge(PasskeyPurpose purpose, Guid? userId, string optionsJson, DateTime expiresAtUtc)
    {
        Purpose = purpose;
        UserId = userId;
        OptionsJson = optionsJson;
        ExpiresAtUtc = expiresAtUtc;
    }

    public PasskeyPurpose Purpose { get; private set; }

    /// <summary>The signed-in person a registration belongs to. Empty for a sign-in, where the device says who it is.</summary>
    public Guid? UserId { get; private set; }

    public string OptionsJson { get; private set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; private set; }
}

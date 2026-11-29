using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

public sealed class User : Entity
{
    private User() { }

    public User(Guid tenantId, string email, string displayName, string passwordHash, UserRole role)
    {
        TenantId = tenantId;
        Email = email.Trim().ToLowerInvariant();
        DisplayName = displayName.Trim();
        PasswordHash = passwordHash;
        Role = role;
    }

    /// <summary>Not <see cref="ITenantOwned"/>: login must find a user by email before any tenant is known.</summary>
    public Guid TenantId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }

    public int FailedLoginCount { get; private set; }
    public DateTime? LockedUntilUtc { get; private set; }

    /// <summary>Set when the owner issued a temporary password; the app asks for a new one at the next sign-in.</summary>
    public bool MustChangePassword { get; private set; }

    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    public bool IsLocked(DateTime nowUtc) => LockedUntilUtc is { } until && until > nowUtc;

    public void RegisterFailedLogin(DateTime nowUtc)
    {
        if (LockedUntilUtc is { } until && until <= nowUtc)
        {
            FailedLoginCount = 0;
            LockedUntilUtc = null;
        }
        FailedLoginCount++;
        if (FailedLoginCount >= MaxFailedLogins) LockedUntilUtc = nowUtc + LockDuration;
    }

    public void RegisterSuccessfulLogin()
    {
        FailedLoginCount = 0;
        LockedUntilUtc = null;
    }

    public void SetPassword(string passwordHash, bool mustChange)
    {
        PasswordHash = passwordHash;
        MustChangePassword = mustChange;
        FailedLoginCount = 0;
        LockedUntilUtc = null;
    }
}

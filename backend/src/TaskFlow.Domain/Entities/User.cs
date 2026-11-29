using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Entities;

public sealed class User : Entity
{
    private User() { }

    public User(string email, string displayName, string passwordHash)
    {
        Email = email.Trim().ToLowerInvariant();
        DisplayName = displayName.Trim();
        PasswordHash = passwordHash;
    }

    public string Email { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
}

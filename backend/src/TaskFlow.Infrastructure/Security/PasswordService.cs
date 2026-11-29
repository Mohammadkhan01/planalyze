using Microsoft.AspNetCore.Identity;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Security;

/// <summary>PBKDF2 (HMAC-SHA512, per-user salt, versioned format) via ASP.NET Core Identity's hasher.</summary>
internal sealed class PasswordService : IPasswordService
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object Subject = new();

    public string Hash(string password) => Hasher.HashPassword(Subject, password);

    public bool Verify(string hash, string password) =>
        Hasher.VerifyHashedPassword(Subject, hash, password) != PasswordVerificationResult.Failed;
}

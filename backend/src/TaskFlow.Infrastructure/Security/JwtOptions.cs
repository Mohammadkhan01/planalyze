using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required] public string Issuer { get; set; } = "TaskFlow";
    [Required] public string Audience { get; set; } = "TaskFlow.Client";

    /// <summary>HMAC-SHA256 signing key. Must be at least 32 characters; supply via user-secrets or environment.</summary>
    [Required, MinLength(32)] public string SigningKey { get; set; } = string.Empty;

    [Range(1, 1440)] public int ExpiryMinutes { get; set; } = 60;
}

using System.ComponentModel.DataAnnotations;

namespace FarmOps.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required] public string Issuer { get; set; } = "FarmOps";
    [Required] public string Audience { get; set; } = "FarmOps.Client";

    /// <summary>HMAC-SHA256 signing key. Must be at least 32 characters; supply via user-secrets or environment.</summary>
    [Required, MinLength(32)] public string SigningKey { get; set; } = string.Empty;

    [Range(1, 1440)] public int ExpiryMinutes { get; set; } = 60;

    [Range(1, 365)] public int RefreshDays { get; set; } = 30;
}

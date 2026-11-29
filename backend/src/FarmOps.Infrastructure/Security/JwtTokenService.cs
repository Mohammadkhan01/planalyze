using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using FarmOps.Application.Abstractions;
using FarmOps.Domain.Entities;

namespace FarmOps.Infrastructure.Security;

internal sealed class JwtTokenService(IOptions<JwtOptions> options, IClock clock) : ITokenService
{
    public const string TenantClaim = "tenant_id";
    public const string RoleClaim = "role";

    private readonly JwtOptions _options = options.Value;

    public RefreshTokenValue NewRefreshToken()
    {
        var raw = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        return new RefreshTokenValue(raw, HashRefreshToken(raw), clock.UtcNow.AddDays(_options.RefreshDays));
    }

    public string HashRefreshToken(string raw) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();

    public AccessToken Create(User user)
    {
        var now = clock.UtcNow;
        var expires = now.AddMinutes(_options.ExpiryMinutes);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));

        var claims = new System.Security.Claims.Claim[]
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(TenantClaim, user.TenantId.ToString()),
            new(RoleClaim, user.Role.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Name, user.DisplayName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now,
            expires: expires,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

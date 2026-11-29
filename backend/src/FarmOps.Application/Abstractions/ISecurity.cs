using FarmOps.Domain.Entities;

namespace FarmOps.Application.Abstractions;

public interface IPasswordService
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

public sealed record RefreshTokenValue(string Raw, string Hash, DateTime ExpiresAtUtc);

public interface ITokenService
{
    AccessToken Create(User user);

    /// <summary>A new random refresh token. Only <see cref="RefreshTokenValue.Hash"/> is ever stored.</summary>
    RefreshTokenValue NewRefreshToken();

    string HashRefreshToken(string raw);
}

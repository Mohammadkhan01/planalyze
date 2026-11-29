using FarmOps.Domain.Entities;

namespace FarmOps.Application.Abstractions;

public interface IPasswordService
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

public interface ITokenService
{
    AccessToken Create(User user);
}

using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Auth;

public interface IAuthService
{
    Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<Result<UserDto>> GetProfileAsync(CancellationToken ct);
}

public sealed class AuthService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IPasswordService passwords,
    ITokenService tokens) : IAuthService
{
    // Verified against when the email is unknown, so unknown-email and wrong-password logins cost the same.
    private readonly string _dummyHash = passwords.Hash(Guid.NewGuid().ToString("N"));

    public async Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return Errors.Conflict("An account with this email already exists.");

        var tenant = new Tenant(request.BusinessName);
        var user = new User(tenant.Id, email, request.DisplayName, passwords.Hash(request.Password), UserRole.Owner);
        db.Tenants.Add(tenant);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        return Build(user, tenant.Name);
    }

    public async Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        var valid = passwords.Verify(user?.PasswordHash ?? _dummyHash, request.Password);
        if (user is null || !valid)
            return Errors.Unauthorized("Invalid email or password.");

        var tenantName = await db.Tenants.Where(t => t.Id == user.TenantId).Select(t => t.Name).FirstAsync(ct);
        return Build(user, tenantName);
    }

    public async Task<Result<UserDto>> GetProfileAsync(CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUser.UserId && u.TenantId == currentUser.TenantId, ct);
        if (user is null) return Errors.NotFound("User not found.");

        var tenantName = await db.Tenants.Where(t => t.Id == user.TenantId).Select(t => t.Name).FirstAsync(ct);
        return Result<UserDto>.Success(ToDto(user, tenantName));
    }

    private Result<AuthResponse> Build(User user, string tenantName)
    {
        var token = tokens.Create(user);
        return Result<AuthResponse>.Success(new AuthResponse(token.Token, token.ExpiresAtUtc, ToDto(user, tenantName)));
    }

    private static UserDto ToDto(User u, string tenantName) => new(u.Id, u.Email, u.DisplayName, u.Role, u.TenantId, tenantName);
}

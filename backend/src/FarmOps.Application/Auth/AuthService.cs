using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Auth;

public interface IAuthService
{
    Task<Result<AuthSession>> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<Result<AuthSession>> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<Result<AuthSession>> RefreshAsync(string? refreshToken, CancellationToken ct);
    Task LogoutAsync(string? refreshToken, CancellationToken ct);
    Task<Result<AuthSession>> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct);
    Task<Result<UserDto>> GetProfileAsync(CancellationToken ct);

    /// <summary>Signs in someone who has just proved who they are some other way, such as with a passkey.</summary>
    Task<Result<AuthSession>> StartSessionAsync(Guid userId, CancellationToken ct);
}

public sealed class AuthService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IPasswordService passwords,
    ITokenService tokens,
    IClock clock) : IAuthService
{
    private const string BadLogin = "Invalid email or password, or the account is temporarily locked.";

    // Verified against when the email is unknown, so unknown-email and wrong-password logins cost the same.
    private readonly string _dummyHash = passwords.Hash(Guid.NewGuid().ToString("N"));

    public async Task<Result<AuthSession>> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return Errors.Conflict("An account with this email already exists.");

        var tenant = new Tenant(request.BusinessName);
        var user = new User(tenant.Id, email, request.DisplayName, passwords.Hash(request.Password), UserRole.Owner);
        db.Tenants.Add(tenant);
        db.Users.Add(user);
        var session = IssueSession(user, tenant.Name, Guid.CreateVersion7());
        await db.SaveChangesAsync(ct);
        return Result<AuthSession>.Success(session);
    }

    public async Task<Result<AuthSession>> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var now = clock.UtcNow;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        var valid = passwords.Verify(user?.PasswordHash ?? _dummyHash, request.Password);

        if (user is null) return Errors.Unauthorized(BadLogin);

        if (user.IsLocked(now) || !valid)
        {
            if (!user.IsLocked(now))
            {
                user.RegisterFailedLogin(now);
                await db.SaveChangesAsync(ct);
            }
            return Errors.Unauthorized(BadLogin);
        }

        user.RegisterSuccessfulLogin();
        var tenantName = await TenantNameAsync(user, ct);
        var session = IssueSession(user, tenantName, Guid.CreateVersion7());
        await db.SaveChangesAsync(ct);
        return Result<AuthSession>.Success(session);
    }

    public async Task<Result<AuthSession>> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return Errors.Unauthorized("Please sign in again.");

        var now = clock.UtcNow;
        var hash = tokens.HashRefreshToken(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null) return Errors.Unauthorized("Please sign in again.");

        if (!stored.IsActive(now))
        {
            // A rotated or revoked token coming back means it may have been copied, so end the whole chain.
            await RevokeFamilyAsync(stored.FamilyId, now, ct);
            return Errors.Unauthorized("Please sign in again.");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == stored.UserId, ct);
        if (user is null || user.IsLocked(now)) return Errors.Unauthorized("Please sign in again.");

        stored.Revoke(now);
        var session = IssueSession(user, await TenantNameAsync(user, ct), stored.FamilyId);
        await db.SaveChangesAsync(ct);
        return Result<AuthSession>.Success(session);
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;
        var hash = tokens.HashRefreshToken(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is not null) await RevokeFamilyAsync(stored.FamilyId, clock.UtcNow, ct);
    }

    public async Task<Result<AuthSession>> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUser.UserId && u.TenantId == currentUser.TenantId, ct);
        if (user is null) return Errors.NotFound("User not found.");
        if (!passwords.Verify(user.PasswordHash, request.CurrentPassword))
            return Errors.Validation("The current password is not correct.");
        if (request.NewPassword == request.CurrentPassword)
            return Errors.Validation("Choose a new password that is different from the current one.");

        user.SetPassword(passwords.Hash(request.NewPassword), mustChange: false);
        var now = clock.UtcNow;
        var open = await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var t in open) t.Revoke(now);

        var session = IssueSession(user, await TenantNameAsync(user, ct), Guid.CreateVersion7());
        await db.SaveChangesAsync(ct);
        return Result<AuthSession>.Success(session);
    }

    public async Task<Result<UserDto>> GetProfileAsync(CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUser.UserId && u.TenantId == currentUser.TenantId, ct);
        if (user is null) return Errors.NotFound("User not found.");
        return Result<UserDto>.Success(ToDto(user, await TenantNameAsync(user, ct)));
    }

    public async Task<Result<AuthSession>> StartSessionAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.IsLocked(clock.UtcNow)) return Errors.Unauthorized("Please sign in again.");

        var session = IssueSession(user, await TenantNameAsync(user, ct), Guid.CreateVersion7());
        await db.SaveChangesAsync(ct);
        return Result<AuthSession>.Success(session);
    }

    private AuthSession IssueSession(User user, string tenantName, Guid familyId)
    {
        var access = tokens.Create(user);
        var refresh = tokens.NewRefreshToken();
        db.RefreshTokens.Add(new RefreshToken(user.Id, familyId, refresh.Hash, refresh.ExpiresAtUtc));
        return new AuthSession(new AuthResponse(access.Token, access.ExpiresAtUtc, ToDto(user, tenantName)), refresh.Raw, refresh.ExpiresAtUtc);
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTime now, CancellationToken ct)
    {
        var family = await db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var t in family) t.Revoke(now);
        await db.SaveChangesAsync(ct);
    }

    private Task<string> TenantNameAsync(User user, CancellationToken ct) =>
        db.Tenants.Where(t => t.Id == user.TenantId).Select(t => t.Name).FirstAsync(ct);

    private static UserDto ToDto(User u, string tenantName) => new(u.Id, u.Email, u.DisplayName, u.Role, u.TenantId, tenantName, u.MustChangePassword);
}

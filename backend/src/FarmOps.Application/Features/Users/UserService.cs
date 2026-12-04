using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Users;

public sealed record CreateUserRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(100, MinimumLength = 2)] string DisplayName,
    [Required, StringLength(128, MinimumLength = 8)] string Password,
    [EnumDataType(typeof(UserRole))] UserRole Role);

public sealed record ResetPasswordRequest([Required, StringLength(128, MinimumLength = 8)] string TemporaryPassword);

public sealed record TeamMemberDto(
    Guid Id, string Email, string DisplayName, UserRole Role, string? Phone = null, AlertChannel AlertChannel = AlertChannel.None, string AlertLanguage = "en", int PasskeyCount = 0);

public interface IUserService
{
    Task<IReadOnlyList<TeamMemberDto>> ListAsync(CancellationToken ct);
    Task<Result<TeamMemberDto>> CreateAsync(CreateUserRequest request, CancellationToken ct);
    Task<Result> ResetPasswordAsync(Guid userId, ResetPasswordRequest request, CancellationToken ct);
    Task<Result> RemovePasskeysAsync(Guid userId, CancellationToken ct);
}

public sealed class UserService(IAppDbContext db, ICurrentUser currentUser, IPasswordService passwords, IClock clock) : IUserService
{
    /// <summary>The owner hands over a temporary password (there is no email service); the person must change it at next sign-in.</summary>
    public async Task<Result> ResetPasswordAsync(Guid userId, ResetPasswordRequest request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == currentUser.TenantId, ct);
        if (user is null) return Result.Failure(Errors.NotFound("Team member not found."));
        if (user.Id == currentUser.UserId) return Result.Failure(Errors.Rule("Use Change password for your own account."));

        user.SetPassword(passwords.Hash(request.TemporaryPassword), mustChange: true);
        var now = clock.UtcNow;
        foreach (var t in await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAtUtc == null).ToListAsync(ct)) t.Revoke(now);
        // A reset usually means a lost or shared phone, so devices that could sign in with a face or fingerprint are cut off too.
        db.PasskeyCredentials.RemoveRange(await db.PasskeyCredentials.Where(c => c.UserId == user.Id).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>Takes away every device a team member can sign in on with a face or fingerprint, for example after a lost phone.</summary>
    public async Task<Result> RemovePasskeysAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == currentUser.TenantId, ct);
        if (user is null) return Result.Failure(Errors.NotFound("Team member not found."));

        db.PasskeyCredentials.RemoveRange(await db.PasskeyCredentials.Where(c => c.UserId == userId).ToListAsync(ct));
        var now = clock.UtcNow;
        foreach (var t in await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct)) t.Revoke(now);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<IReadOnlyList<TeamMemberDto>> ListAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking()
            .Where(u => u.TenantId == currentUser.TenantId)
            .OrderBy(u => u.Role).ThenBy(u => u.DisplayName)
            .Select(u => new TeamMemberDto(u.Id, u.Email, u.DisplayName, u.Role, u.Phone, u.AlertChannel, u.AlertLanguage,
                db.PasskeyCredentials.Count(c => c.UserId == u.Id)))
            .ToListAsync(ct);

    public async Task<Result<TeamMemberDto>> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        if (request.Role == UserRole.Owner)
            return Errors.Rule("There is exactly one owner per business; choose Manager or Worker.");

        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return Errors.Conflict("An account with this email already exists.");

        var user = new User(currentUser.TenantId, email, request.DisplayName, passwords.Hash(request.Password), request.Role);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return Result<TeamMemberDto>.Success(new TeamMemberDto(user.Id, user.Email, user.DisplayName, user.Role));
    }
}

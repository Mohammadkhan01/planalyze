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

public sealed record TeamMemberDto(Guid Id, string Email, string DisplayName, UserRole Role);

public interface IUserService
{
    Task<IReadOnlyList<TeamMemberDto>> ListAsync(CancellationToken ct);
    Task<Result<TeamMemberDto>> CreateAsync(CreateUserRequest request, CancellationToken ct);
}

public sealed class UserService(IAppDbContext db, ICurrentUser currentUser, IPasswordService passwords) : IUserService
{
    public async Task<IReadOnlyList<TeamMemberDto>> ListAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking()
            .Where(u => u.TenantId == currentUser.TenantId)
            .OrderBy(u => u.Role).ThenBy(u => u.DisplayName)
            .Select(u => new TeamMemberDto(u.Id, u.Email, u.DisplayName, u.Role))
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

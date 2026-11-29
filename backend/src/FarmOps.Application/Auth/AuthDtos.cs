using System.ComponentModel.DataAnnotations;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Auth;

public sealed record RegisterRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(100, MinimumLength = 2)] string DisplayName,
    [Required, StringLength(128, MinimumLength = 8)] string Password,
    [Required, StringLength(120, MinimumLength = 2)] string BusinessName);

public sealed record LoginRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128)] string Password);

public sealed record UserDto(Guid Id, string Email, string DisplayName, UserRole Role, Guid TenantId, string TenantName);

public sealed record AuthResponse(string AccessToken, DateTime ExpiresAtUtc, UserDto User);

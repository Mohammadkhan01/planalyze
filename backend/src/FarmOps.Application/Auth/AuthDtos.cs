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

public sealed record ChangePasswordRequest(
    [Required, StringLength(128)] string CurrentPassword,
    [Required, StringLength(128, MinimumLength = 8)] string NewPassword);

public sealed record UserDto(Guid Id, string Email, string DisplayName, UserRole Role, Guid TenantId, string TenantName, bool MustChangePassword = false);

public sealed record AuthResponse(string AccessToken, DateTime ExpiresAtUtc, UserDto User);

/// <summary>What the mobile app gets: the same answer plus the refresh token, which it keeps in the phone's secure storage.</summary>
public sealed record NativeAuthResponse(string AccessToken, DateTime ExpiresAtUtc, UserDto User, string RefreshToken);

/// <summary>Sent by the mobile app, which has no cookie jar it can rely on.</summary>
public sealed record RefreshRequest([StringLength(512)] string? RefreshToken);

/// <summary>What the API layer needs to answer a sign-in: the JSON body, plus the refresh token to put in a cookie.</summary>
public sealed record AuthSession(AuthResponse Response, string RefreshToken, DateTime RefreshExpiresAtUtc);

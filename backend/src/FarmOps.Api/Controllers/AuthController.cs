using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Auth;
using FarmOps.Application.Common;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController(IAuthService auth, IWebHostEnvironment env) : ControllerBase
{
    public const string RefreshCookie = "farmops_refresh";
    private const string CookiePath = "/api/v1/auth";

    /// <summary>Creates a business (tenant) and its owner account.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct) =>
        WithCookie(await auth.RegisterAsync(request, ct), StatusCodes.Status201Created);

    /// <summary>Signs in. The refresh token travels in an HttpOnly cookie, never in the body.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct) =>
        WithCookie(await auth.LoginAsync(request, ct), StatusCodes.Status200OK);

    /// <summary>Swaps the refresh cookie for a new access token and a new cookie (rotation).</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        var result = await auth.RefreshAsync(Request.Cookies[RefreshCookie], ct);
        if (!result.IsSuccess) Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = CookiePath });
        return WithCookie(result, StatusCodes.Status200OK);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await auth.LogoutAsync(Request.Cookies[RefreshCookie], ct);
        Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = CookiePath });
        return NoContent();
    }

    [HttpPost("change-password")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct) =>
        WithCookie(await auth.ChangePasswordAsync(request, ct), StatusCodes.Status200OK);

    [HttpGet("me")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        this.ToActionResult(await auth.GetProfileAsync(ct));

    private IActionResult WithCookie(Result<AuthSession> result, int successStatus)
    {
        if (!result.IsSuccess) return this.ToActionResult(result);

        var session = result.Value!;
        Response.Cookies.Append(RefreshCookie, session.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = !env.IsDevelopment() || Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = session.RefreshExpiresAtUtc
        });
        return StatusCode(successStatus, session.Response);
    }
}

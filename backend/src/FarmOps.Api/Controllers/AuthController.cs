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

    /// <summary>The mobile app sends this header and keeps its refresh token in secure storage instead of a cookie.</summary>
    public const string ClientHeader = "X-FarmOps-Client";

    private bool IsNativeApp => string.Equals(Request.Headers[ClientHeader], "native", StringComparison.OrdinalIgnoreCase);

    /// <summary>Creates a business (tenant) and its owner account.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct) =>
        Answer(await auth.RegisterAsync(request, ct), StatusCodes.Status201Created, IsNativeApp);

    /// <summary>Signs in. In a browser the refresh token travels in an HttpOnly cookie, never in the body.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct) =>
        Answer(await auth.LoginAsync(request, ct), StatusCodes.Status200OK, IsNativeApp);

    /// <summary>Swaps the refresh cookie for a new access token and a new cookie (rotation).</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest? body, CancellationToken ct)
    {
        // The token only comes back in the body when the caller already held it in the body. A page script that can make
        // the browser send the cookie must never be able to read the token out of the answer.
        var fromBody = IsNativeApp && !string.IsNullOrWhiteSpace(body?.RefreshToken);
        var result = await auth.RefreshAsync(fromBody ? body!.RefreshToken : Request.Cookies[RefreshCookie], ct);
        if (!result.IsSuccess && !fromBody) Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = CookiePath });
        return Answer(result, StatusCodes.Status200OK, fromBody);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout([FromBody] RefreshRequest? body, CancellationToken ct)
    {
        var token = IsNativeApp && !string.IsNullOrWhiteSpace(body?.RefreshToken) ? body!.RefreshToken : Request.Cookies[RefreshCookie];
        await auth.LogoutAsync(token, ct);
        Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = CookiePath });
        return NoContent();
    }

    [HttpPost("change-password")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct) =>
        Answer(await auth.ChangePasswordAsync(request, ct), StatusCodes.Status200OK, IsNativeApp);

    [HttpGet("me")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        this.ToActionResult(await auth.GetProfileAsync(ct));

    /// <param name="tokenInBody">The mobile app asked for the token in the body. For a refresh that is only true when it also sent the old token that way.</param>
    private IActionResult Answer(Result<AuthSession> result, int successStatus, bool tokenInBody)
    {
        if (!result.IsSuccess) return this.ToActionResult(result);

        var session = result.Value!;
        if (tokenInBody)
        {
            var r = session.Response;
            return StatusCode(successStatus, new NativeAuthResponse(r.AccessToken, r.ExpiresAtUtc, r.User, session.RefreshToken));
        }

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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Users;

namespace FarmOps.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.CanManageUsers)]
[Route("api/v1/users")]
[Produces("application/json")]
public sealed class UsersController(IUserService users) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TeamMemberDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await users.ListAsync(ct));

    /// <summary>Adds a Manager or Worker to the owner's business.</summary>
    [HttpPost]
    [ProducesResponseType<TeamMemberDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateUserRequest request, CancellationToken ct) =>
        this.ToActionResult(await users.CreateAsync(request, ct), u => StatusCode(StatusCodes.Status201Created, u));
}

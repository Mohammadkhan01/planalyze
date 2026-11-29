using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Expenses;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.CanViewFinance)]
[Route("api/v1")]
[Produces("application/json")]
public sealed class ExpensesController(IExpenseService expenses, IExpenseAttachmentService attachments) : ControllerBase
{
    [HttpGet("expense-categories")]
    [ProducesResponseType<IReadOnlyList<ExpenseCategoryDto>>(StatusCodes.Status200OK)]
    public IActionResult Categories() => Ok(expenses.Categories());

    [HttpGet("expenses")]
    [ProducesResponseType<PagedResult<ExpenseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] Guid? farmId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] string? category, [FromQuery] ExpenseNature? nature,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        this.ToActionResult(await expenses.ListAsync(new ExpenseQuery(farmId, from, to, category, nature, page, pageSize), ct));

    /// <summary>Records an expense once, with a scope; it is spread across cycles when reports are built.</summary>
    [HttpPost("expenses")]
    [ProducesResponseType<ExpenseDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ExpenseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(CreateExpenseRequest request, CancellationToken ct) =>
        this.ToActionResult(await expenses.CreateAsync(request, ct), e => StatusCode(StatusCodes.Status201Created, e));

    /// <summary>Expenses are append-only. A correction is a new row holding a signed delta.</summary>
    [HttpPost("expenses/{id:guid}/adjust")]
    [ProducesResponseType<ExpenseDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Adjust(Guid id, AdjustExpenseRequest request, CancellationToken ct) =>
        this.ToActionResult(await expenses.AdjustAsync(id, request, ct), e => StatusCode(StatusCodes.Status201Created, e));

    /// <summary>Explains how one expense is split across cycles ("how was this split?").</summary>
    [HttpGet("expenses/{id:guid}/allocation")]
    [ProducesResponseType<ExpenseAllocationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Allocation(Guid id, CancellationToken ct) =>
        this.ToActionResult(await expenses.GetAllocationAsync(id, ct));

    /// <summary>Lists the bill photos or PDFs attached to an expense (without the file contents).</summary>
    [HttpGet("expenses/{id:guid}/attachments")]
    [ProducesResponseType<IReadOnlyList<AttachmentDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Attachments(Guid id, CancellationToken ct) =>
        this.ToActionResult(await attachments.ListAsync(id, ct));

    /// <summary>Attaches a bill (JPEG, PNG, WebP or PDF, up to 5 MB) to an expense. At most 5 per expense.</summary>
    [HttpPost("expenses/{id:guid}/attachments")]
    [RequestSizeLimit(ExpenseAttachment.MaxBytes + 64 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<AttachmentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Attach(Guid id, IFormFile file, CancellationToken ct)
    {
        if (file.Length is 0 or > ExpenseAttachment.MaxBytes)
            return Problem(detail: "The file must be between 1 byte and 5 MB.", statusCode: StatusCodes.Status400BadRequest, title: "Bad request");

        await using var stream = file.OpenReadStream();
        using var buffer = new MemoryStream((int)file.Length);
        await stream.CopyToAsync(buffer, ct);
        return this.ToActionResult(await attachments.AddAsync(id, file.FileName, buffer.ToArray(), ct), a => StatusCode(StatusCodes.Status201Created, a));
    }

    /// <summary>Downloads one bill file. Requires the bearer token, so open it from the app rather than a plain link.</summary>
    [HttpGet("expense-attachments/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var result = await attachments.GetAsync(id, ct);
        if (!result.IsSuccess) return this.ToActionResult(result);
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        return File(result.Value!.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpDelete("expense-attachments/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveAttachment(Guid id, CancellationToken ct) =>
        this.ToActionResult(await attachments.RemoveAsync(id, ct));
}

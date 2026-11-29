using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Exports;

namespace FarmOps.Api.Controllers;

/// <summary>CSV downloads that open in Excel or Google Sheets. Owner and Manager only.</summary>
[ApiController]
[Authorize(Policy = Policies.CanViewFinance)]
[Route("api/v1/exports")]
public sealed class ExportsController(IExportService exports) : ControllerBase
{
    [HttpGet("expenses")]
    public async Task<IActionResult> Expenses([FromQuery] Guid farmId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        Csv(await exports.ExpensesAsync(farmId, from, to, ct));

    [HttpGet("sales")]
    public async Task<IActionResult> Sales([FromQuery] Guid farmId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        Csv(await exports.SalesAsync(farmId, from, to, ct));

    [HttpGet("collections")]
    public async Task<IActionResult> Collections([FromQuery] Guid farmId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        Csv(await exports.CollectionsAsync(farmId, from, to, ct));

    [HttpGet("buyers")]
    public async Task<IActionResult> Buyers([FromQuery] Guid farmId, CancellationToken ct) => Csv(await exports.BuyersAsync(farmId, ct));

    [HttpGet("buyers/statement")]
    public async Task<IActionResult> BuyerStatement([FromQuery] Guid farmId, [FromQuery] string buyer, CancellationToken ct) =>
        Csv(await exports.BuyerStatementAsync(farmId, buyer, ct));

    [HttpGet("stock")]
    public async Task<IActionResult> Stock([FromQuery] Guid farmId, CancellationToken ct) => Csv(await exports.StockAsync(farmId, ct));

    [HttpGet("wages")]
    public async Task<IActionResult> Wages([FromQuery] Guid farmId, CancellationToken ct) => Csv(await exports.WagesAsync(farmId, ct));

    private IActionResult Csv(Result<CsvFile> result)
    {
        if (!result.IsSuccess) return this.ToActionResult(result);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(result.Value!.Content, "text/csv; charset=utf-8", result.Value.FileName);
    }
}

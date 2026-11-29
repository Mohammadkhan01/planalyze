using System.ComponentModel.DataAnnotations;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Expenses;

public sealed record CreateExpenseRequest(
    /// <summary>Optional client-generated id. Re-sending the same id returns the original expense instead of creating a duplicate.</summary>
    Guid? Id,
    [Required] Guid FarmId,
    [EnumDataType(typeof(ExpenseScope))] ExpenseScope Scope,
    [EnumDataType(typeof(EnterpriseType))] EnterpriseType? Enterprise,
    Guid? UnitId,
    Guid? CycleId,
    [Required, StringLength(40)] string Category,
    [EnumDataType(typeof(ExpenseNature))] ExpenseNature Nature,
    [EnumDataType(typeof(AllocationMethod))] AllocationMethod Method,
    [Range(0.01, 1_000_000_000)] decimal Amount,
    DateOnly ExpenseDate,
    DateOnly? CoverageStart,
    DateOnly? CoverageEnd,
    [StringLength(120)] string? Vendor,
    [StringLength(500)] string? Note);

public sealed record AdjustExpenseRequest(
    Guid? Id,
    /// <summary>Signed correction added to the original amount (negative to reduce).</summary>
    decimal Delta,
    [StringLength(500)] string? Note);

public sealed record ExpenseDto(
    Guid Id, Guid FarmId, ExpenseScope Scope, EnterpriseType? Enterprise,
    Guid? UnitId, string? UnitName, Guid? CycleId, string? CycleName,
    string Category, ExpenseNature Nature, AllocationMethod Method, decimal Amount,
    DateOnly ExpenseDate, DateOnly CoverageStart, DateOnly CoverageEnd,
    string? Vendor, string? Note, Guid? AdjustsId, int AttachmentCount = 0);

public sealed record ExpenseQuery(
    Guid? FarmId = null, DateOnly? From = null, DateOnly? To = null,
    string? Category = null, ExpenseNature? Nature = null, int Page = 1, int PageSize = 20)
{
    public const int MaxPageSize = 100;

    public ExpenseQuery Normalized() => this with { Page = Math.Max(1, Page), PageSize = Math.Clamp(PageSize, 1, MaxPageSize) };
}

public sealed record AllocationLineDto(Guid? CycleId, string? CycleName, EnterpriseType? Enterprise, decimal Amount, int Days, bool IsIdle);

public sealed record ExpenseAllocationDto(
    Guid ExpenseId, decimal Amount, AllocationMethod Method, ExpenseScope Scope, string? Explanation,
    IReadOnlyList<AllocationLineDto> Lines, decimal AllocatedTotal);

public sealed record ExpenseCategoryDto(string Key, string English, string Bangla);

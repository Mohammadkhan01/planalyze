using System.ComponentModel.DataAnnotations;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Ai;

public sealed record ExpenseDraftRequest(
    [Required, StringLength(500, MinimumLength = 3)] string Text,
    [StringLength(10)] string? Locale);

/// <summary>A suggestion only. Nothing is saved until the user submits the normal create-expense form.</summary>
public sealed record ExpenseDraftDto(
    decimal? Amount,
    string Category,
    ExpenseScope Scope,
    EnterpriseType? Enterprise,
    Guid? FarmId,
    Guid? UnitId,
    Guid? CycleId,
    DateOnly ExpenseDate,
    DateOnly CoverageStart,
    DateOnly CoverageEnd,
    ExpenseNature Nature,
    string? Vendor,
    string? Note,
    IReadOnlyDictionary<string, double> Confidence,
    IReadOnlyList<string> Warnings,
    string Provider);

public sealed class ExpenseDraftOptions
{
    /// <summary>Drafts above this amount are flagged so a mistyped extra zero is noticed.</summary>
    public decimal MaxExpenseAmount { get; set; } = 1_000_000m;
}

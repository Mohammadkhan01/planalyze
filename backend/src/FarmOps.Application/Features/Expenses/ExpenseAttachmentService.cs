using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;

namespace FarmOps.Application.Features.Expenses;

public sealed record AttachmentDto(Guid Id, Guid ExpenseId, string FileName, string ContentType, int SizeBytes, string UploadedBy, DateTime UploadedAtUtc);

public sealed record AttachmentFile(string FileName, string ContentType, byte[] Content);

public interface IExpenseAttachmentService
{
    Task<Result<IReadOnlyList<AttachmentDto>>> ListAsync(Guid expenseId, CancellationToken ct);
    Task<Result<AttachmentDto>> AddAsync(Guid expenseId, string fileName, byte[] content, CancellationToken ct);
    Task<Result<AttachmentFile>> GetAsync(Guid id, CancellationToken ct);
    Task<Result> RemoveAsync(Guid id, CancellationToken ct);
}

public sealed class ExpenseAttachmentService(IAppDbContext db, ICurrentUser currentUser, IBillStorage storage) : IExpenseAttachmentService
{
    public async Task<Result<IReadOnlyList<AttachmentDto>>> ListAsync(Guid expenseId, CancellationToken ct)
    {
        if (!await db.Expenses.AnyAsync(e => e.Id == expenseId, ct))
            return Errors.NotFound("Expense not found.");

        var rows = await db.ExpenseAttachments.AsNoTracking()
            .Where(a => a.ExpenseId == expenseId)
            .OrderBy(a => a.CreatedAtUtc)
            .Select(a => new AttachmentDto(a.Id, a.ExpenseId, a.FileName, a.ContentType, a.SizeBytes, a.UploadedByName, a.CreatedAtUtc))
            .ToListAsync(ct);
        return Result<IReadOnlyList<AttachmentDto>>.Success(rows);
    }

    public async Task<Result<AttachmentDto>> AddAsync(Guid expenseId, string fileName, byte[] content, CancellationToken ct)
    {
        if (!await db.Expenses.AnyAsync(e => e.Id == expenseId, ct))
            return Errors.NotFound("Expense not found.");

        var contentType = BillFileSniffer.Detect(content);
        if (contentType is null)
            return Errors.Validation("Attach a photo (JPEG, PNG, WebP) or a PDF of the bill.");
        if (content.Length > ExpenseAttachment.MaxBytes)
            return Errors.Validation("The file is larger than 5 MB.");

        var count = await db.ExpenseAttachments.CountAsync(a => a.ExpenseId == expenseId, ct);
        if (count >= ExpenseAttachment.MaxPerExpense)
            return Errors.Rule($"An expense can have at most {ExpenseAttachment.MaxPerExpense} bill files.");

        var name = await db.Users.Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "Unknown";
        ExpenseAttachment attachment;
        try
        {
            attachment = new ExpenseAttachment(currentUser.TenantId, expenseId, fileName, contentType, content, currentUser.UserId, name);
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }

        if (!storage.InDatabase)
            attachment.MoveTo(await storage.SaveAsync(currentUser.TenantId, attachment.Id, content, ct));

        db.ExpenseAttachments.Add(attachment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            if (attachment.StorageKey is { } orphan) await storage.DeleteAsync(orphan, CancellationToken.None);
            throw;
        }
        return Result<AttachmentDto>.Success(ToDto(attachment));
    }

    public async Task<Result<AttachmentFile>> GetAsync(Guid id, CancellationToken ct)
    {
        var a = await db.ExpenseAttachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return Errors.NotFound("Bill file not found.");

        var bytes = a.StorageKey is { } key ? await storage.ReadAsync(key, ct) : a.Content;
        return bytes is null
            ? Errors.NotFound("The bill file is missing from storage.")
            : Result<AttachmentFile>.Success(new AttachmentFile(a.FileName, a.ContentType, bytes));
    }

    public async Task<Result> RemoveAsync(Guid id, CancellationToken ct)
    {
        var a = await db.ExpenseAttachments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return Result.Failure(Errors.NotFound("Bill file not found."));
        db.ExpenseAttachments.Remove(a);
        await db.SaveChangesAsync(ct);
        if (a.StorageKey is { } key) await storage.DeleteAsync(key, ct);
        return Result.Success();
    }

    private static AttachmentDto ToDto(ExpenseAttachment a) =>
        new(a.Id, a.ExpenseId, a.FileName, a.ContentType, a.SizeBytes, a.UploadedByName, a.CreatedAtUtc);
}

/// <summary>Decides the file type from its first bytes, so a renamed or spoofed file is not accepted as a bill.</summary>
public static class BillFileSniffer
{
    public static string? Detect(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length >= 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        if (b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        if (b.Length >= 5 && b[..5].SequenceEqual("%PDF-"u8)) return "application/pdf";
        return null;
    }
}

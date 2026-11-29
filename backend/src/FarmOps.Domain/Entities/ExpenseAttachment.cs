using FarmOps.Domain.Common;

namespace FarmOps.Domain.Entities;

/// <summary>A photo or scan of the bill behind an expense. The file itself is kept in the database.</summary>
public sealed class ExpenseAttachment : TenantEntity
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public const int MaxPerExpense = 5;

    private ExpenseAttachment() : base(Guid.Empty) { }

    public ExpenseAttachment(
        Guid tenantId, Guid expenseId, string fileName, string contentType, byte[] content,
        Guid uploadedByUserId, string uploadedByName) : base(tenantId)
    {
        if (content.Length == 0) throw new DomainException("The file is empty.");
        if (content.Length > MaxBytes) throw new DomainException("The file is larger than 5 MB.");
        if (string.IsNullOrWhiteSpace(contentType)) throw new DomainException("The file type is missing.");

        ExpenseId = expenseId;
        FileName = CleanName(fileName);
        ContentType = contentType;
        Content = content;
        SizeBytes = content.Length;
        UploadedByUserId = uploadedByUserId;
        UploadedByName = uploadedByName;
    }

    public Guid ExpenseId { get; private set; }
    public string FileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public int SizeBytes { get; private set; }
    /// <summary>The bytes when stored in the database; null once the file lives in <see cref="StorageKey"/>.</summary>
    public byte[]? Content { get; private set; }

    /// <summary>Where an external store (disk or blob storage) keeps the file; null when it is in the database.</summary>
    public string? StorageKey { get; private set; }
    public Guid UploadedByUserId { get; private set; }
    public string UploadedByName { get; private set; } = string.Empty;

    public void MoveTo(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey)) throw new DomainException("A storage key is required.");
        StorageKey = storageKey;
        Content = null;
    }

    private static string CleanName(string? name)
    {
        var last = (name ?? string.Empty).Replace('\\', '/').Split('/').Last().Trim();
        var cleaned = new string(last.Where(c => !char.IsControl(c)).ToArray());
        if (cleaned.Length == 0) cleaned = "bill";
        return cleaned.Length > 120 ? cleaned[^120..] : cleaned;
    }
}

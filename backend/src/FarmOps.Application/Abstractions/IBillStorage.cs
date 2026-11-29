namespace FarmOps.Application.Abstractions;

/// <summary>Where bill files are kept. The database is the default; a disk (or mounted volume) can be used instead.</summary>
public interface IBillStorage
{
    /// <summary>True when the file stays inside the database row, so there is nothing external to save or delete.</summary>
    bool InDatabase { get; }

    /// <summary>Stores the bytes and returns the key to read them back with.</summary>
    Task<string> SaveAsync(Guid tenantId, Guid attachmentId, byte[] content, CancellationToken ct);

    Task<byte[]?> ReadAsync(string key, CancellationToken ct);

    Task DeleteAsync(string key, CancellationToken ct);
}

using FarmOps.Application.Abstractions;

namespace FarmOps.Infrastructure.Common;

/// <summary>Keeps bill files under a folder as {tenant}/{attachment}. Names are built from GUIDs only, so no user text reaches a path.</summary>
internal sealed class DiskBillStorage(string root) : IBillStorage
{
    public bool InDatabase => false;

    public async Task<string> SaveAsync(Guid tenantId, Guid attachmentId, byte[] content, CancellationToken ct)
    {
        var key = $"{tenantId:N}/{attachmentId:N}";
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, ct);
        return key;
    }

    public async Task<byte[]?> ReadAsync(string key, CancellationToken ct)
    {
        var path = PathFor(key);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, ct) : null;
    }

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        var path = PathFor(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    private string PathFor(string key)
    {
        var full = Path.GetFullPath(Path.Combine(root, key));
        if (!full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid storage key.");
        return full;
    }
}

internal sealed class DatabaseBillStorage : IBillStorage
{
    public bool InDatabase => true;
    public Task<string> SaveAsync(Guid tenantId, Guid attachmentId, byte[] content, CancellationToken ct) => throw new NotSupportedException();
    public Task<byte[]?> ReadAsync(string key, CancellationToken ct) => throw new NotSupportedException();
    public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
}

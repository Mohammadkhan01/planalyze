using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Entities;

namespace FarmOps.Application.Auth;

public sealed record PasskeyStatusDto(bool Enabled);

/// <summary>The request a device must answer. <see cref="Options"/> goes to the browser as it is.</summary>
public sealed record PasskeyOptionsDto(Guid ChallengeId, JsonElement Options);

public sealed record PasskeyRegisterRequest(Guid ChallengeId, JsonElement Response, [StringLength(120)] string? Label);

public sealed record PasskeyLoginRequest(Guid ChallengeId, JsonElement Response);

public sealed record PasskeyDto(Guid Id, string Label, DateTime CreatedAtUtc, DateTime? LastUsedAtUtc);

public interface IPasskeyService
{
    PasskeyStatusDto Status();
    Task<Result<PasskeyOptionsDto>> BeginRegistrationAsync(CancellationToken ct);
    Task<Result<PasskeyDto>> CompleteRegistrationAsync(PasskeyRegisterRequest request, CancellationToken ct);
    Task<Result<PasskeyOptionsDto>> BeginLoginAsync(CancellationToken ct);
    Task<Result<AuthSession>> LoginAsync(PasskeyLoginRequest request, CancellationToken ct);
    Task<IReadOnlyList<PasskeyDto>> ListAsync(CancellationToken ct);
    Task<Result> RemoveAsync(Guid id, CancellationToken ct);
}

public sealed class PasskeyService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IPasskeyProtocol protocol,
    IAuthService auth,
    IClock clock) : IPasskeyService
{
    private static readonly TimeSpan ChallengeLife = TimeSpan.FromMinutes(5);
    private const int MaxPerPerson = 5;
    private const string TooMany = "You can set up face or fingerprint sign-in on at most 5 devices. Remove one first.";
    private const string BadSignIn = "Face or fingerprint sign-in did not work. Sign in with your password instead.";
    private const string Off = "Face and fingerprint sign-in is not switched on for this server.";

    public PasskeyStatusDto Status() => new(protocol.Enabled);

    public async Task<Result<PasskeyOptionsDto>> BeginRegistrationAsync(CancellationToken ct)
    {
        if (!protocol.Enabled) return Errors.Unavailable(Off);

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == currentUser.UserId && u.TenantId == currentUser.TenantId, ct);
        if (user is null) return Errors.NotFound("User not found.");

        var existing = await db.PasskeyCredentials.AsNoTracking().Where(c => c.UserId == user.Id).Select(c => c.CredentialId).ToListAsync(ct);
        if (existing.Count >= MaxPerPerson)
            return Errors.Rule(TooMany);

        var json = protocol.BeginRegistration(new PasskeyUser(user.Id, user.Email, user.DisplayName), existing);
        return await StoreChallengeAsync(PasskeyPurpose.Register, user.Id, json, ct);
    }

    public async Task<Result<PasskeyDto>> CompleteRegistrationAsync(PasskeyRegisterRequest request, CancellationToken ct)
    {
        var challenge = await TakeChallengeAsync(request.ChallengeId, PasskeyPurpose.Register, ct);
        if (challenge is null || challenge.UserId != currentUser.UserId)
            return Errors.Validation("That request has expired. Try again.");

        var verified = await protocol.CompleteRegistrationAsync(request.Response.GetRawText(), challenge.OptionsJson, ct);
        if (!verified.IsSuccess) return Result<PasskeyDto>.Failure(verified.Error!);
        var key = verified.Value!;

        if (await db.PasskeyCredentials.AnyAsync(c => c.CredentialId == key.CredentialId, ct))
            return Errors.Conflict("This device is already set up.");

        var label = string.IsNullOrWhiteSpace(request.Label) ? "This device" : request.Label.Trim();
        var credential = new PasskeyCredential(currentUser.UserId, key.CredentialId, key.PublicKey, key.UserHandle, key.SignCount, label, clock.UtcNow);
        db.PasskeyCredentials.Add(credential);
        await db.SaveChangesAsync(ct);
        return Result<PasskeyDto>.Success(ToDto(credential));
    }

    public async Task<Result<PasskeyOptionsDto>> BeginLoginAsync(CancellationToken ct)
    {
        if (!protocol.Enabled) return Errors.Unavailable(Off);
        return await StoreChallengeAsync(PasskeyPurpose.Login, null, protocol.BeginLogin(), ct);
    }

    public async Task<Result<AuthSession>> LoginAsync(PasskeyLoginRequest request, CancellationToken ct)
    {
        if (!protocol.Enabled) return Errors.Unavailable(Off);

        var challenge = await TakeChallengeAsync(request.ChallengeId, PasskeyPurpose.Login, ct);
        if (challenge is null) return Errors.Unauthorized(BadSignIn);

        PasskeyCredential? credential = null;
        var verified = await protocol.CompleteLoginAsync(request.Response.GetRawText(), challenge.OptionsJson, async (id, token) =>
        {
            credential = await db.PasskeyCredentials.FirstOrDefaultAsync(c => c.CredentialId == id, token);
            return credential is null ? null : new StoredPasskey(credential.PublicKey, credential.UserHandle, credential.SignCount);
        }, ct);
        if (!verified.IsSuccess || credential is null) return Errors.Unauthorized(BadSignIn);

        credential.RecordUse(verified.Value!.SignCount, clock.UtcNow);
        return await auth.StartSessionAsync(credential.UserId, ct);
    }

    public async Task<IReadOnlyList<PasskeyDto>> ListAsync(CancellationToken ct) =>
        await db.PasskeyCredentials.AsNoTracking()
            .Where(c => c.UserId == currentUser.UserId)
            .OrderBy(c => c.CreatedAtUtc)
            .Select(c => new PasskeyDto(c.Id, c.Label, c.CreatedAtUtc, c.LastUsedAtUtc))
            .ToListAsync(ct);

    public async Task<Result> RemoveAsync(Guid id, CancellationToken ct)
    {
        var credential = await db.PasskeyCredentials.FirstOrDefaultAsync(c => c.Id == id && c.UserId == currentUser.UserId, ct);
        if (credential is null) return Result.Failure(Errors.NotFound("That device is not set up."));
        db.PasskeyCredentials.Remove(credential);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<Result<PasskeyOptionsDto>> StoreChallengeAsync(PasskeyPurpose purpose, Guid? userId, string optionsJson, CancellationToken ct)
    {
        var now = clock.UtcNow;
        await db.PasskeyChallenges.Where(c => c.ExpiresAtUtc < now).ExecuteDeleteAsync(ct);

        var challenge = new PasskeyChallenge(purpose, userId, optionsJson, now + ChallengeLife);
        db.PasskeyChallenges.Add(challenge);
        await db.SaveChangesAsync(ct);
        using var doc = JsonDocument.Parse(optionsJson);
        return Result<PasskeyOptionsDto>.Success(new PasskeyOptionsDto(challenge.Id, doc.RootElement.Clone()));
    }

    /// <summary>Removes the challenge first, so it works once even when the answer turns out to be wrong.</summary>
    private async Task<PasskeyChallenge?> TakeChallengeAsync(Guid id, PasskeyPurpose purpose, CancellationToken ct)
    {
        var challenge = await db.PasskeyChallenges.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (challenge is null) return null;

        db.PasskeyChallenges.Remove(challenge);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
        }
        return challenge.Purpose == purpose && challenge.ExpiresAtUtc > clock.UtcNow ? challenge : null;
    }

    private static PasskeyDto ToDto(PasskeyCredential c) => new(c.Id, c.Label, c.CreatedAtUtc, c.LastUsedAtUtc);
}

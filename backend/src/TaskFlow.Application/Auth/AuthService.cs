using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Common;
using TaskFlow.Domain.Entities;

namespace TaskFlow.Application.Auth;

public interface IAuthService
{
    Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<Result<UserDto>> GetProfileAsync(Guid userId, CancellationToken ct);
}

public sealed class AuthService(
    IUserRepository users,
    IUnitOfWork uow,
    IPasswordService passwords,
    ITokenService tokens) : IAuthService
{
    // Constant dummy hash so unknown-email logins cost the same as wrong-password logins.
    private readonly string _dummyHash = passwords.Hash(Guid.NewGuid().ToString("N"));

    public async Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        if (await users.EmailExistsAsync(request.Email, ct))
            return Errors.Conflict("An account with this email already exists.");

        var user = new User(request.Email, request.DisplayName, passwords.Hash(request.Password));
        await users.AddAsync(user, ct);
        await uow.SaveChangesAsync(ct);

        return BuildResponse(user);
    }

    public async Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await users.GetByEmailAsync(request.Email, ct);
        var valid = passwords.Verify(user?.PasswordHash ?? _dummyHash, request.Password);

        if (user is null || !valid)
            return Errors.Unauthorized("Invalid email or password.");

        return BuildResponse(user);
    }

    public async Task<Result<UserDto>> GetProfileAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct);
        return user is null
            ? Errors.NotFound("User not found.")
            : Result<UserDto>.Success(ToDto(user));
    }

    private Result<AuthResponse> BuildResponse(User user)
    {
        var token = tokens.Create(user);
        return Result<AuthResponse>.Success(new AuthResponse(token.Token, token.ExpiresAtUtc, ToDto(user)));
    }

    private static UserDto ToDto(User user) => new(user.Id, user.Email, user.DisplayName);
}

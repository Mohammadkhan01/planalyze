namespace TaskFlow.Application.Abstractions;

public interface ICurrentUser
{
    /// <summary>Id of the authenticated user. Throws when called outside an authenticated request.</summary>
    Guid UserId { get; }
}

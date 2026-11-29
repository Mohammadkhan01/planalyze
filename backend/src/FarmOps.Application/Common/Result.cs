namespace FarmOps.Application.Common;

public enum ErrorType
{
    Validation,
    BusinessRule,
    NotFound,
    Conflict,
    Unauthorized,
    Unavailable
}

public sealed record Error(ErrorType Type, string Message);

public class Result
{
    protected Result(bool isSuccess, Error? error)
    {
        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }
    public Error? Error { get; }

    public static Result Success() => new(true, null);
    public static Result Failure(Error error) => new(false, error);
}

public sealed class Result<T> : Result
{
    private Result(T? value, bool isSuccess, Error? error) : base(isSuccess, error) => Value = value;

    public T? Value { get; }

    public static Result<T> Success(T value) => new(value, true, null);
    public static new Result<T> Failure(Error error) => new(default, false, error);

    public static implicit operator Result<T>(Error error) => Failure(error);
}

public static class Errors
{
    public static Error Validation(string message) => new(ErrorType.Validation, message);
    public static Error Rule(string message) => new(ErrorType.BusinessRule, message);
    public static Error NotFound(string message) => new(ErrorType.NotFound, message);
    public static Error Conflict(string message) => new(ErrorType.Conflict, message);
    public static Error Unauthorized(string message) => new(ErrorType.Unauthorized, message);
    public static Error Unavailable(string message) => new(ErrorType.Unavailable, message);
}

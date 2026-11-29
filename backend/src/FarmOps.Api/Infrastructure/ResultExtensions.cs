using Microsoft.AspNetCore.Mvc;
using FarmOps.Application.Common;

namespace FarmOps.Api.Infrastructure;

public static class ResultExtensions
{
    public static IActionResult ToActionResult<T>(this ControllerBase controller, Result<T> result, Func<T, IActionResult>? onSuccess = null) =>
        result.IsSuccess
            ? onSuccess?.Invoke(result.Value!) ?? controller.Ok(result.Value)
            : controller.Problem(result.Error!);

    public static IActionResult ToActionResult(this ControllerBase controller, Result result, Func<IActionResult>? onSuccess = null) =>
        result.IsSuccess
            ? onSuccess?.Invoke() ?? controller.NoContent()
            : controller.Problem(result.Error!);

    private static ObjectResult Problem(this ControllerBase controller, Error error)
    {
        var (status, title) = error.Type switch
        {
            ErrorType.NotFound => (StatusCodes.Status404NotFound, "Not found"),
            ErrorType.BusinessRule => (StatusCodes.Status422UnprocessableEntity, "Business rule violated"),
            ErrorType.Conflict => (StatusCodes.Status409Conflict, "Conflict"),
            ErrorType.Unauthorized => (StatusCodes.Status401Unauthorized, "Unauthorized"),
            ErrorType.Unavailable => (StatusCodes.Status503ServiceUnavailable, "Service unavailable"),
            _ => (StatusCodes.Status400BadRequest, "Bad request")
        };

        return controller.Problem(detail: error.Message, statusCode: status, title: title);
    }
}

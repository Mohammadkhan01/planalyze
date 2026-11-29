using System.Diagnostics;

namespace FarmOps.Api.Infrastructure;

/// <summary>
/// One log line per request: method, path, status and time, tagged with an id that is also returned to the caller as
/// X-Request-Id so a support question can be matched to a log line. The query string and body are never logged.
/// </summary>
internal sealed class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var id = Guid.NewGuid().ToString("N")[..12];
        context.Response.Headers["X-Request-Id"] = id;
        context.TraceIdentifier = id;

        if (context.Request.Path.StartsWithSegments("/health"))
        {
            await next(context);
            return;
        }

        var clock = Stopwatch.StartNew();
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["RequestId"] = id });
        try
        {
            await next(context);
        }
        finally
        {
            var status = context.Response.StatusCode;
            var level = status >= 500 ? LogLevel.Error : status >= 400 ? LogLevel.Warning : LogLevel.Information;
            logger.Log(level, "{Method} {Path} -> {Status} in {Elapsed} ms (user {UserId})",
                context.Request.Method, context.Request.Path.Value, status, clock.ElapsedMilliseconds,
                context.User.FindFirst("sub")?.Value ?? "anonymous");
        }
    }
}

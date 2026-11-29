using System.Diagnostics;
using Serilog.Context;

namespace MiniInvoice.Api.Extensions;

/// <summary>
/// Gives every request a correlation id: taken from the caller's <c>X-Correlation-Id</c> header when
/// it is safe, otherwise the W3C trace id. It is echoed in the response header, attached to every
/// log line (Serilog property <c>CorrelationId</c>) and added to ProblemDetails, so a user can quote
/// the id from an error and support can find the exact request in the logs.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string Header = "X-Correlation-Id";
    private const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext context)
    {
        var id = context.Request.Headers[Header].FirstOrDefault();
        if (!IsSafe(id))
        {
            id = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
        }

        context.TraceIdentifier = id!;

        // Set just before the response starts: the exception handler clears headers when it
        // replaces a failed response, and error responses are where the id matters most.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[Header] = id;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", id))
        {
            await next(context);
        }
    }

    // Incoming ids go into logs and headers: accept only short, plain tokens.
    private static bool IsSafe(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length <= MaxLength && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}

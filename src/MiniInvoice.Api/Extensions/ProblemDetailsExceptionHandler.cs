using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Application.Approvals;
using MiniInvoice.Application.Common;

namespace MiniInvoice.Api.Extensions;

/// <summary>
/// Maps application exceptions to RFC 9457 ProblemDetails. Anything not handled here
/// falls through to the default handler and becomes a generic 500.
/// </summary>
internal sealed class ProblemDetailsExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails? problem = exception switch
        {
            ValidationException validation => new ValidationProblemDetails(
                validation.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => ToCamelCase(g.Key), g => g.Select(e => e.ErrorMessage).Distinct().ToArray()))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "One or more validation errors occurred.",
            },
            NotFoundException notFound => new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Resource not found.",
                Detail = notFound.Message,
            },
            ConflictException conflict => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflict with existing data.",
                Detail = conflict.Message,
            },
            ApprovalRequiredException required => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Approval required.",
                Detail = required.Message,
                Extensions = { ["approvalRequired"] = true },
            },
            ForbiddenException forbidden => new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Not allowed.",
                Detail = forbidden.Message,
            },
            UnauthorizedException unauthorized => new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Sign-in failed.",
                Detail = unauthorized.Message,
            },
            IdempotencyKeyReusedException reused => new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Idempotency-Key reused with a different request.",
                Detail = reused.Message,
            },
            _ => null,
        };

        if (problem is null)
        {
            return false;
        }

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    // Match the JSON property names clients send: "TaxId" -> "taxId", "Lines[0].ProductId" -> "lines[0].productId".
    // Header names such as "Idempotency-Key" are left as they are.
    private static string ToCamelCase(string name) =>
        name.Contains('-') ? name : string.Join('.', name.Split('.').Select(part =>
            string.IsNullOrEmpty(part) ? part : char.ToLowerInvariant(part[0]) + part[1..]));
}

using FluentValidation;

namespace MiniInvoice.Application.Common;

internal static class ValidatorExtensions
{
    /// <summary>Validates and throws <see cref="ValidationException"/>; the API maps it to a 400 ProblemDetails.</summary>
    public static async Task EnsureValidAsync<T>(this IValidator<T> validator, T instance, CancellationToken cancellationToken)
    {
        var result = await validator.ValidateAsync(instance, cancellationToken);
        if (!result.IsValid)
        {
            throw new ValidationException(result.Errors);
        }
    }
}

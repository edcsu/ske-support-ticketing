using Ardalis.Result;
using FluentValidation;
using MediatR;

namespace SupportDesk.SharedKernel;

/// <summary>Checks a request before its handler runs, and returns the problems as a Result instead of throwing.</summary>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var errors = new List<ValidationError>();
        foreach (var validator in validators)
        {
            var outcome = await validator.ValidateAsync(request, ct);
            errors.AddRange(outcome.Errors.Select(e => new ValidationError(e.PropertyName, e.ErrorMessage, e.ErrorCode, ValidationSeverity.Error)));
        }
        if (errors.Count == 0) return await next(ct);

        if (typeof(TResponse) == typeof(Result)) return (TResponse)(object)Result.Invalid(errors);
        if (typeof(TResponse).IsGenericType && typeof(TResponse).GetGenericTypeDefinition() == typeof(Result<>))
        {
            var invalid = typeof(TResponse).GetMethod("Invalid", [typeof(IEnumerable<ValidationError>)])!;
            return (TResponse)invalid.Invoke(null, [errors])!;
        }
        throw new InvalidOperationException($"{typeof(TRequest).Name} has a validator, so it must return a Result.");
    }
}

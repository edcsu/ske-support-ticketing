using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SupportDesk.Web;

/// <summary>Problems a person can do something about: bad requests, and two people changing the same thing.</summary>
internal sealed class ExpectedErrorHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var problem = exception switch
        {
            DbUpdateConcurrencyException => new ProblemDetails { Status = 409, Title = "Someone else changed this first", Detail = "Reload to see the latest, then try again." },
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                new ProblemDetails { Status = 409, Title = "That already exists" },
            BadHttpRequestException bad => new ProblemDetails { Status = bad.StatusCode, Title = "We couldn't read that request" },
            _ => null
        };
        if (problem is null) return false;
        http.Response.StatusCode = problem.Status!.Value;
        return await problems.TryWriteAsync(new() { HttpContext = http, ProblemDetails = problem });
    }
}

/// <summary>Everything else. The details go to the log, never to the caller, except in development.</summary>
internal sealed class UnexpectedErrorHandler(IProblemDetailsService problems, IHostEnvironment environment, ILogger<UnexpectedErrorHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        logger.LogError(exception, "{Method} {Path} failed", http.Request.Method, http.Request.Path);
        http.Response.StatusCode = 500;
        return await problems.TryWriteAsync(new()
        {
            HttpContext = http,
            ProblemDetails = new()
            {
                Status = 500, Title = "Something went wrong",
                Detail = environment.IsDevelopment() ? exception.Message : "It's not you. Please try again in a moment."
            }
        });
    }
}

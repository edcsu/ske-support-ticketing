using System.Text.Json;
using Ardalis.Result;
using Microsoft.AspNetCore.Http;
using HttpResult = Microsoft.AspNetCore.Http.IResult;

namespace SupportDesk.SharedKernel.Web;

public static class ResultExtensions
{
    /// <summary>Turns a Result into a response. Every failure uses the same ProblemDetails shape.</summary>
    public static HttpResult ToApi<T>(this Result<T> result, Func<T, HttpResult>? onSuccess = null)
    {
        if (!result.IsSuccess) return Failure(result.Status, result.Errors, result.ValidationErrors);
        if (onSuccess is not null) return onSuccess(result.Value);
        return typeof(T) == typeof(Result) ? Results.NoContent() : Results.Ok(result.Value);
    }

    public static HttpResult ToApi(this Result result) =>
        result.IsSuccess ? Results.NoContent() : Failure(result.Status, result.Errors, result.ValidationErrors);

    private static HttpResult Failure(ResultStatus status, IEnumerable<string> errors, IEnumerable<ValidationError> invalid)
    {
        if (status == ResultStatus.Invalid)
        {
            return Results.ValidationProblem(invalid
                .GroupBy(e => JsonNamingPolicy.CamelCase.ConvertName(e.Identifier ?? ""))
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()),
                title: "Please check the form");
        }

        var (code, title) = status switch
        {
            ResultStatus.NotFound => (404, "Not found"),
            ResultStatus.Forbidden => (403, "You don't have access to this"),
            ResultStatus.Unauthorized => (401, "Please sign in"),
            ResultStatus.Conflict => (409, "Someone else changed this first"),
            ResultStatus.Error => (422, "That can't be done"),
            _ => (500, "Something went wrong")
        };
        var detail = string.Join(" ", errors);
        return Results.Problem(statusCode: code, title: title, detail: detail.Length > 0 ? detail : null);
    }
}

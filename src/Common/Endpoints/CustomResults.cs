using System.Globalization;
using Microsoft.AspNetCore.Http;
using SharedKernel;

namespace Common.Endpoints;

/// <summary>The only place where an <see cref="Error"/> becomes an HTTP response. Clients localise by <c>code</c>.</summary>
public static class CustomResults
{
    public static IResult Problem(Result result)
    {
        if (result.IsSuccess)
        {
            throw new InvalidOperationException("Cannot build a problem response from a successful result.");
        }

        var error = result.Error;
        var status = error.Type switch
        {
            ErrorType.Validation or ErrorType.Problem => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.TooManyRequests => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status500InternalServerError,
        };

        // An unexpected failure must not leak its description to the client.
        var detail = error.Type == ErrorType.Failure ? "An unexpected error occurred." : error.Description;

        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
        foreach (var (key, value) in error.Details ?? new Dictionary<string, object?>())
        {
            extensions[key] = value;
        }

        var problem = Results.Problem(title: error.Code, detail: detail, statusCode: status, extensions: extensions);
        return error.RetryAfter is { } retryAfter ? new WithRetryAfter(problem, retryAfter) : problem;
    }

    private sealed class WithRetryAfter(IResult inner, TimeSpan retryAfter) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            httpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            return inner.ExecuteAsync(httpContext);
        }
    }
}

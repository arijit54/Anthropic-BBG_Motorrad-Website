using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace BBG.BuildingBlocks.Web.Errors;

internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // Malformed JSON, wrong types, missing body: the client's fault, not ours.
        if (exception is BadHttpRequestException badRequest)
        {
            logger.LogInformation("Rejected malformed request {Method} {Path}: {Message}", httpContext.Request.Method, httpContext.Request.Path, badRequest.InnerException?.Message ?? badRequest.Message);
            return await WriteAsync(httpContext, badRequest.StatusCode, "invalid_request", "The request body is missing or malformed.", cancellationToken);
        }

        logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        return await WriteAsync(httpContext, StatusCodes.Status500InternalServerError, "server_error", "An unexpected error occurred.", cancellationToken);
    }

    private static async ValueTask<bool> WriteAsync(HttpContext httpContext, int status, string title, string detail, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = title, Detail = detail }, cancellationToken);
        return true;
    }
}

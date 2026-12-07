using System.Data.Common;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;

namespace Reqviora.Api.Middleware;

public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client disconnected; do not attempt another response.
            return;
        }
        catch (Exception exception)
        {
            // Do not rewrite headers or append an error document to an already-started response.
            if (context.Response.HasStarted)
                throw;

            var (status, title) = exception switch
            {
                DbUpdateConcurrencyException => (HttpStatusCode.Conflict, "The resource changed. Reload and retry."),
                _ when HasTransientDatabaseFailure(exception) => (HttpStatusCode.ServiceUnavailable, "The service is temporarily unavailable. Try again later."),
                UnauthorizedAccessException => (HttpStatusCode.Forbidden, "Project access is denied."),
                KeyNotFoundException => (HttpStatusCode.NotFound, "The requested resource was not found."),
                ArgumentException => (HttpStatusCode.BadRequest, "The request content is invalid."),
                InvalidOperationException => (HttpStatusCode.Conflict, "The requested workflow transition is not allowed."),
                _ => (HttpStatusCode.InternalServerError, "An unexpected error occurred.")
            };

            if (status == HttpStatusCode.InternalServerError)
                logger.LogError(exception, "Unhandled request failure");
            else if (status == HttpStatusCode.ServiceUnavailable)
                logger.LogWarning("Request unavailable because of a transient database failure");
            else if (exception is InvalidOperationException)
                logger.LogWarning(exception, "Request rejected with {StatusCode}: {Reason}", (int)status, title);
            else
                logger.LogInformation("Request rejected with {StatusCode}: {Reason}", (int)status, title);

            context.Response.StatusCode = (int)status;
            context.Response.ContentType = "application/problem+json";
            var problem = new ProblemDetails
            {
                Status = (int)status,
                Title = title,
                Type = $"https://httpstatuses.com/{(int)status}",
                Instance = context.Request.Path
            };
            problem.Extensions["correlationId"] = context.TraceIdentifier;
            await context.Response.WriteAsync(JsonSerializer.Serialize(problem), context.RequestAborted);
        }
    }

    private static bool HasTransientDatabaseFailure(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is DbException { IsTransient: true })
                return true;
        }

        return false;
    }
}

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Reqviora.Api.Middleware;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed class ExceptionHandlingMiddlewareTests
{
    [Theory]
    [InlineData(true, StatusCodes.Status503ServiceUnavailable)]
    [InlineData(false, StatusCodes.Status409Conflict)]
    public async Task Separates_transient_database_unavailability_from_workflow_conflicts(
        bool databaseFailure, int expectedStatus)
    {
        const string privateDetail = "Private connection or workflow detail";
        var exception = new InvalidOperationException(privateDetail,
            databaseFailure ? new NpgsqlException(privateDetail, new TimeoutException()) : null);
        using var body = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Response.Body = body;
        var middleware = new ExceptionHandlingMiddleware(_ => throw exception,
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(expectedStatus, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        body.Position = 0;
        using var reader = new StreamReader(body);
        Assert.DoesNotContain(privateDetail, await reader.ReadToEndAsync());
    }
}

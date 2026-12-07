using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Reqviora.Api.Middleware;
using Xunit;

namespace Reqviora.Api.IntegrationTests;

public sealed class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task Logs_the_workflow_exception_without_exposing_private_details()
    {
        const string privateDetail = "Private workflow diagnostic";
        var exception = new InvalidOperationException(privateDetail);
        var logger = new CapturingLogger();
        using var body = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Response.Body = body;
        var middleware = new ExceptionHandlingMiddleware(_ => throw exception, logger);

        await middleware.InvokeAsync(context);

        Assert.Same(exception, logger.Exception);
        body.Position = 0;
        using var reader = new StreamReader(body);
        Assert.DoesNotContain(privateDetail, await reader.ReadToEndAsync());
    }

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

    [Fact]
    public async Task Client_abort_does_not_write_a_problem_or_log_a_server_error()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        using var body = new MemoryStream();
        context.Response.Body = body;
        var logger = new CapturingLogger();
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new OperationCanceledException(cancellation.Token), logger);

        await middleware.InvokeAsync(context);

        Assert.Equal(0L, body.Length);
        Assert.Null(logger.Exception);
        Assert.Null(context.Response.ContentType);
    }

    private sealed class CapturingLogger : ILogger<ExceptionHandlingMiddleware>
    {
        public Exception? Exception { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) => Exception = exception;
    }
}

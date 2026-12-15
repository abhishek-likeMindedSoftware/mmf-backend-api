using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyMassFuture.Api.Middlewares;

namespace MyMassFuture.Api.Tests.Pipeline;

public class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task Writes_a_500_envelope_and_hides_the_exception()
    {
        var context = NewContext();
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new InvalidOperationException("Password=hunter2"),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(500);
        var body = await ReadBody(context);
        body.Should().NotContain("hunter2");
        JsonDocument.Parse(body).RootElement.GetProperty("status").GetInt32().Should().Be(500);
    }

    [Fact]
    public async Task Ignores_a_request_the_caller_cancelled()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var context = NewContext();
        context.RequestAborted = cts.Token;
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new OperationCanceledException(),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(200);
        (await ReadBody(context)).Should().BeEmpty();
    }

    private static DefaultHttpContext NewContext() => new()
    {
        RequestServices = new ServiceCollection().BuildServiceProvider(),
        Response = { Body = new MemoryStream() },
    };

    private static async Task<string> ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        return await reader.ReadToEndAsync();
    }
}

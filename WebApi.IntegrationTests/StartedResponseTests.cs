using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WebApi.Errors;
using Xunit;

namespace WebApi.IntegrationTests;

public class StartedResponseTests
{
    [Fact]
    public async Task ExceptionAfterResponseStarts_DoesNotReplaceResponseWithProblemDetails()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var probe = new HandlerProbe();
        using var host = await new HostBuilder()
            .ConfigureWebHost(web => web.UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddProblemDetails();
                    services.AddSingleton<IExceptionHandler>(probe);
                })
                .Configure(app =>
                {
                    app.UseExceptionHandler();
                    app.UseStatusCodePages(async status => await ApiProblemWriter.WriteAsync(status.HttpContext, status.HttpContext.Response.StatusCode));
                    app.Run(async context =>
                    {
                        context.Response.ContentType = "text/plain";
                        await context.Response.WriteAsync("started");
                        await context.Response.Body.FlushAsync();
                        await release.Task.WaitAsync(TimeSpan.FromSeconds(10));
                        failing.SetResult();
                        throw new InvalidOperationException("after response started");
                    });
                }))
            .StartAsync();
        using var client = host.GetTestClient();
        using var response = await client.GetAsync("/", HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        var stream = await response.Content.ReadAsStreamAsync();
        var bytes = new byte[7];
        Assert.Equal(7, await stream.ReadAsync(bytes));
        Assert.Equal("started", System.Text.Encoding.UTF8.GetString(bytes));
        release.SetResult();
        await failing.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var error = await Assert.ThrowsAsync<IOException>(async () => await stream.ReadAsync(bytes).AsTask().WaitAsync(TimeSpan.FromSeconds(10)));
        var cause = Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Equal("after response started", cause.Message);
        Assert.Equal(0, probe.Calls);
    }

    private sealed class HandlerProbe : IExceptionHandler
    {
        public int Calls;
        public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            return ValueTask.FromResult(true);
        }
    }
}

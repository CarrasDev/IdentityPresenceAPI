using System.Collections.Concurrent;
using System.Net;
using Domain;
using Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace WebApi.IntegrationTests;

public class UnexpectedErrorTests : ApiTestBase
{
    private readonly CaptureProvider logs = new();
    private readonly FailureRepository repository = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<ILoggerProvider>(logs);
        services.AddSingleton<IRepository<PersonEntity, Guid>>(repository);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnexpectedExceptions_AreSanitizedAndLoggedOnceWithTraceId(bool argument)
    {
        repository.Failure = argument ? new ArgumentException("SECRET SQL diagnostic") : new InvalidOperationException("SECRET SQL diagnostic");
        var response = await Client.GetAsync("/api/persons");
        await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SECRET", body);
        Assert.DoesNotContain("SQL", body);
        Assert.DoesNotContain("Exception", body);
        using var json = System.Text.Json.JsonDocument.Parse(body);
        var traceId = json.RootElement.GetProperty("traceId").GetString();
        var entry = Assert.Single(logs.Entries.Where(e => ReferenceEquals(e.Exception, repository.Failure)));
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains(traceId!, entry.Message);
    }

    private sealed class FailureRepository : IRepository<PersonEntity, Guid>
    {
        public Exception Failure { get; set; } = new InvalidOperationException();
        public Task<IEnumerable<PersonEntity>> GetAllAsync() => Task.FromException<IEnumerable<PersonEntity>>(Failure);
        public Task<PersonEntity?> GetByIdAsync(Guid id) => throw new NotSupportedException();
        public Task AddAsync(PersonEntity entity) => throw new NotSupportedException();
        public Task UpdateAsync(PersonEntity entity) => throw new NotSupportedException();
        public Task DeleteAsync(PersonEntity entity) => throw new NotSupportedException();
        public Task<int> SaveChangesAsync() => throw new NotSupportedException();
    }

    private sealed class CaptureProvider : ILoggerProvider
    {
        public ConcurrentQueue<Entry> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(Entries);
        public void Dispose() { }
        public sealed record Entry(LogLevel Level, Exception? Exception, string Message);
        private sealed class CaptureLogger(ConcurrentQueue<Entry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => entries.Enqueue(new Entry(logLevel, exception, formatter(state, exception)));
        }
    }
}

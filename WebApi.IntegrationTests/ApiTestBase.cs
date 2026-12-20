using System.Net.Http.Json;
using Data.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WebApi.EndPoints;
using Xunit;

namespace WebApi.IntegrationTests;

public abstract class ApiTestBase : IAsyncLifetime
{
    private const string Prefix = "IdentityPresence_WebApiTest_";
    private const string Server = @"(localdb)\MSSQLLocalDB";
    private readonly Guid id = Guid.NewGuid();
    private string DatabaseName => $"{Prefix}{id:N}";
    private string ConnectionString => new SqlConnectionStringBuilder
    {
        DataSource = Server,
        InitialCatalog = DatabaseName,
        IntegratedSecurity = true,
        TrustServerCertificate = true,
        Pooling = false
    }.ConnectionString;
    private string MasterConnectionString => new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = "master" }.ConnectionString;
    private ITestFactory? factory;
    private bool created;
    protected HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        try
        {
            await using (var master = new SqlConnection(MasterConnectionString))
            {
                await master.OpenAsync();
                await using var command = master.CreateCommand();
                command.CommandText = $"CREATE DATABASE [{DatabaseName}]";
                await command.ExecuteNonQueryAsync();
                created = true;
            }

            var entryPoint = typeof(PersonsEndpoints).Assembly.EntryPoint?.DeclaringType
                ?? throw new InvalidOperationException("WebApi entry point not found.");
            var factoryType = typeof(TestFactory<>).MakeGenericType(entryPoint);
            factory = (ITestFactory)Activator.CreateInstance(factoryType, ConnectionString, (Action<IServiceCollection>)ConfigureTestServices, EnvironmentName)!;
            Client = factory.CreateClient();
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var actual = new SqlConnectionStringBuilder(db.Database.GetConnectionString());
            if (db.Database.ProviderName != "Microsoft.EntityFrameworkCore.SqlServer" ||
                !string.Equals(actual.DataSource, Server, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(actual.InitialCatalog, DatabaseName, StringComparison.Ordinal))
                throw new InvalidOperationException("The test host does not target its isolated LocalDB database.");
            await db.Database.MigrateAsync();
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    protected AsyncServiceScope CreateScope() => factory!.Services.CreateAsyncScope();

    protected static async Task AssertProblemAsync(HttpResponseMessage response, System.Net.HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal((int)status, body.GetProperty("status").GetInt32());
        Assert.Equal("about:blank", body.GetProperty("type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("title").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("traceId").GetString()));
    }

    protected virtual void ConfigureTestServices(IServiceCollection services) { }
    protected virtual string EnvironmentName => "Testing";

    public async Task DisposeAsync()
    {
        try
        {
            try
            {
                Client?.Dispose();
            }
            finally
            {
                if (factory != null)
                    await factory.DisposeAsync();
            }
        }
        finally
        {
            await DropDatabaseAsync();
        }
    }

    private async Task DropDatabaseAsync()
    {
        if (!created) return;

        var name = DatabaseName;
        if (!name.StartsWith(Prefix, StringComparison.Ordinal) ||
            name != $"{Prefix}{id:N}" ||
            !Guid.TryParseExact(name[Prefix.Length..], "N", out var parsed) || parsed != id)
            throw new InvalidOperationException("Refusing to delete an unexpected database.");

        await using var master = new SqlConnection(MasterConnectionString);
        await master.OpenAsync();
        if (!string.Equals(master.Database, "master", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(master.DataSource, Server, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Refusing to delete a database on an unexpected server.");
        await using var command = master.CreateCommand();
        command.CommandText = $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}];";
        await command.ExecuteNonQueryAsync();
        created = false;
    }

    private interface ITestFactory : IAsyncDisposable
    {
        IServiceProvider Services { get; }
        HttpClient CreateClient();
    }

    private sealed class TestFactory<TEntryPoint>(string connectionString, Action<IServiceCollection> configureTestServices, string environmentName) : WebApplicationFactory<TEntryPoint>, ITestFactory where TEntryPoint : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environmentName);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
                services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));
                configureTestServices(services);
            });
        }

        HttpClient ITestFactory.CreateClient() => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
    }
}

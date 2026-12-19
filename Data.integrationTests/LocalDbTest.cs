using Data.Persistence;
using Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Data.integrationTests;

public abstract class LocalDbTest : IAsyncLifetime
{
    private readonly string databaseName = $"IdentityPresence_Test_{Guid.NewGuid():N}";
    private bool created;
    private string ConnectionString => new SqlConnectionStringBuilder
    {
        DataSource = @"(localdb)\MSSQLLocalDB",
        InitialCatalog = databaseName,
        IntegratedSecurity = true,
        TrustServerCertificate = true,
        Pooling = false
    }.ConnectionString;

    protected ApplicationDbContext CreateContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        await using var master = new SqlConnection(new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = "master" }.ConnectionString);
        await master.OpenAsync();
        await using (var command = master.CreateCommand())
        {
            command.CommandText = $"CREATE DATABASE [{databaseName}]";
            await command.ExecuteNonQueryAsync();
            created = true;
        }

        try
        {
            await using var context = CreateContext();
            await context.Database.MigrateAsync();
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (!created) return;
        await using var master = new SqlConnection(new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = "master" }.ConnectionString);
        await master.OpenAsync();
        await using var command = master.CreateCommand();
        command.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}];";
        await command.ExecuteNonQueryAsync();
        created = false;
    }

    protected static PersonEntity Person(string code, string first = "Ana", string last = "Garcia") =>
        new(code, first, last, "ana@example.com", "1234567");

    protected static readonly DateTime Entry = new(2025, 1, 1, 12, 0, 0, DateTimeKind.Utc);
}

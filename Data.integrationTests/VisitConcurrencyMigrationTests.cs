using System.Data;
using Data.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Data.integrationTests;

public class VisitConcurrencyMigrationTests : LocalDbTest
{
    private const string Previous = "20261016104524_AddVisitsTable";
    private const string Current = "20261220014800_EnforceVisitConcurrency";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Migration_WithExistingVisits_PreservesDataOrRejectsDuplicates(bool duplicate)
    {
        var personId = Guid.NewGuid();
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var secondExit = duplicate ? (DateTime?)null : Entry.AddHours(2);
        await using (var setup = CreateContext())
        {
            await setup.GetService<IMigrator>().MigrateAsync(Previous);
            await setup.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO dbo.Persons (Id, Code, FirstName, LastName, Email, PhoneNumber) VALUES ({personId}, {"ABC"}, {"Ana"}, {"Garcia"}, {"ana@example.com"}, {"1234567"})");
            await setup.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO dbo.Visits (Id, PersonId, EntryTime, ExitTime) VALUES ({firstId}, {personId}, {Entry}, {(DateTime?)null})");
            await setup.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO dbo.Visits (Id, PersonId, EntryTime, ExitTime) VALUES ({secondId}, {personId}, {Entry.AddHours(1)}, {secondExit})");
        }
        var before = await ReadLegacyRowsAsync();
        Assert.Equal(2, before.Length);

        await using (var upgrade = CreateContext())
        {
            if (duplicate)
            {
                var error = await Assert.ThrowsAsync<SqlException>(() => upgrade.GetService<IMigrator>().MigrateAsync(Current));
                Assert.Equal(51000, error.Number);
                Assert.Contains("multiple active visits", error.Message);
                Assert.Equal(new[] { "20261002143640_InitialCreate", Previous }, await upgrade.Database.GetAppliedMigrationsAsync());
                Assert.Equal(new[] { Current }, await upgrade.Database.GetPendingMigrationsAsync());
            }
            else
            {
                await upgrade.GetService<IMigrator>().MigrateAsync(Current);
                Assert.Equal(new[] { "20261002143640_InitialCreate", Previous, Current }, await upgrade.Database.GetAppliedMigrationsAsync());
                Assert.Empty(await upgrade.Database.GetPendingMigrationsAsync());
                await upgrade.GetService<IMigrator>().MigrateAsync(Current);
            }
        }

        Assert.Equal(before, await ReadLegacyRowsAsync());
        await using var verify = CreateContext();
        var person = Assert.Single(await verify.Persons.AsNoTracking().ToArrayAsync());
        Assert.Equal(personId, person.Id);
        Assert.Equal("ABC", person.Code);
        Assert.Equal("Ana", person.FirstName);
        Assert.Equal("Garcia", person.LastName);
        Assert.Equal("ana@example.com", person.Email);
        Assert.Equal("1234567", person.PhoneNumber);
        var connection = verify.Database.GetDbConnection();
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CASE WHEN COL_LENGTH('dbo.Visits', 'RowVersion') IS NULL THEN 0 ELSE 1 END, (SELECT COUNT(*) FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Visits') AND name = 'IX_Visits_ActivePerson')";
        await using var result = await command.ExecuteReaderAsync();
        Assert.True(await result.ReadAsync());
        Assert.Equal(duplicate ? 0 : 1, result.GetInt32(0));
        Assert.Equal(duplicate ? 0 : 1, result.GetInt32(1));
    }

    private async Task<VisitRow[]> ReadLegacyRowsAsync()
    {
        await using var context = CreateContext();
        var connection = context.Database.GetDbConnection();
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, PersonId, EntryTime, ExitTime, CreateAt, UpdateAt FROM dbo.Visits ORDER BY Id";
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<VisitRow>();
        while (await reader.ReadAsync())
            rows.Add(new VisitRow(reader.GetGuid(0), reader.GetGuid(1), reader.GetDateTime(2), reader.IsDBNull(3) ? null : reader.GetDateTime(3), reader.GetDateTime(4), reader.GetDateTime(5)));
        return rows.ToArray();
    }

    private sealed record VisitRow(Guid Id, Guid PersonId, DateTime EntryTime, DateTime? ExitTime, DateTime CreateAt, DateTime UpdateAt);
}

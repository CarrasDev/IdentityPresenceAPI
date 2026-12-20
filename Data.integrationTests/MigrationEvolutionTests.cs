using System.Data;
using Data.Persistence;
using Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Data.integrationTests;

public class MigrationEvolutionTests
{
    private const string InitialMigration = "20261002143640_InitialCreate";
    private const string VisitsMigration = "20261016104524_AddVisitsTable";
    private const string ConcurrencyMigration = "20261220014800_EnforceVisitConcurrency";
    private const string DatabasePrefix = "IdentityPresence_MigrationTest_";

    [Fact]
    public async Task Migrations_PreserveExistingPersons_AndCanBeAppliedAgain()
    {
        var executionId = Guid.NewGuid();
        var databaseName = $"{DatabasePrefix}{executionId:N}";
        var connection = new SqlConnectionStringBuilder
        {
            DataSource = @"(localdb)\MSSQLLocalDB",
            InitialCatalog = databaseName,
            IntegratedSecurity = true,
            TrustServerCertificate = true,
            Pooling = false
        };
        var masterConnectionString = new SqlConnectionStringBuilder(connection.ConnectionString)
        {
            InitialCatalog = "master"
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection.ConnectionString).Options;
        var persons = new[]
        {
            new PersonSnapshot(Guid.Parse("9d0343af-62ed-4bd0-88b6-7a8e7c24af01"), "P001", "Ana", "Garcia", "ana@example.com", "1234567", new DateTime(2024, 1, 2, 3, 4, 5), new DateTime(2024, 2, 3, 4, 5, 6)),
            new PersonSnapshot(Guid.Parse("9d0343af-62ed-4bd0-88b6-7a8e7c24af02"), "P002", "Luis", "Perez", "luis@example.com", "7654321", new DateTime(2023, 3, 4, 5, 6, 7), new DateTime(2023, 4, 5, 6, 7, 8))
        };
        var created = false;

        await using var master = new SqlConnection(masterConnectionString);
        await master.OpenAsync();
        try
        {
            await using (var create = master.CreateCommand())
            {
                create.CommandText = $"CREATE DATABASE [{databaseName}]";
                await create.ExecuteNonQueryAsync();
                created = true;
            }

            await using (var initial = new ApplicationDbContext(options))
            {
                await initial.GetService<IMigrator>().MigrateAsync(InitialMigration);
                Assert.Equal(new[] { InitialMigration }, await initial.Database.GetAppliedMigrationsAsync());
                Assert.Equal(new[] { VisitsMigration, ConcurrencyMigration }, await initial.Database.GetPendingMigrationsAsync());
            }

            await using (var sql = new SqlConnection(connection.ConnectionString))
            {
                await sql.OpenAsync();
                await using (var schema = sql.CreateCommand())
                {
                    schema.CommandText = "SELECT CASE WHEN OBJECT_ID(N'dbo.Persons', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Visits', N'U') IS NULL THEN 1 ELSE 0 END";
                    Assert.Equal(1, (int)(await schema.ExecuteScalarAsync())!);
                }

                foreach (var person in persons)
                {
                    await using var insert = sql.CreateCommand();
                    insert.CommandText = "INSERT INTO dbo.Persons (Id, Code, FirstName, LastName, Email, PhoneNumber, CreateAt, UpdateAt) VALUES (@id, @code, @first, @last, @email, @phone, @created, @updated)";
                    insert.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = person.Id;
                    insert.Parameters.Add("@code", SqlDbType.NVarChar, 20).Value = person.Code;
                    insert.Parameters.Add("@first", SqlDbType.NVarChar, 50).Value = person.FirstName;
                    insert.Parameters.Add("@last", SqlDbType.NVarChar, 50).Value = person.LastName;
                    insert.Parameters.Add("@email", SqlDbType.NVarChar, 100).Value = person.Email;
                    insert.Parameters.Add("@phone", SqlDbType.NVarChar, 15).Value = person.PhoneNumber;
                    insert.Parameters.Add("@created", SqlDbType.DateTime2).Value = person.CreateAt;
                    insert.Parameters.Add("@updated", SqlDbType.DateTime2).Value = person.UpdateAt;
                    Assert.Equal(1, await insert.ExecuteNonQueryAsync());
                }
            }

            await using (var upgrade = new ApplicationDbContext(options))
            {
                await upgrade.GetService<IMigrator>().MigrateAsync(VisitsMigration);
                Assert.Equal(new[] { InitialMigration, VisitsMigration }, await upgrade.Database.GetAppliedMigrationsAsync());
                Assert.Equal(new[] { ConcurrencyMigration }, await upgrade.Database.GetPendingMigrationsAsync());
                await upgrade.GetService<IMigrator>().MigrateAsync(ConcurrencyMigration);
                Assert.Equal(new[] { InitialMigration, VisitsMigration, ConcurrencyMigration }, await upgrade.Database.GetAppliedMigrationsAsync());
                Assert.Empty(await upgrade.Database.GetPendingMigrationsAsync());
            }

            await AssertPersonsAsync(options, persons);

            var entry = new DateTime(2025, 1, 2, 10, 0, 0);
            var exit = entry.AddHours(1);
            var visit = new VisitEntity(persons[0].Id, entry);
            visit.RegisterExit(exit);
            await using (var writer = new ApplicationDbContext(options))
            {
                writer.Visits.Add(visit);
                Assert.Equal(1, await writer.SaveChangesAsync());
            }

            var savedVisit = await ReadVisitAsync(options, visit.Id, persons[0], entry, exit);

            await using (var repeat = new ApplicationDbContext(options))
            {
                await repeat.GetService<IMigrator>().MigrateAsync(ConcurrencyMigration);
                Assert.Equal(new[] { InitialMigration, VisitsMigration, ConcurrencyMigration }, await repeat.Database.GetAppliedMigrationsAsync());
                Assert.Empty(await repeat.Database.GetPendingMigrationsAsync());
            }

            await AssertPersonsAsync(options, persons);
            Assert.Equal(savedVisit, await ReadVisitAsync(options, visit.Id, persons[0], entry, exit));
        }
        finally
        {
            if (created)
            {
                var expectedName = $"{DatabasePrefix}{executionId:N}";
                if (!databaseName.StartsWith(DatabasePrefix, StringComparison.Ordinal) ||
                    !string.Equals(databaseName, expectedName, StringComparison.Ordinal) ||
                    !Guid.TryParseExact(databaseName[DatabasePrefix.Length..], "N", out var parsedId) ||
                    parsedId != executionId ||
                    !string.Equals(connection.InitialCatalog, databaseName, StringComparison.Ordinal) ||
                    !string.Equals(master.Database, "master", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Refusing to delete a database that does not match this test execution.");
                }

                await using var drop = master.CreateCommand();
                drop.CommandText = $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}];";
                await drop.ExecuteNonQueryAsync();
            }
        }
    }

    private static async Task AssertPersonsAsync(DbContextOptions<ApplicationDbContext> options, PersonSnapshot[] expected)
    {
        await using var context = new ApplicationDbContext(options);
        var actual = await context.Persons.OrderBy(person => person.Code)
            .Select(person => new PersonSnapshot(person.Id, person.Code, person.FirstName, person.LastName,
                person.Email, person.PhoneNumber, EF.Property<DateTime>(person, "CreateAt"),
                EF.Property<DateTime>(person, "UpdateAt")))
            .ToArrayAsync();
        Assert.Equal(expected, actual);
    }

    private static async Task<VisitSnapshot> ReadVisitAsync(DbContextOptions<ApplicationDbContext> options,
        Guid visitId, PersonSnapshot person, DateTime entry, DateTime exit)
    {
        await using var context = new ApplicationDbContext(options);
        var visit = Assert.Single(await context.Visits.Include(value => value.Person).ToListAsync());
        Assert.Equal(visitId, visit.Id);
        Assert.Equal(person.Id, visit.PersonId);
        Assert.Equal(entry, visit.EntryTime);
        Assert.Equal(exit, visit.ExitTime);
        Assert.NotNull(visit.Person);
        Assert.Equal(person.Id, visit.Person.Id);
        Assert.Equal(person.Code, visit.Person.Code);
        return new VisitSnapshot(visit.Id, visit.PersonId, visit.EntryTime, visit.ExitTime,
            context.Entry(visit).Property<DateTime>("CreateAt").CurrentValue,
            context.Entry(visit).Property<DateTime>("UpdateAt").CurrentValue);
    }

    private sealed record PersonSnapshot(Guid Id, string Code, string FirstName, string LastName,
        string Email, string PhoneNumber, DateTime CreateAt, DateTime UpdateAt);

    private sealed record VisitSnapshot(Guid Id, Guid PersonId, DateTime EntryTime, DateTime? ExitTime,
        DateTime CreateAt, DateTime UpdateAt);
}

using Data.Repositories;
using Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Data.integrationTests;

public class DatabaseTests : LocalDbTest
{
    [Fact]
    public async Task Migrations_AreAppliedAndSchemaSupportsBothEntities()
    {
        await using var context = CreateContext();
        Assert.Equal(new[] { "20261002143640_InitialCreate", "20261016104524_AddVisitsTable", "20261220014800_EnforceVisitConcurrency" }, await context.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        var person = Person("ABC");
        var visit = new VisitEntity(person.Id, Entry);
        context.Persons.Add(person);
        context.Visits.Add(visit);
        await context.SaveChangesAsync();
        await using var reader = CreateContext();
        Assert.Equal(person.Id, (await new PersonRepository(reader).GetByIdAsync(person.Id))!.Id);
        Assert.Equal(person.Id, (await new VisitRepository(reader).GetByIdAsync(visit.Id))!.Person!.Id);
    }

    [Fact]
    public async Task Timestamps_DefaultOnInsert_AndUpdateOnModification()
    {
        var person = Person("ABC");
        var visit = new VisitEntity(person.Id, Entry);
        DateTime sqlBeforeInsert;
        DateTime sqlAfterInsert;
        await using (var setup = CreateContext())
        {
            setup.Persons.Add(person);
            setup.Visits.Add(visit);
            sqlBeforeInsert = await GetSqlServerUtcNowAsync(setup);
            await setup.SaveChangesAsync();
            sqlAfterInsert = await GetSqlServerUtcNowAsync(setup);
        }

        DateTime personCreated;
        DateTime personUpdated;
        DateTime visitCreated;
        DateTime visitUpdated;
        await using (var reader = CreateContext())
        {
            var savedPerson = await reader.Persons.SingleAsync(x => x.Id == person.Id);
            var savedVisit = await reader.Visits.SingleAsync(x => x.Id == visit.Id);
            personCreated = reader.Entry(savedPerson).Property<DateTime>("CreateAt").CurrentValue;
            personUpdated = reader.Entry(savedPerson).Property<DateTime>("UpdateAt").CurrentValue;
            visitCreated = reader.Entry(savedVisit).Property<DateTime>("CreateAt").CurrentValue;
            visitUpdated = reader.Entry(savedVisit).Property<DateTime>("UpdateAt").CurrentValue;

            AssertSqlServerTimestampInRange(personCreated, sqlBeforeInsert, sqlAfterInsert);
            AssertSqlServerTimestampInRange(personUpdated, sqlBeforeInsert, sqlAfterInsert);
            AssertSqlServerTimestampInRange(visitCreated, sqlBeforeInsert, sqlAfterInsert);
            AssertSqlServerTimestampInRange(visitUpdated, sqlBeforeInsert, sqlAfterInsert);
        }

        var old = new DateTime(2001, 1, 1);
        await using (var reset = CreateContext())
        {
            await reset.Database.ExecuteSqlInterpolatedAsync($"UPDATE Persons SET UpdateAt = {old} WHERE Id = {person.Id}");
            await reset.Database.ExecuteSqlInterpolatedAsync($"UPDATE Visits SET UpdateAt = {old} WHERE Id = {visit.Id}");
        }

        DateTime appBeforeUpdate;
        DateTime appAfterUpdate;
        await using (var writer = CreateContext())
        {
            var p = await writer.Persons.SingleAsync(x => x.Id == person.Id);
            var v = await writer.Visits.SingleAsync(x => x.Id == visit.Id);
            p.UpdatePersonalInfo("Luis", "Perez", "luis@example.com", "7654321");
            v.RegisterExit(Entry.AddHours(1));
            appBeforeUpdate = DateTime.UtcNow;
            await writer.SaveChangesAsync();
            appAfterUpdate = DateTime.UtcNow;
        }

        await using (var verification = CreateContext())
        {
            var savedPerson = await verification.Persons.SingleAsync(x => x.Id == person.Id);
            var savedVisit = await verification.Visits.SingleAsync(x => x.Id == visit.Id);
            var personCreatedAfterUpdate = verification.Entry(savedPerson).Property<DateTime>("CreateAt").CurrentValue;
            var personUpdatedAfterUpdate = verification.Entry(savedPerson).Property<DateTime>("UpdateAt").CurrentValue;
            var visitCreatedAfterUpdate = verification.Entry(savedVisit).Property<DateTime>("CreateAt").CurrentValue;
            var visitUpdatedAfterUpdate = verification.Entry(savedVisit).Property<DateTime>("UpdateAt").CurrentValue;

            Assert.Equal(personCreated, personCreatedAfterUpdate);
            Assert.Equal(visitCreated, visitCreatedAfterUpdate);
            Assert.Equal("Luis", savedPerson.FirstName);
            Assert.Equal(Entry.AddHours(1), savedVisit.ExitTime);
            AssertApplicationTimestampInRange(personUpdatedAfterUpdate, appBeforeUpdate, appAfterUpdate);
            AssertApplicationTimestampInRange(visitUpdatedAfterUpdate, appBeforeUpdate, appAfterUpdate);
            Assert.NotEqual(old, personUpdatedAfterUpdate);
            Assert.NotEqual(old, visitUpdatedAfterUpdate);
        }
    }

    private static async Task<DateTime> GetSqlServerUtcNowAsync(Data.Persistence.ApplicationDbContext context)
    {
        var connection = context.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
            await context.Database.OpenConnectionAsync();

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT SYSUTCDATETIME()";
            return (DateTime)(await command.ExecuteScalarAsync())!;
        }
        finally
        {
            if (openedHere)
                await context.Database.CloseConnectionAsync();
        }
    }

    private static void AssertSqlServerTimestampInRange(DateTime actual, DateTime before, DateTime after)
    {
        var precisionTolerance = TimeSpan.FromMilliseconds(5);
        Assert.InRange(actual.Ticks, (before - precisionTolerance).Ticks, (after + precisionTolerance).Ticks);
    }

    private static void AssertApplicationTimestampInRange(DateTime actual, DateTime before, DateTime after)
    {
        var schedulingTolerance = TimeSpan.FromMilliseconds(100);
        Assert.InRange(actual.Ticks, (before - schedulingTolerance).Ticks, (after + schedulingTolerance).Ticks);
    }
}

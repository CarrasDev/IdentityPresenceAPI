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
        Assert.Equal(new[] { "20261002143640_InitialCreate", "20261016104524_AddVisitsTable" }, await context.Database.GetAppliedMigrationsAsync());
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
        await using (var setup = CreateContext())
        {
            setup.Persons.Add(person);
            setup.Visits.Add(visit);
            await setup.SaveChangesAsync();
        }
        DateTime personCreated;
        DateTime visitCreated;
        var old = new DateTime(2001, 1, 1);
        await using (var reader = CreateContext())
        {
            var p = await reader.Persons.SingleAsync(x => x.Id == person.Id);
            var v = await reader.Visits.SingleAsync(x => x.Id == visit.Id);
            personCreated = reader.Entry(p).Property<DateTime>("CreateAt").CurrentValue;
            visitCreated = reader.Entry(v).Property<DateTime>("CreateAt").CurrentValue;
            Assert.True(personCreated > old);
            Assert.True(visitCreated > old);
            Assert.True(reader.Entry(p).Property<DateTime>("UpdateAt").CurrentValue > old);
            Assert.True(reader.Entry(v).Property<DateTime>("UpdateAt").CurrentValue > old);
            await reader.Database.ExecuteSqlInterpolatedAsync($"UPDATE Persons SET UpdateAt = {old} WHERE Id = {person.Id}");
            await reader.Database.ExecuteSqlInterpolatedAsync($"UPDATE Visits SET UpdateAt = {old} WHERE Id = {visit.Id}");
        }
        DateTime before;
        DateTime after;
        await using (var writer = CreateContext())
        {
            var p = await writer.Persons.SingleAsync(x => x.Id == person.Id);
            var v = await writer.Visits.SingleAsync(x => x.Id == visit.Id);
            p.UpdatePersonalInfo("Luis", "Perez", "luis@example.com", "7654321");
            v.RegisterExit(Entry.AddHours(1));
            before = DateTime.UtcNow;
            await writer.SaveChangesAsync();
            after = DateTime.UtcNow;
        }
        await using var verification = CreateContext();
        var savedPerson = await verification.Persons.SingleAsync(x => x.Id == person.Id);
        var savedVisit = await verification.Visits.SingleAsync(x => x.Id == visit.Id);
        Assert.Equal(personCreated, verification.Entry(savedPerson).Property<DateTime>("CreateAt").CurrentValue);
        Assert.Equal(visitCreated, verification.Entry(savedVisit).Property<DateTime>("CreateAt").CurrentValue);
        Assert.InRange(verification.Entry(savedPerson).Property<DateTime>("UpdateAt").CurrentValue, before, after);
        Assert.InRange(verification.Entry(savedVisit).Property<DateTime>("UpdateAt").CurrentValue, before, after);
    }
}

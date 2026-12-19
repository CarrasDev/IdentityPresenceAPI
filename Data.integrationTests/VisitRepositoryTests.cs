using Data.Repositories;
using Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Data.integrationTests;

public class VisitRepositoryTests : LocalDbTest
{
    [Fact]
    public async Task AddUpdateAndDelete_PersistOnlyAfterSave_AndIncludePerson()
    {
        var person = Person("ABC");
        var visit = new VisitEntity(person.Id, Entry);
        var other = new VisitEntity(person.Id, Entry.AddHours(2));
        await using var writer = CreateContext();
        writer.Persons.Add(person);
        await writer.SaveChangesAsync();
        var repository = new VisitRepository(writer);
        await repository.AddAsync(visit);
        await repository.AddAsync(other);
        await using (var beforeSave = CreateContext())
            Assert.Empty(await new VisitRepository(beforeSave).GetAllAsync());
        Assert.Equal(2, await repository.SaveChangesAsync());

        await using (var reader = CreateContext())
        {
            var loaded = await new VisitRepository(reader).GetByIdAsync(visit.Id);
            Assert.NotNull(loaded);
            Assert.Equal(person.Id, loaded.PersonId);
            Assert.NotNull(loaded.Person);
            Assert.Equal("ABC", loaded.Person.Code);
            Assert.Equal(Entry, loaded.EntryTime);
            Assert.Null(loaded.ExitTime);
        }
        visit.RegisterExit(Entry.AddHours(1));
        await repository.UpdateAsync(visit);
        await using (var beforeSave = CreateContext())
            Assert.Null((await new VisitRepository(beforeSave).GetByIdAsync(visit.Id))!.ExitTime);
        Assert.Equal(1, await repository.SaveChangesAsync());
        await using (var reader = CreateContext())
        {
            var loaded = await new VisitRepository(reader).GetByIdAsync(visit.Id);
            Assert.Equal(Entry.AddHours(1), loaded!.ExitTime);
            Assert.Equal(TimeSpan.FromHours(1), loaded.Duration);
        }
        await repository.DeleteAsync(visit);
        await using (var beforeSave = CreateContext())
            Assert.NotNull(await new VisitRepository(beforeSave).GetByIdAsync(visit.Id));
        Assert.Equal(1, await repository.SaveChangesAsync());
        await using var final = CreateContext();
        var result = new VisitRepository(final);
        Assert.Null(await result.GetByIdAsync(visit.Id));
        Assert.Equal(other.Id, Assert.Single(await result.GetAllAsync()).Id);
    }

    [Fact]
    public async Task Queries_FilterAndOrderVisits_AndLoadRelatedPersons()
    {
        var firstPerson = Person("FIRST");
        var secondPerson = Person("SECOND");
        var closed = new VisitEntity(firstPerson.Id, Entry);
        closed.RegisterExit(Entry.AddMinutes(30));
        var firstActive = new VisitEntity(firstPerson.Id, Entry.AddHours(1));
        var secondActive = new VisitEntity(secondPerson.Id, Entry.AddHours(2));
        await using (var setup = CreateContext())
        {
            setup.Persons.AddRange(firstPerson, secondPerson);
            setup.Visits.AddRange(secondActive, closed, firstActive);
            await setup.SaveChangesAsync();
        }
        await using var context = CreateContext();
        var repository = new VisitRepository(context);
        Assert.Equal(new[] { secondActive.Id, firstActive.Id, closed.Id }, (await repository.GetAllAsync()).Select(v => v.Id));
        var active = (await repository.GetActiveVisitsAsync()).ToArray();
        Assert.Equal(new[] { firstActive.Id, secondActive.Id }, active.Select(v => v.Id));
        Assert.All(active, v => Assert.NotNull(v.Person));
        var history = (await repository.GetVisitsByPersonIdAsync(firstPerson.Id)).ToArray();
        Assert.Equal(new[] { firstActive.Id, closed.Id }, history.Select(v => v.Id));
        Assert.All(history, v => Assert.Equal(firstPerson.Id, v.Person!.Id));
        Assert.Empty(await repository.GetVisitsByPersonIdAsync(Guid.NewGuid()));
        Assert.True(await repository.HasActiveVisitAsync(firstPerson.Id));
        Assert.True(await repository.HasActiveVisitAsync(secondPerson.Id));
        Assert.False(await repository.HasActiveVisitAsync(Guid.NewGuid()));
        var byCode = await repository.GetActiveVisitByPersonCodeAsync("first");
        Assert.NotNull(byCode);
        Assert.Equal(firstActive.Id, byCode.Id);
        Assert.Equal(firstPerson.Id, byCode.Person!.Id);
        Assert.Null(await repository.GetActiveVisitByPersonCodeAsync("unknown"));

        firstActive.RegisterExit(Entry.AddHours(3));
        await using (var close = CreateContext())
        {
            await new VisitRepository(close).UpdateAsync(firstActive);
            await close.SaveChangesAsync();
        }
        await using var fresh = CreateContext();
        var after = new VisitRepository(fresh);
        Assert.False(await after.HasActiveVisitAsync(firstPerson.Id));
        Assert.Null(await after.GetActiveVisitByPersonCodeAsync("FIRST"));
        Assert.True(await after.HasActiveVisitAsync(secondPerson.Id));
    }

    [Fact]
    public async Task InvalidPersonForeignKey_IsRejectedWithoutPersistingVisit()
    {
        var visit = new VisitEntity(Guid.NewGuid(), Entry);
        await using (var writer = CreateContext())
        {
            var repository = new VisitRepository(writer);
            await repository.AddAsync(visit);
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => repository.SaveChangesAsync());
            Assert.Equal(547, Assert.IsType<SqlException>(error.InnerException).Number);
        }
        await using var reader = CreateContext();
        Assert.Empty(await new VisitRepository(reader).GetAllAsync());
    }

    [Fact]
    public async Task DeletePersonWithVisit_IsRestrictedAndBothRowsRemain()
    {
        var person = Person("ABC");
        var visit = new VisitEntity(person.Id, Entry);
        await using (var setup = CreateContext())
        {
            setup.Persons.Add(person);
            setup.Visits.Add(visit);
            await setup.SaveChangesAsync();
        }
        await using (var writer = CreateContext())
        {
            var repository = new PersonRepository(writer);
            var loaded = await repository.GetByIdAsync(person.Id);
            await repository.DeleteAsync(loaded!);
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => repository.SaveChangesAsync());
            Assert.Equal(547, Assert.IsType<SqlException>(error.InnerException).Number);
        }
        await using var reader = CreateContext();
        Assert.NotNull(await new PersonRepository(reader).GetByIdAsync(person.Id));
        Assert.NotNull(await new VisitRepository(reader).GetByIdAsync(visit.Id));
    }
}

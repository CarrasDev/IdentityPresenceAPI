using Data.Repositories;
using Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Data.integrationTests;

public class VisitRepositoryTests : LocalDbTest
{
    [Fact]
    public void Constructor_RejectsNullContext()
    {
        var error = Assert.Throws<ArgumentNullException>(() => new VisitRepository(null!));
        Assert.Equal("context", error.ParamName);
    }

    [Fact]
    public async Task AddAsync_RejectsNullEntity()
    {
        await using var context = CreateContext();
        var repository = new VisitRepository(context);
        var error = await Assert.ThrowsAsync<ArgumentNullException>(() => repository.AddAsync(null!));
        Assert.Equal("entity", error.ParamName);
    }

    [Fact]
    public async Task UpdateAsync_RejectsNullEntity()
    {
        await using var context = CreateContext();
        var repository = new VisitRepository(context);
        var error = await Assert.ThrowsAsync<ArgumentNullException>(async () => await repository.UpdateAsync(null!));
        Assert.Equal("entity", error.ParamName);
    }

    [Fact]
    public async Task DeleteAsync_RejectsNullEntity()
    {
        await using var context = CreateContext();
        var repository = new VisitRepository(context);
        var error = await Assert.ThrowsAsync<ArgumentNullException>(async () => await repository.DeleteAsync(null!));
        Assert.Equal("entity", error.ParamName);
    }

    [Fact]
    public async Task AddUpdateAndDelete_PersistOnlyAfterSave_AndIncludePerson()
    {
        var person = Person("ABC");
        var visit = new VisitEntity(person.Id, Entry);
        var other = new VisitEntity(person.Id, Entry.AddHours(2));
        other.RegisterExit(Entry.AddHours(3));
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
    public async Task Queries_FilterAndOrderVisits_AndLoadPersonInFreshContexts()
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

        await using (var context = CreateContext())
        {
            var result = await new VisitRepository(context).GetByIdAsync(firstActive.Id);
            Assert.NotNull(result);
            Assert.Equal(firstActive.Id, result.Id);
            Assert.Equal(firstPerson.Id, result.PersonId);
            Assert.NotNull(result.Person);
            Assert.Equal(firstPerson.Id, result.Person.Id);
            Assert.Equal("FIRST", result.Person.Code);
        }

        await using (var context = CreateContext())
        {
            var all = (await new VisitRepository(context).GetAllAsync()).ToArray();
            Assert.Equal(new[] { secondActive.Id, firstActive.Id, closed.Id }, all.Select(v => v.Id));
            Assert.Equal(secondPerson.Id, all[0].PersonId);
            var secondLoadedPerson = Assert.IsType<PersonEntity>(all[0].Person);
            Assert.Equal(secondPerson.Id, secondLoadedPerson.Id);
            Assert.Equal("SECOND", secondLoadedPerson.Code);
            Assert.Equal(firstPerson.Id, all[1].PersonId);
            var firstLoadedPerson = Assert.IsType<PersonEntity>(all[1].Person);
            Assert.Equal(firstPerson.Id, firstLoadedPerson.Id);
            Assert.Equal("FIRST", firstLoadedPerson.Code);
            Assert.Equal(firstPerson.Id, all[2].PersonId);
            var closedLoadedPerson = Assert.IsType<PersonEntity>(all[2].Person);
            Assert.Equal(firstPerson.Id, closedLoadedPerson.Id);
            Assert.Equal("FIRST", closedLoadedPerson.Code);
        }

        await using (var context = CreateContext())
        {
            var result = await new VisitRepository(context).GetActiveVisitByPersonCodeAsync("first");
            Assert.NotNull(result);
            Assert.Equal(firstActive.Id, result.Id);
            Assert.NotNull(result.Person);
            Assert.Equal(firstPerson.Id, result.Person.Id);
            Assert.Equal("FIRST", result.Person.Code);
            Assert.Null(await new VisitRepository(context).GetActiveVisitByPersonCodeAsync("unknown"));
        }

        await using (var context = CreateContext())
        {
            var active = (await new VisitRepository(context).GetActiveVisitsAsync()).ToArray();
            Assert.Equal(new[] { firstActive.Id, secondActive.Id }, active.Select(v => v.Id));
            Assert.Equal(firstPerson.Id, active[0].PersonId);
            var firstLoadedPerson = Assert.IsType<PersonEntity>(active[0].Person);
            Assert.Equal(firstPerson.Id, firstLoadedPerson.Id);
            Assert.Equal("FIRST", firstLoadedPerson.Code);
            Assert.Equal(secondPerson.Id, active[1].PersonId);
            var secondLoadedPerson = Assert.IsType<PersonEntity>(active[1].Person);
            Assert.Equal(secondPerson.Id, secondLoadedPerson.Id);
            Assert.Equal("SECOND", secondLoadedPerson.Code);
        }

        await using (var context = CreateContext())
        {
            var history = (await new VisitRepository(context).GetVisitsByPersonIdAsync(firstPerson.Id)).ToArray();
            Assert.Equal(new[] { firstActive.Id, closed.Id }, history.Select(v => v.Id));
            Assert.All(history, visit =>
            {
                Assert.Equal(firstPerson.Id, visit.PersonId);
                Assert.NotNull(visit.Person);
                Assert.Equal(firstPerson.Id, visit.Person.Id);
                Assert.Equal("FIRST", visit.Person.Code);
            });
            Assert.Empty(await new VisitRepository(context).GetVisitsByPersonIdAsync(Guid.NewGuid()));
        }

        await using (var context = CreateContext())
        {
            var repository = new VisitRepository(context);
            Assert.True(await repository.HasActiveVisitAsync(firstPerson.Id));
            Assert.True(await repository.HasActiveVisitAsync(secondPerson.Id));
            Assert.False(await repository.HasActiveVisitAsync(Guid.NewGuid()));
        }

        firstActive.RegisterExit(Entry.AddHours(3));
        await using (var close = CreateContext())
        {
            await new VisitRepository(close).UpdateAsync(firstActive);
            await close.SaveChangesAsync();
        }
        await using (var context = CreateContext())
        {
            var repository = new VisitRepository(context);
            Assert.False(await repository.HasActiveVisitAsync(firstPerson.Id));
            Assert.Null(await repository.GetActiveVisitByPersonCodeAsync("FIRST"));
            Assert.True(await repository.HasActiveVisitAsync(secondPerson.Id));
        }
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

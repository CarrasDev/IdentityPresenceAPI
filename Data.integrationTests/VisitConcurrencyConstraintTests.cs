using Data.Repositories;
using Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Data.integrationTests;

public class VisitConcurrencyConstraintTests : LocalDbTest
{
    [Fact]
    public async Task ActiveVisitIndex_RejectsSecondActive_AllowsHistoryAndOtherPersons()
    {
        var first = Person("FIRST");
        var second = Person("SECOND");
        var active = new VisitEntity(first.Id, Entry);
        var otherActive = new VisitEntity(second.Id, Entry);
        var history = new VisitEntity(first.Id, Entry.AddHours(-2));
        history.RegisterExit(Entry.AddHours(-1));
        await using (var setup = CreateContext())
        {
            setup.Persons.AddRange(first, second);
            setup.Visits.AddRange(active, otherActive, history);
            await setup.SaveChangesAsync();
        }

        var duplicate = new VisitEntity(first.Id, Entry.AddMinutes(1));
        await using (var writer = CreateContext())
        {
            var repository = new VisitRepository(writer);
            await repository.AddAsync(duplicate);
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => repository.SaveChangesAsync());
            Assert.Equal(2601, Assert.IsType<SqlException>(error.InnerException).Number);
        }

        await using (var close = CreateContext())
        {
            var repository = new VisitRepository(close);
            var saved = await repository.GetByIdAsync(active.Id);
            Assert.NotNull(saved);
            saved.RegisterExit(Entry.AddHours(1));
            await repository.UpdateAsync(saved);
            await repository.SaveChangesAsync();
        }
        await using (var writer = CreateContext())
        {
            var repository = new VisitRepository(writer);
            await repository.AddAsync(duplicate);
            await repository.SaveChangesAsync();
        }
        await using var verify = CreateContext();
        var rows = await verify.Visits.AsNoTracking().ToArrayAsync();
        Assert.Equal(4, rows.Length);
        Assert.Equal(duplicate.Id, Assert.Single(rows.Where(v => v.PersonId == first.Id && v.ExitTime == null)).Id);
        Assert.Equal(Entry.AddHours(1), Assert.Single(rows, v => v.Id == active.Id).ExitTime);
        Assert.Equal(Entry.AddHours(-1), Assert.Single(rows, v => v.Id == history.Id).ExitTime);
        Assert.Null(Assert.Single(rows, v => v.Id == otherActive.Id).ExitTime);
    }
}

using Domain;
using Xunit;

namespace Domain.Tests;

public class VisitEntityTests
{
    private static readonly DateTime Entry = new(2026, 1, 15, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Constructor_CreatesActiveVisitWithExplicitEntry()
    {
        var personId = Guid.NewGuid();

        var visit = new VisitEntity(personId, Entry);

        Assert.NotEqual(Guid.Empty, visit.Id);
        Assert.Equal(personId, visit.PersonId);
        Assert.Equal(Entry, visit.EntryTime);
        Assert.Null(visit.ExitTime);
        Assert.Null(visit.Duration);
        Assert.Null(visit.Person);
        Assert.True(visit.isActive);
    }

    [Fact]
    public void Constructor_RejectsEmptyPersonId()
    {
        var exception = Assert.Throws<ArgumentException>(() => new VisitEntity(Guid.Empty, Entry));

        Assert.Equal("personId", exception.ParamName);
    }

    [Fact]
    public void Constructor_UsesUtcWhenEntryIsOmitted()
    {
        var personId = Guid.NewGuid();
        var before = DateTime.UtcNow;
        var visit = new VisitEntity(personId);
        var after = DateTime.UtcNow;

        Assert.Equal(DateTimeKind.Utc, visit.EntryTime.Kind);
        Assert.InRange(visit.EntryTime, before, after);
        Assert.True(visit.isActive);
    }

    [Fact]
    public void RegisterExit_ClosesVisitAndCalculatesDuration()
    {
        var visit = new VisitEntity(Guid.NewGuid(), Entry);
        var exit = Entry.AddMinutes(90);
        var originalId = visit.Id;
        var originalPersonId = visit.PersonId;

        visit.RegisterExit(exit);

        Assert.Equal(originalId, visit.Id);
        Assert.Equal(originalPersonId, visit.PersonId);
        Assert.Equal(Entry, visit.EntryTime);
        Assert.Equal(exit, visit.ExitTime);
        Assert.Equal(TimeSpan.FromMinutes(90), visit.Duration);
        Assert.False(visit.isActive);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void RegisterExit_RejectsExitAtOrBeforeEntryWithoutChangingState(int tickOffset)
    {
        var visit = new VisitEntity(Guid.NewGuid(), Entry);

        var exception = Assert.Throws<ArgumentException>(() => visit.RegisterExit(Entry.AddTicks(tickOffset)));

        Assert.Equal("exitTime", exception.ParamName);
        Assert.Equal(Entry, visit.EntryTime);
        Assert.Null(visit.ExitTime);
        Assert.Null(visit.Duration);
        Assert.True(visit.isActive);
    }

    [Fact]
    public void RegisterExit_AcceptsOneTickAfterEntry()
    {
        var visit = new VisitEntity(Guid.NewGuid(), Entry);

        visit.RegisterExit(Entry.AddTicks(1));

        Assert.Equal(Entry.AddTicks(1), visit.ExitTime);
        Assert.Equal(TimeSpan.FromTicks(1), visit.Duration);
        Assert.False(visit.isActive);
    }

    [Fact]
    public void RegisterExit_RejectsSecondExitWithoutChangingOriginalExit()
    {
        var visit = new VisitEntity(Guid.NewGuid(), Entry);
        var firstExit = Entry.AddHours(1);
        visit.RegisterExit(firstExit);

        Assert.Throws<InvalidOperationException>(() => visit.RegisterExit(Entry.AddHours(2)));

        Assert.Equal(firstExit, visit.ExitTime);
        Assert.Equal(TimeSpan.FromHours(1), visit.Duration);
        Assert.False(visit.isActive);
    }

    [Fact]
    public void RegisterExit_UsesUtcWhenExitIsOmitted()
    {
        var visit = new VisitEntity(Guid.NewGuid(), DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc));

        var before = DateTime.UtcNow;
        visit.RegisterExit();
        var after = DateTime.UtcNow;

        Assert.NotNull(visit.ExitTime);
        Assert.Equal(DateTimeKind.Utc, visit.ExitTime.Value.Kind);
        Assert.InRange(visit.ExitTime.Value, before, after);
        Assert.Equal(visit.ExitTime.Value - visit.EntryTime, visit.Duration);
        Assert.False(visit.isActive);
    }
}

using Application.DTOs.Visits;
using Application.Exceptions;
using Application.UseCases.Visits;
using Domain;
using Xunit;

namespace Application.Tests;

public class VisitUseCaseTests
{
    [Fact]
    public async Task GetVisitById_ReturnsRepositoryResult_AndDoesNotWrite()
    {
        var visit = Fixtures.Visit();
        var repository = new TestRepository<VisitEntity> { Find = id => id == visit.Id ? visit : null };
        var useCase = new GetVisitByIdUseCase(repository);
        var missing = Guid.NewGuid();

        Assert.Same(visit, await useCase.ExecuteAsync(visit.Id));
        Assert.Null(await useCase.ExecuteAsync(missing));
        Assert.Equal(new[] { visit.Id, missing }, repository.RequestedIds);
        Assert.Equal(new[] { "GetById", "GetById" }, repository.Calls);
    }

    [Fact]
    public async Task GetVisitById_PropagatesRepositoryFailure()
    {
        var repository = new TestRepository<VisitEntity> { FailOn = "GetById" };
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new GetVisitByIdUseCase(repository).ExecuteAsync(Guid.NewGuid()));
        Assert.Same(repository.Failure, error);
    }

    private static TestRepository<VisitEntity> ReturningAddedVisit() 
    {
        var repo = new TestRepository<VisitEntity>();
        repo.Find = id => repo.Added.SingleOrDefault(visit => visit.Id == id);
        return repo;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RegisterEntry_ByIdOrCode_AddsSavesAndReturnsVisit(bool byCode)
    {
        var person = Fixtures.Person();
        var repo = ReturningAddedVisit();
        var visits = new TestVisitRepository();
        var people = new TestCodeRepository { Person = person };
        var persons = new TestRepository<PersonEntity> { Find = id => id == person.Id ? person : null };
        var dto = new RegisterEntryDto { PersonId = byCode ? null : person.Id, Code = byCode ? "abc" : null, EntryTime = Fixtures.Entry };

        var result = await new RegisterEntryUseCase(repo, visits, people, persons).ExecuteAsync(dto);

        Assert.Equal(person.Id, result.Visit.PersonId);
        Assert.Equal(Fixtures.Entry, result.Visit.EntryTime);
        Assert.True(result.Visit.isActive);
        Assert.Same(result.Visit, Assert.Single(repo.Added));
        Assert.Same(person, result.Person);
        Assert.Equal(person.Id, result.Person.Id);
        Assert.Equal(new[] { person.Id }, visits.CheckedPersonIds);
        Assert.Equal(byCode ? new[] { "abc" } : Array.Empty<string>(), people.LookedUpCodes);
        Assert.Equal(byCode ? Array.Empty<Guid>() : new[] { person.Id }, persons.RequestedIds);
        Assert.Equal(new[] { "Add", "Save" }, repo.Calls);
        Assert.Empty(repo.RequestedIds);
        Assert.Empty(repo.Updated);
        Assert.Empty(repo.Deleted);
    }

    [Fact]
    public async Task RegisterEntry_IdTakesPriorityOverCode()
    {
        var person = Fixtures.Person();
        var id = person.Id;
        var repo = ReturningAddedVisit();
        var visits = new TestVisitRepository();
        var people = new TestCodeRepository();
        var persons = new TestRepository<PersonEntity> { Find = _ => person };
        var result = await new RegisterEntryUseCase(repo, visits, people, persons).ExecuteAsync(new RegisterEntryDto { PersonId = id, Code = "ignored", EntryTime = Fixtures.Entry });
        Assert.Equal(id, result.Visit.PersonId);
        Assert.Same(person, result.Person);
        Assert.Empty(people.LookedUpCodes);
        Assert.Equal(new[] { id }, visits.CheckedPersonIds);
    }

    [Fact]
    public async Task RegisterEntry_WithoutEntryTime_UsesUtc()
    {
        var repo = ReturningAddedVisit();
        var person = Fixtures.Person();
        var persons = new TestRepository<PersonEntity> { Find = _ => person };
        var result = await new RegisterEntryUseCase(repo, new TestVisitRepository(), new TestCodeRepository(), persons).ExecuteAsync(new RegisterEntryDto { PersonId = person.Id });
        Assert.Equal(DateTimeKind.Utc, result.Visit.EntryTime.Kind);
        Assert.NotEqual(default, result.Visit.EntryTime);
        Assert.Same(result.Visit, Assert.Single(repo.Added));
    }

    [Fact]
    public async Task RegisterEntry_UnknownCode_DoesNotWrite()
    {
        var repo = new TestRepository<VisitEntity>();
        var visits = new TestVisitRepository();
        var people = new TestCodeRepository();
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => new RegisterEntryUseCase(repo, visits, people, new TestRepository<PersonEntity>()).ExecuteAsync(new RegisterEntryDto { Code = "missing" }));
        Assert.Equal(new[] { "missing" }, people.LookedUpCodes);
        Assert.Empty(visits.CheckedPersonIds);
        Assert.Empty(repo.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RegisterEntry_MissingIdentifiers_DoesNotWrite(string? code)
    {
        var repo = new TestRepository<VisitEntity>();
        var visits = new TestVisitRepository();
        var people = new TestCodeRepository();
        await Assert.ThrowsAsync<RequestValidationException>(() => new RegisterEntryUseCase(repo, visits, people, new TestRepository<PersonEntity>()).ExecuteAsync(new RegisterEntryDto { Code = code }));
        Assert.Empty(people.LookedUpCodes);
        Assert.Empty(visits.CheckedPersonIds);
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task RegisterEntry_ActiveVisit_DoesNotWrite()
    {
        var person = Fixtures.Person();
        var id = person.Id;
        var repo = new TestRepository<VisitEntity>();
        var visits = new TestVisitRepository { HasActiveVisit = true };
        var persons = new TestRepository<PersonEntity> { Find = _ => person };
        await Assert.ThrowsAsync<ConflictException>(() => new RegisterEntryUseCase(repo, visits, new TestCodeRepository(), persons).ExecuteAsync(new RegisterEntryDto { PersonId = id }));
        Assert.Equal(new[] { id }, visits.CheckedPersonIds);
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task RegisterEntry_ActiveVisitFoundByCode_DoesNotWrite()
    {
        var person = Fixtures.Person();
        var repo = new TestRepository<VisitEntity>();
        var visits = new TestVisitRepository { HasActiveVisit = true };
        var people = new TestCodeRepository { Person = person };
        await Assert.ThrowsAsync<ConflictException>(() => new RegisterEntryUseCase(repo, visits, people, new TestRepository<PersonEntity>()).ExecuteAsync(new RegisterEntryDto { Code = "abc" }));
        Assert.Equal(new[] { "abc" }, people.LookedUpCodes);
        Assert.Equal(new[] { person.Id }, visits.CheckedPersonIds);
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task RegisterEntry_EmptyPersonId_DoesNotWrite()
    {
        var repo = new TestRepository<VisitEntity>();
        var visits = new TestVisitRepository();
        var persons = new TestRepository<PersonEntity>();
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => new RegisterEntryUseCase(repo, visits, new TestCodeRepository(), persons).ExecuteAsync(new RegisterEntryDto { PersonId = Guid.Empty }));
        Assert.Equal("personId", error.ParamName);
        Assert.Empty(persons.Calls);
        Assert.Empty(visits.CheckedPersonIds);
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task RegisterEntry_MissingPersonById_DoesNotWrite()
    {
        var repo = new TestRepository<VisitEntity>();
        var visits = new TestVisitRepository();
        var persons = new TestRepository<PersonEntity>();
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => new RegisterEntryUseCase(repo, visits, new TestCodeRepository(), persons).ExecuteAsync(new RegisterEntryDto { PersonId = id, EntryTime = Fixtures.Entry }));
        Assert.Equal(new[] { id }, persons.RequestedIds);
        Assert.Empty(visits.CheckedPersonIds);
        Assert.Empty(repo.Calls);
    }

    [Theory]
    [InlineData("Add")]
    [InlineData("Save")]
    public async Task RegisterEntry_RepositoryFailure_PropagatesWithoutFurtherCalls(string failurePoint)
    {
        var repo = ReturningAddedVisit();
        repo.FailOn = failurePoint;
        var person = Fixtures.Person();
        var persons = new TestRepository<PersonEntity> { Find = _ => person };
        Assert.Same(repo.Failure, await Assert.ThrowsAsync<InvalidOperationException>(() => new RegisterEntryUseCase(repo, new TestVisitRepository(), new TestCodeRepository(), persons).ExecuteAsync(new RegisterEntryDto { PersonId = person.Id, EntryTime = Fixtures.Entry })));
        var expected = failurePoint == "Add" ? new[] { "Add" } : new[] { "Add", "Save" };
        Assert.Equal(expected, repo.Calls);
    }

    [Fact]
    public async Task RegisterEntry_LookupFailure_PropagatesWithoutWriting()
    {
        var failure = new Exception("lookup failed");
        var repo = new TestRepository<VisitEntity>();
        var people = new TestCodeRepository { Failure = failure };
        var person = Fixtures.Person();
        var persons = new TestRepository<PersonEntity> { Find = _ => person };
        Assert.Same(failure, await Assert.ThrowsAsync<Exception>(() => new RegisterEntryUseCase(repo, new TestVisitRepository(), people, persons).ExecuteAsync(new RegisterEntryDto { Code = "abc" })));
        var visits = new TestVisitRepository { Failure = failure };
        Assert.Same(failure, await Assert.ThrowsAsync<Exception>(() => new RegisterEntryUseCase(repo, visits, new TestCodeRepository(), persons).ExecuteAsync(new RegisterEntryDto { PersonId = person.Id })));
        persons.FailOn = "GetById";
        Assert.Same(persons.Failure, await Assert.ThrowsAsync<InvalidOperationException>(() => new RegisterEntryUseCase(repo, new TestVisitRepository(), new TestCodeRepository(), persons).ExecuteAsync(new RegisterEntryDto { PersonId = person.Id })));
        Assert.Empty(repo.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RegisterExit_ByIdOrCode_UpdatesAndSavesVisit(bool byCode)
    {
        var visit = Fixtures.Visit();
        var repo = new TestRepository<VisitEntity> { Find = id => id == visit.Id ? visit : null };
        var visits = new TestVisitRepository { ActiveVisit = visit };
        var exit = Fixtures.Entry.AddHours(1);
        var dto = new RegisterExitDto { VisitId = byCode ? null : visit.Id, Code = byCode ? "abc" : null, ExitTime = exit };
        var result = await new RegisterExitUseCase(repo, visits).ExecuteAsync(dto);
        Assert.Same(visit, result);
        Assert.Equal(exit, result.ExitTime);
        Assert.Equal(TimeSpan.FromHours(1), result.Duration);
        Assert.False(result.isActive);
        Assert.Same(visit, Assert.Single(repo.Updated));
        Assert.Equal(byCode ? new[] { "abc" } : Array.Empty<string>(), visits.RequestedCodes);
        Assert.Equal(byCode ? Array.Empty<Guid>() : new[] { visit.Id }, repo.RequestedIds);
        Assert.Equal(byCode ? new[] { "Update", "Save" } : new[] { "GetById", "Update", "Save" }, repo.Calls);
        Assert.Empty(repo.Added);
        Assert.Empty(repo.Deleted);
    }

    [Fact]
    public async Task RegisterExit_IdTakesPriorityOverCode()
    {
        var visit = Fixtures.Visit();
        var repo = new TestRepository<VisitEntity> { Find = _ => visit };
        var visits = new TestVisitRepository();
        await new RegisterExitUseCase(repo, visits).ExecuteAsync(new RegisterExitDto { VisitId = visit.Id, Code = "ignored", ExitTime = Fixtures.Entry.AddHours(1) });
        Assert.Equal(new[] { visit.Id }, repo.RequestedIds);
        Assert.Empty(visits.RequestedCodes);
    }

    [Fact]
    public async Task RegisterExit_WithoutExitTime_UsesUtc()
    {
        var visit = Fixtures.Visit();
        var repo = new TestRepository<VisitEntity> { Find = _ => visit };
        var result = await new RegisterExitUseCase(repo, new TestVisitRepository()).ExecuteAsync(new RegisterExitDto { VisitId = visit.Id });
        Assert.NotNull(result.ExitTime);
        Assert.Equal(DateTimeKind.Utc, result.ExitTime.Value.Kind);
        Assert.False(result.isActive);
        Assert.Same(visit, Assert.Single(repo.Updated));
        Assert.Equal(new[] { "GetById", "Update", "Save" }, repo.Calls);
    }

    [Fact]
    public async Task RegisterExit_MissingVisitById_DoesNotWrite()
    {
        var id = Guid.NewGuid();
        var repo = new TestRepository<VisitEntity>();
        var visits = new TestVisitRepository();
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => new RegisterExitUseCase(repo, visits).ExecuteAsync(new RegisterExitDto { VisitId = id }));
        Assert.Equal(new[] { id }, repo.RequestedIds);
        Assert.Equal(new[] { "GetById" }, repo.Calls);
        Assert.Empty(visits.RequestedCodes);
    }

    [Fact]
    public async Task RegisterExit_NoActiveVisitByCode_DoesNotWrite()
    {
        var repo = new TestRepository<VisitEntity>();
        var visits = new TestVisitRepository();
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => new RegisterExitUseCase(repo, visits).ExecuteAsync(new RegisterExitDto { Code = "missing" }));
        Assert.Equal(new[] { "missing" }, visits.RequestedCodes);
        Assert.Empty(repo.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RegisterExit_MissingIdentifiers_DoesNotWrite(string? code)
    {
        var repo = new TestRepository<VisitEntity>();
        var visits = new TestVisitRepository();
        await Assert.ThrowsAsync<RequestValidationException>(() => new RegisterExitUseCase(repo, visits).ExecuteAsync(new RegisterExitDto { Code = code }));
        Assert.Empty(repo.Calls);
        Assert.Empty(visits.RequestedCodes);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task RegisterExit_AtOrBeforeEntry_LeavesVisitUnchangedAndDoesNotWrite(int ticks)
    {
        var visit = Fixtures.Visit();
        var repo = new TestRepository<VisitEntity> { Find = _ => visit };
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => new RegisterExitUseCase(repo, new TestVisitRepository()).ExecuteAsync(new RegisterExitDto { VisitId = visit.Id, ExitTime = Fixtures.Entry.AddTicks(ticks) }));
        Assert.Equal("exitTime", error.ParamName);
        Assert.Null(visit.ExitTime);
        Assert.Null(visit.Duration);
        Assert.True(visit.isActive);
        Assert.Equal(new[] { "GetById" }, repo.Calls);
    }

    [Fact]
    public async Task RegisterExit_AlreadyClosed_LeavesVisitUnchangedAndDoesNotWrite()
    {
        var visit = Fixtures.Visit();
        var firstExit = Fixtures.Entry.AddHours(1);
        visit.RegisterExit(firstExit);
        var repo = new TestRepository<VisitEntity> { Find = _ => visit };
        await Assert.ThrowsAsync<ConflictException>(() => new RegisterExitUseCase(repo, new TestVisitRepository()).ExecuteAsync(new RegisterExitDto { VisitId = visit.Id, ExitTime = firstExit.AddHours(1) }));
        Assert.Equal(firstExit, visit.ExitTime);
        Assert.Equal(TimeSpan.FromHours(1), visit.Duration);
        Assert.False(visit.isActive);
        Assert.Equal(new[] { "GetById" }, repo.Calls);
    }

    [Theory]
    [InlineData("GetById")]
    [InlineData("Update")]
    [InlineData("Save")]
    public async Task RegisterExit_RepositoryFailure_PropagatesWithoutFurtherCalls(string failurePoint)
    {
        var visit = Fixtures.Visit();
        var repo = new TestRepository<VisitEntity> { Find = _ => visit, FailOn = failurePoint };
        Assert.Same(repo.Failure, await Assert.ThrowsAsync<InvalidOperationException>(() => new RegisterExitUseCase(repo, new TestVisitRepository()).ExecuteAsync(new RegisterExitDto { VisitId = visit.Id, ExitTime = Fixtures.Entry.AddHours(1) })));
        var expected = failurePoint == "GetById" ? new[] { "GetById" } : failurePoint == "Update" ? new[] { "GetById", "Update" } : new[] { "GetById", "Update", "Save" };
        Assert.Equal(expected, repo.Calls);
    }

    [Fact]
    public async Task RegisterExit_CodeLookupFailure_PropagatesWithoutWriting()
    {
        var failure = new Exception("lookup failed");
        var repo = new TestRepository<VisitEntity>();
        var visits = new TestVisitRepository { Failure = failure };
        Assert.Same(failure, await Assert.ThrowsAsync<Exception>(() => new RegisterExitUseCase(repo, visits).ExecuteAsync(new RegisterExitDto { Code = "abc" })));
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task GetAllVisits_ReturnsResultsAndEmptyCollectionWithoutWriting()
    {
        var visit = Fixtures.Visit();
        var repo = new TestRepository<VisitEntity> { All = new[] { visit } };
        var useCase = new GetAllVisitsUseCase(repo);
        Assert.Same(visit, Assert.Single(await useCase.ExecuteAsync()));
        repo.All = Array.Empty<VisitEntity>();
        Assert.Empty(await useCase.ExecuteAsync());
        Assert.Equal(new[] { "GetAll", "GetAll" }, repo.Calls);
    }

    [Fact]
    public async Task GetActiveVisits_ReturnsRepositoryResultsAndEmptyCollection()
    {
        var visit = Fixtures.Visit();
        var repo = new TestVisitRepository { ActiveVisits = new[] { visit } };
        var useCase = new GetActiveVisitsUseCase(repo);
        Assert.Same(visit, Assert.Single(await useCase.ExecuteAsync()));
        repo.ActiveVisits = Array.Empty<VisitEntity>();
        Assert.Empty(await useCase.ExecuteAsync());
        Assert.Equal(2, repo.ActiveQueries);
    }

    [Fact]
    public async Task GetVisitsByPerson_ForwardsIdAndReturnsResultsAndEmptyCollection()
    {
        var visit = Fixtures.Visit();
        var repo = new TestVisitRepository { PersonVisits = new[] { visit } };
        var useCase = new GetVisitsByPersonUseCase(repo);
        Assert.Same(visit, Assert.Single(await useCase.ExecuteAsync(visit.PersonId)));
        repo.PersonVisits = Array.Empty<VisitEntity>();
        var otherId = Guid.NewGuid();
        Assert.Empty(await useCase.ExecuteAsync(otherId));
        Assert.Equal(new[] { visit.PersonId, otherId }, repo.RequestedPersonIds);
    }

    [Fact]
    public async Task VisitQueries_PropagateRepositoryErrors()
    {
        var repo = new TestRepository<VisitEntity> { FailOn = "GetAll" };
        Assert.Same(repo.Failure, await Assert.ThrowsAsync<InvalidOperationException>(() => new GetAllVisitsUseCase(repo).ExecuteAsync()));
        var failure = new Exception("lookup failed");
        var visits = new TestVisitRepository { Failure = failure };
        Assert.Same(failure, await Assert.ThrowsAsync<Exception>(() => new GetActiveVisitsUseCase(visits).ExecuteAsync()));
        Assert.Same(failure, await Assert.ThrowsAsync<Exception>(() => new GetVisitsByPersonUseCase(visits).ExecuteAsync(Guid.NewGuid())));
    }
}

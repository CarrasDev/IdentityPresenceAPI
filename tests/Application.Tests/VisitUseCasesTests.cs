using Application.DTOs.Visits;
using Application.Exceptions;
using Application.UseCases.Visits;
using Domain;
using Xunit;

namespace Application.Tests;

public class VisitUseCasesTests
{
    private static readonly DateTime Entry = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Entry_MissingIdentifier_IsValidation()
    {
        var useCase = new RegisterEntryUseCase(new TestRepository<VisitEntity>(), new TestVisitRepository(), new TestPersonCodeRepository());
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => useCase.ExecuteAsync(new RegisterEntryDto()));
        Assert.Equal("visit.invalid_identifier", error.Code);
    }

    [Fact]
    public async Task Entry_EmptyPersonId_TranslatesDomainValidation()
    {
        var repository = new TestRepository<VisitEntity>();
        var useCase = new RegisterEntryUseCase(repository, new TestVisitRepository(), new TestPersonCodeRepository());
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => useCase.ExecuteAsync(new RegisterEntryDto { PersonId = Guid.Empty }));
        Assert.Equal("visit.invalid_identifier", error.Code);
        Assert.Equal("personId", Assert.IsType<ArgumentException>(error.InnerException).ParamName);
        Assert.Equal(0, repository.Saves);
    }

    [Fact]
    public async Task Entry_UnknownCode_IsNotFound()
    {
        var useCase = new RegisterEntryUseCase(new TestRepository<VisitEntity>(), new TestVisitRepository(), new TestPersonCodeRepository());
        var error = await Assert.ThrowsAsync<ResourceNotFoundException>(() => useCase.ExecuteAsync(new RegisterEntryDto { Code = "ABC" }));
        Assert.Equal("person.not_found", error.Code);
    }

    [Fact]
    public async Task Entry_ActiveVisit_IsConflict()
    {
        var repository = new TestRepository<VisitEntity>();
        var useCase = new RegisterEntryUseCase(repository, new TestVisitRepository { HasActiveVisit = true }, new TestPersonCodeRepository());
        var error = await Assert.ThrowsAsync<ConflictException>(() => useCase.ExecuteAsync(new RegisterEntryDto { PersonId = Guid.NewGuid() }));
        Assert.Equal("visit.already_active", error.Code);
        Assert.Equal(0, repository.Saves);
    }

    [Fact]
    public async Task Entry_ValidRequest_SavesAndReturnsRetrievedVisit()
    {
        var visit = new VisitEntity(Guid.NewGuid(), Entry);
        var repository = new TestRepository<VisitEntity> { Entity = visit };
        var useCase = new RegisterEntryUseCase(repository, new TestVisitRepository(), new TestPersonCodeRepository());
        var result = await useCase.ExecuteAsync(new RegisterEntryDto { PersonId = visit.PersonId, EntryTime = Entry });
        Assert.Same(visit, result);
        Assert.Equal(1, repository.Adds);
        Assert.Equal(1, repository.Saves);
    }

    [Fact]
    public async Task Entry_FailedRetrievalAfterSave_RemainsUnexpectedException()
    {
        var repository = new TestRepository<VisitEntity>();
        var useCase = new RegisterEntryUseCase(repository, new TestVisitRepository(), new TestPersonCodeRepository());
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => useCase.ExecuteAsync(new RegisterEntryDto { PersonId = Guid.NewGuid() }));
        Assert.Equal("Error al recuperar la visita creada", error.Message);
        Assert.Equal(1, repository.Adds);
        Assert.Equal(1, repository.Saves);
    }

    [Fact]
    public async Task Exit_MissingIdentifier_IsValidation()
    {
        var useCase = new RegisterExitUseCase(new TestRepository<VisitEntity>(), new TestVisitRepository());
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => useCase.ExecuteAsync(new RegisterExitDto()));
        Assert.Equal("visit.invalid_identifier", error.Code);
    }

    [Fact]
    public async Task Exit_MissingVisitByIdOrCode_IsNotFound()
    {
        var useCase = new RegisterExitUseCase(new TestRepository<VisitEntity>(), new TestVisitRepository());
        var byId = await Assert.ThrowsAsync<ResourceNotFoundException>(() => useCase.ExecuteAsync(new RegisterExitDto { VisitId = Guid.NewGuid() }));
        var byCode = await Assert.ThrowsAsync<ResourceNotFoundException>(() => useCase.ExecuteAsync(new RegisterExitDto { Code = "ABC" }));
        Assert.Equal("visit.not_found", byId.Code);
        Assert.Equal("visit.not_found", byCode.Code);
    }

    [Fact]
    public async Task Exit_AlreadyClosed_IsConflict()
    {
        var visit = new VisitEntity(Guid.NewGuid(), Entry);
        visit.RegisterExit(Entry.AddHours(1));
        var repository = new TestRepository<VisitEntity> { Entity = visit };
        var useCase = new RegisterExitUseCase(repository, new TestVisitRepository());
        var error = await Assert.ThrowsAsync<ConflictException>(() => useCase.ExecuteAsync(new RegisterExitDto { VisitId = visit.Id }));
        Assert.Equal("visit.already_closed", error.Code);
        Assert.Equal(0, repository.Saves);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Exit_NotAfterEntry_TranslatesDomainValidation(int minutes)
    {
        var visit = new VisitEntity(Guid.NewGuid(), Entry);
        var repository = new TestRepository<VisitEntity> { Entity = visit };
        var useCase = new RegisterExitUseCase(repository, new TestVisitRepository());
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => useCase.ExecuteAsync(new RegisterExitDto { VisitId = visit.Id, ExitTime = Entry.AddMinutes(minutes) }));
        Assert.Equal("visit.invalid_exit_time", error.Code);
        Assert.Equal("exitTime", Assert.IsType<ArgumentException>(error.InnerException).ParamName);
        Assert.True(visit.isActive);
        Assert.Equal(0, repository.Saves);
    }

    [Fact]
    public async Task Exit_ValidRequest_UpdatesAndSaves()
    {
        var visit = new VisitEntity(Guid.NewGuid(), Entry);
        var repository = new TestRepository<VisitEntity> { Entity = visit };
        var useCase = new RegisterExitUseCase(repository, new TestVisitRepository());
        var result = await useCase.ExecuteAsync(new RegisterExitDto { VisitId = visit.Id, ExitTime = Entry.AddHours(1) });
        Assert.Same(visit, result);
        Assert.Equal(Entry.AddHours(1), result.ExitTime);
        Assert.Equal(1, repository.Updates);
        Assert.Equal(1, repository.Saves);
    }

    [Fact]
    public async Task Entry_UnexpectedRepositoryException_IsNotReclassified()
    {
        var failure = new InvalidOperationException("technical");
        var useCase = new RegisterEntryUseCase(new TestRepository<VisitEntity>(), new TestVisitRepository { Error = failure }, new TestPersonCodeRepository());
        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => useCase.ExecuteAsync(new RegisterEntryDto { PersonId = Guid.NewGuid() }));
        Assert.Same(failure, actual);
    }
}

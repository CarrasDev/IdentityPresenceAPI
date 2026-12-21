using Application.DTOs.Person;
using Application.Exceptions;
using Application.UseCases.Persons;
using Domain;
using Xunit;

namespace Application.Tests;

public class PersonUseCasesTests
{
    private static CreatePersonDto ValidPerson() => new()
    {
        Code = "ABC", FirstName = "Ana", LastName = "Garcia", Email = "ana@example.com", PhoneNumber = "123456789"
    };

    [Theory]
    [InlineData("code")]
    [InlineData("firstName")]
    [InlineData("lastName")]
    [InlineData("email")]
    [InlineData("phoneNumber")]
    public async Task Create_InvalidFields_ReturnsValidationWithoutSaving(string field)
    {
        var dto = ValidPerson();
        switch (field)
        {
            case "code": dto.Code = "x"; break;
            case "firstName": dto.FirstName = "x"; break;
            case "lastName": dto.LastName = "x"; break;
            case "email": dto.Email = "invalid"; break;
            case "phoneNumber": dto.PhoneNumber = "1"; break;
        }
        var repository = new TestRepository<PersonEntity>();
        var useCase = new CreatePersonUseCase(repository, new TestPersonCodeRepository());

        var error = await Assert.ThrowsAsync<RequestValidationException>(() => useCase.ExecuteAsync(dto));

        Assert.Equal("person.invalid_data", error.Code);
        var cause = Assert.IsType<ArgumentException>(error.InnerException);
        Assert.Equal(field, cause.ParamName);
        Assert.Equal(0, repository.Saves);
    }

    [Fact]
    public async Task Create_EmptyCode_IsValidationBeforeRepositoryAccess()
    {
        var dto = ValidPerson();
        dto.Code = " ";
        var useCase = new CreatePersonUseCase(new TestRepository<PersonEntity>(), new TestPersonCodeRepository { Error = new Exception("must not query") });

        var error = await Assert.ThrowsAsync<RequestValidationException>(() => useCase.ExecuteAsync(dto));
        Assert.Equal("person.invalid_data", error.Code);
    }

    [Fact]
    public async Task Create_DuplicateCode_IsConflict()
    {
        var repository = new TestRepository<PersonEntity>();
        var useCase = new CreatePersonUseCase(repository, new TestPersonCodeRepository { Exists = true });

        var error = await Assert.ThrowsAsync<ConflictException>(() => useCase.ExecuteAsync(ValidPerson()));
        Assert.Equal("person.code_conflict", error.Code);
        Assert.Equal(0, repository.Saves);
    }

    [Fact]
    public async Task Create_ValidPerson_AddsAndSaves()
    {
        var repository = new TestRepository<PersonEntity>();
        var person = await new CreatePersonUseCase(repository, new TestPersonCodeRepository()).ExecuteAsync(ValidPerson());
        Assert.Equal("ABC", person.Code);
        Assert.Equal(1, repository.Adds);
        Assert.Equal(1, repository.Saves);
    }

    [Fact]
    public async Task PersonNotFound_UsesSameStableCodeAcrossCases()
    {
        var repository = new TestRepository<PersonEntity>();
        var codes = new TestPersonCodeRepository();
        var id = Guid.NewGuid();
        var errors = new[]
        {
            await Assert.ThrowsAsync<ResourceNotFoundException>(() => new GetPersonByIdUseCase(repository).ExecuteAsync(id)),
            await Assert.ThrowsAsync<ResourceNotFoundException>(() => new GetPersonByCodeUseCase(codes).ExecuteAsync("ABC")),
            await Assert.ThrowsAsync<ResourceNotFoundException>(() => new UpdatePersonUseCase(repository).ExecuteAsync(new UpdatePersonDto { Id = id })),
            await Assert.ThrowsAsync<ResourceNotFoundException>(() => new DeletePersonUseCase(repository).ExecuteAsync(id))
        };
        Assert.All(errors, error => Assert.Equal("person.not_found", error.Code));
        Assert.Equal(0, repository.Saves);
    }

    [Fact]
    public async Task GetByCode_EmptyCode_IsValidation()
    {
        var useCase = new GetPersonByCodeUseCase(new TestPersonCodeRepository { Error = new Exception("must not query") });
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => useCase.ExecuteAsync(" "));
        Assert.Equal("person.invalid_data", error.Code);
    }

    [Theory]
    [InlineData("firstName")]
    [InlineData("lastName")]
    [InlineData("email")]
    [InlineData("phoneNumber")]
    public async Task Update_InvalidFields_DoesNotSaveOrMutatePerson(string field)
    {
        var person = new PersonEntity("ABC", "Ana", "Garcia", "ana@example.com", "123456789");
        var dto = new UpdatePersonDto { Id = person.Id, FirstName = "Ana", LastName = "Garcia", Email = "ana@example.com", PhoneNumber = "123456789" };
        switch (field)
        {
            case "firstName": dto.FirstName = "x"; break;
            case "lastName": dto.LastName = "x"; break;
            case "email": dto.Email = "invalid"; break;
            case "phoneNumber": dto.PhoneNumber = "1"; break;
        }
        var repository = new TestRepository<PersonEntity> { Entity = person };

        var error = await Assert.ThrowsAsync<RequestValidationException>(() => new UpdatePersonUseCase(repository).ExecuteAsync(dto));
        Assert.Equal("person.invalid_data", error.Code);
        Assert.Equal(field, Assert.IsType<ArgumentException>(error.InnerException).ParamName);
        Assert.Equal("Ana", person.FirstName);
        Assert.Equal("Garcia", person.LastName);
        Assert.Equal(0, repository.Updates);
        Assert.Equal(0, repository.Saves);
    }

    [Fact]
    public async Task Update_ValidPerson_UpdatesAndSaves()
    {
        var person = new PersonEntity("ABC", "Ana", "Garcia", "ana@example.com", "123456789");
        var repository = new TestRepository<PersonEntity> { Entity = person };
        var dto = new UpdatePersonDto { Id = person.Id, FirstName = "Maria", LastName = "Garcia", Email = "maria@example.com", PhoneNumber = "123456789" };
        var updated = await new UpdatePersonUseCase(repository).ExecuteAsync(dto);
        Assert.Same(person, updated);
        Assert.Equal("Maria", updated.FirstName);
        Assert.Equal(1, repository.Updates);
        Assert.Equal(1, repository.Saves);
    }

    [Fact]
    public async Task RepositoryExceptions_AreNotReclassified()
    {
        var failure = new ArgumentNullException("context");
        var repository = new TestRepository<PersonEntity> { ReadException = failure };
        var actual = await Assert.ThrowsAsync<ArgumentNullException>(() => new GetPersonByIdUseCase(repository).ExecuteAsync(Guid.NewGuid()));
        Assert.Same(failure, actual);
        var saveFailure = new InvalidOperationException("technical");
        repository.SaveException = saveFailure;
        var saved = await Assert.ThrowsAsync<InvalidOperationException>(() => new CreatePersonUseCase(repository, new TestPersonCodeRepository()).ExecuteAsync(ValidPerson()));
        Assert.Same(saveFailure, saved);
    }
}

using Application.DTOs.Person;
using Application.Exceptions;
using Application.UseCases.Persons;
using Domain;
using Xunit;

namespace Application.Tests;

public class PersonUseCaseTests
{
    private static CreatePersonDto CreateDto() => new()
    {
        Code = " abc ", FirstName = " Ana ", LastName = " Garcia ",
        Email = "ANA@EXAMPLE.COM", PhoneNumber = " 1234567 "
    };

    private static UpdatePersonDto UpdateDto(Guid id) => new()
    {
        Id = id, FirstName = " Luis ", LastName = " Perez ",
        Email = "LUIS@EXAMPLE.COM", PhoneNumber = " 7654321 "
    };

    [Fact]
    public async Task Create_ValidPerson_AddsAndSavesReturnedNormalizedPerson()
    {
        var repo = new TestRepository<PersonEntity>();
        var codes = new TestCodeRepository();
        var result = await new CreatePersonUseCase(repo, codes).ExecuteAsync(CreateDto());

        Assert.Equal(new[] { "ABC" }, codes.CheckedCodes);
        Assert.Same(result, Assert.Single(repo.Added));
        Assert.Equal(new[] { "Add", "Save" }, repo.Calls);
        Assert.NotEqual(Guid.Empty, result.Id);
        Assert.Equal("ABC", result.Code);
        Assert.Equal("Ana Garcia", result.FullName);
        Assert.Equal("ana@example.com", result.Email);
        Assert.Equal("1234567", result.PhoneNumber);
        Assert.Empty(repo.Updated);
        Assert.Empty(repo.Deleted);
    }

    [Fact]
    public async Task Create_DuplicateCode_DoesNotWrite()
    {
        var repo = new TestRepository<PersonEntity>();
        var codes = new TestCodeRepository { Exists = true };
        await Assert.ThrowsAsync<ConflictException>(() => new CreatePersonUseCase(repo, codes).ExecuteAsync(CreateDto()));
        Assert.Equal(new[] { "ABC" }, codes.CheckedCodes);
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task Create_InvalidPerson_DoesNotWrite()
    {
        var repo = new TestRepository<PersonEntity>();
        var dto = CreateDto();
        dto.Email = "invalid";
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => new CreatePersonUseCase(repo, new TestCodeRepository()).ExecuteAsync(dto));
        Assert.Equal("email", error.ParamName);
        Assert.Empty(repo.Calls);
    }

    [Theory]
    [InlineData("code")]
    [InlineData("firstName")]
    [InlineData("lastName")]
    [InlineData("phoneNumber")]
    public async Task Create_InvalidFields_DoNotWrite(string field)
    {
        var repo = new TestRepository<PersonEntity>();
        var dto = CreateDto();
        switch (field)
        {
            case "code": dto.Code = "ab"; break;
            case "firstName": dto.FirstName = "a"; break;
            case "lastName": dto.LastName = "a"; break;
            case "phoneNumber": dto.PhoneNumber = "123456"; break;
        }
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => new CreatePersonUseCase(repo, new TestCodeRepository()).ExecuteAsync(dto));
        Assert.Equal(field, error.ParamName);
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task Create_CodeLookupFails_PropagatesWithoutWriting()
    {
        var failure = new Exception("lookup failed");
        var repo = new TestRepository<PersonEntity>();
        var codes = new TestCodeRepository { Failure = failure };
        Assert.Same(failure, await Assert.ThrowsAsync<Exception>(() => new CreatePersonUseCase(repo, codes).ExecuteAsync(CreateDto())));
        Assert.Empty(repo.Calls);
    }

    [Theory]
    [InlineData("Add")]
    [InlineData("Save")]
    public async Task Create_WriteFails_PropagatesAndDoesNotContinue(string failurePoint)
    {
        var repo = new TestRepository<PersonEntity> { FailOn = failurePoint };
        Assert.Same(repo.Failure, await Assert.ThrowsAsync<InvalidOperationException>(() => new CreatePersonUseCase(repo, new TestCodeRepository()).ExecuteAsync(CreateDto())));
        Assert.Equal(failurePoint == "Add" ? new[] { "Add" } : new[] { "Add", "Save" }, repo.Calls);
    }

    [Fact]
    public async Task Update_ExistingPerson_UpdatesAndSavesSamePerson()
    {
        var person = Fixtures.Person();
        var id = person.Id;
        var repo = new TestRepository<PersonEntity> { Find = requested => requested == id ? person : null };
        var result = await new UpdatePersonUseCase(repo).ExecuteAsync(UpdateDto(id));

        Assert.Same(person, result);
        Assert.Equal(new[] { id }, repo.RequestedIds);
        Assert.Same(person, Assert.Single(repo.Updated));
        Assert.Equal(new[] { "GetById", "Update", "Save" }, repo.Calls);
        Assert.Equal(id, person.Id);
        Assert.Equal("ABC", person.Code);
        Assert.Equal("Luis Perez", person.FullName);
        Assert.Equal("luis@example.com", person.Email);
        Assert.Equal("7654321", person.PhoneNumber);
        Assert.Empty(repo.Added);
        Assert.Empty(repo.Deleted);
    }

    [Fact]
    public async Task Update_MissingPerson_DoesNotWrite()
    {
        var repo = new TestRepository<PersonEntity>();
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => new UpdatePersonUseCase(repo).ExecuteAsync(UpdateDto(id)));
        Assert.Equal(new[] { id }, repo.RequestedIds);
        Assert.Equal(new[] { "GetById" }, repo.Calls);
    }

    [Fact]
    public async Task Update_InvalidData_LeavesPersonAndRepositoryUnchanged()
    {
        var person = Fixtures.Person();
        var repo = new TestRepository<PersonEntity> { Find = _ => person };
        var dto = UpdateDto(person.Id);
        dto.Email = "invalid";
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => new UpdatePersonUseCase(repo).ExecuteAsync(dto));
        Assert.Equal("email", error.ParamName);
        Assert.Equal("Ana Garcia", person.FullName);
        Assert.Equal("ana@example.com", person.Email);
        Assert.Equal("1234567", person.PhoneNumber);
        Assert.Equal(new[] { "GetById" }, repo.Calls);
    }

    [Theory]
    [InlineData("firstName")]
    [InlineData("lastName")]
    [InlineData("phoneNumber")]
    public async Task Update_InvalidFields_LeavePersonUnchangedAndDoNotWrite(string field)
    {
        var person = Fixtures.Person();
        var repo = new TestRepository<PersonEntity> { Find = _ => person };
        var dto = UpdateDto(person.Id);
        switch (field)
        {
            case "firstName": dto.FirstName = "a"; break;
            case "lastName": dto.LastName = "a"; break;
            case "phoneNumber": dto.PhoneNumber = "123456"; break;
        }
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => new UpdatePersonUseCase(repo).ExecuteAsync(dto));
        Assert.Equal(field, error.ParamName);
        Assert.Equal("Ana Garcia", person.FullName);
        Assert.Equal("ana@example.com", person.Email);
        Assert.Equal("1234567", person.PhoneNumber);
        Assert.Equal(new[] { "GetById" }, repo.Calls);
    }

    [Theory]
    [InlineData("GetById")]
    [InlineData("Update")]
    [InlineData("Save")]
    public async Task Update_RepositoryFails_PropagatesAndDoesNotContinue(string failurePoint)
    {
        var person = Fixtures.Person();
        var repo = new TestRepository<PersonEntity> { Find = _ => person, FailOn = failurePoint };
        Assert.Same(repo.Failure, await Assert.ThrowsAsync<InvalidOperationException>(() => new UpdatePersonUseCase(repo).ExecuteAsync(UpdateDto(person.Id))));
        var expected = failurePoint == "GetById" ? new[] { "GetById" } : failurePoint == "Update" ? new[] { "GetById", "Update" } : new[] { "GetById", "Update", "Save" };
        Assert.Equal(expected, repo.Calls);
    }

    [Fact]
    public async Task Delete_ExistingPerson_DeletesOnlyThatPersonAndSaves()
    {
        var person = Fixtures.Person();
        var repo = new TestRepository<PersonEntity> { Find = id => id == person.Id ? person : null };
        await new DeletePersonUseCase(repo).ExecuteAsync(person.Id);
        Assert.Equal(new[] { person.Id }, repo.RequestedIds);
        Assert.Same(person, Assert.Single(repo.Deleted));
        Assert.Empty(repo.Added);
        Assert.Empty(repo.Updated);
        Assert.Equal(new[] { "GetById", "Delete", "Save" }, repo.Calls);
    }

    [Fact]
    public async Task Delete_MissingPerson_DoesNotWrite()
    {
        var repo = new TestRepository<PersonEntity>();
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => new DeletePersonUseCase(repo).ExecuteAsync(id));
        Assert.Equal(new[] { id }, repo.RequestedIds);
        Assert.Equal(new[] { "GetById" }, repo.Calls);
    }

    [Theory]
    [InlineData("GetById")]
    [InlineData("Delete")]
    [InlineData("Save")]
    public async Task Delete_RepositoryFails_PropagatesAndDoesNotContinue(string failurePoint)
    {
        var person = Fixtures.Person();
        var repo = new TestRepository<PersonEntity> { Find = _ => person, FailOn = failurePoint };
        Assert.Same(repo.Failure, await Assert.ThrowsAsync<InvalidOperationException>(() => new DeletePersonUseCase(repo).ExecuteAsync(person.Id)));
        var expected = failurePoint == "GetById" ? new[] { "GetById" } : failurePoint == "Delete" ? new[] { "GetById", "Delete" } : new[] { "GetById", "Delete", "Save" };
        Assert.Equal(expected, repo.Calls);
    }

    [Fact]
    public async Task GetById_ReturnsMatchingPerson_AndRejectsMissingPerson()
    {
        var person = Fixtures.Person();
        var repo = new TestRepository<PersonEntity> { Find = id => id == person.Id ? person : null };
        var useCase = new GetPersonByIdUseCase(repo);
        Assert.Same(person, await useCase.ExecuteAsync(person.Id));
        var missing = Guid.NewGuid();
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => useCase.ExecuteAsync(missing));
        Assert.Equal(new[] { person.Id, missing }, repo.RequestedIds);
        Assert.Equal(new[] { "GetById", "GetById" }, repo.Calls);
    }

    [Fact]
    public async Task GetByCode_ReturnsPerson_AndRejectsMissingPerson()
    {
        var person = Fixtures.Person();
        var codes = new TestCodeRepository { Person = person };
        var useCase = new GetPersonByCodeUseCase(codes);
        Assert.Same(person, await useCase.ExecuteAsync("abc"));
        codes.Person = null;
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => useCase.ExecuteAsync("missing"));
        Assert.Equal(new[] { "abc", "missing" }, codes.LookedUpCodes);
    }

    [Fact]
    public async Task GetAll_ReturnsRepositoryResults_IncludingEmpty()
    {
        var person = Fixtures.Person();
        var repo = new TestRepository<PersonEntity> { All = new[] { person } };
        var useCase = new GetAllPersonsUseCase(repo);
        Assert.Same(person, Assert.Single(await useCase.ExecuteAsync()));
        repo.All = Array.Empty<PersonEntity>();
        Assert.Empty(await useCase.ExecuteAsync());
        Assert.Equal(new[] { "GetAll", "GetAll" }, repo.Calls);
    }

    [Fact]
    public async Task PersonQueries_PropagateRepositoryErrors()
    {
        var repo = new TestRepository<PersonEntity> { FailOn = "GetAll" };
        Assert.Same(repo.Failure, await Assert.ThrowsAsync<InvalidOperationException>(() => new GetAllPersonsUseCase(repo).ExecuteAsync()));
        repo.FailOn = "GetById";
        Assert.Same(repo.Failure, await Assert.ThrowsAsync<InvalidOperationException>(() => new GetPersonByIdUseCase(repo).ExecuteAsync(Guid.NewGuid())));
        var failure = new Exception("code failure");
        Assert.Same(failure, await Assert.ThrowsAsync<Exception>(() => new GetPersonByCodeUseCase(new TestCodeRepository { Failure = failure }).ExecuteAsync("abc")));
    }
}

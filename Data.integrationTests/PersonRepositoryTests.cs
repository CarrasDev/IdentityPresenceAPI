using Data.Repositories;
using Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Data.integrationTests;

public class PersonRepositoryTests : LocalDbTest
{
    [Fact]
    public void Constructor_RejectsNullContext()
    {
        var error = Assert.Throws<ArgumentNullException>(() => new PersonRepository(null!));
        Assert.Equal("context", error.ParamName);
    }

    [Fact]
    public async Task AddAsync_RejectsNullEntity()
    {
        await using var context = CreateContext();
        var repository = new PersonRepository(context);
        var error = await Assert.ThrowsAsync<ArgumentNullException>(() => repository.AddAsync(null!));
        Assert.Equal("entity", error.ParamName);
    }

    [Fact]
    public async Task UpdateAsync_RejectsNullEntity()
    {
        await using var context = CreateContext();
        var repository = new PersonRepository(context);
        var error = await Assert.ThrowsAsync<ArgumentNullException>(async () => await repository.UpdateAsync(null!));
        Assert.Equal("entity", error.ParamName);
    }

    [Fact]
    public async Task DeleteAsync_RejectsNullEntity()
    {
        await using var context = CreateContext();
        var repository = new PersonRepository(context);
        var error = await Assert.ThrowsAsync<ArgumentNullException>(async () => await repository.DeleteAsync(null!));
        Assert.Equal("entity", error.ParamName);
    }

    [Fact]
    public async Task AddUpdateAndDelete_AreVisibleOnlyAfterSave_AndLeaveOtherPersonUntouched()
    {
        var person = Person("AAA");
        var other = Person("BBB", "Bea", "Lopez");
        await using var writer = CreateContext();
        var repository = new PersonRepository(writer);
        await repository.AddAsync(person);
        await repository.AddAsync(other);
        await using (var beforeSave = CreateContext())
            Assert.Empty(await new PersonRepository(beforeSave).GetAllAsync());
        Assert.Equal(2, await repository.SaveChangesAsync());

        await using (var reader = CreateContext())
        {
            var loaded = await new PersonRepository(reader).GetByIdAsync(person.Id);
            Assert.NotNull(loaded);
            Assert.Equal("Ana Garcia", loaded.FullName);
            Assert.Equal("ana@example.com", loaded.Email);
        }

        person.UpdatePersonalInfo("Luis", "Perez", "luis@example.com", "7654321");
        await repository.UpdateAsync(person);
        await using (var beforeSave = CreateContext())
            Assert.Equal("Ana", (await new PersonRepository(beforeSave).GetByIdAsync(person.Id))!.FirstName);
        Assert.Equal(1, await repository.SaveChangesAsync());
        await using (var reader = CreateContext())
        {
            var loaded = await new PersonRepository(reader).GetByIdAsync(person.Id);
            Assert.NotNull(loaded);
            Assert.Equal("Luis Perez", loaded.FullName);
            Assert.Equal("luis@example.com", loaded.Email);
            Assert.Equal("7654321", loaded.PhoneNumber);
        }

        await repository.DeleteAsync(person);
        await using (var beforeSave = CreateContext())
            Assert.NotNull(await new PersonRepository(beforeSave).GetByIdAsync(person.Id));
        Assert.Equal(1, await repository.SaveChangesAsync());
        await using var final = CreateContext();
        var finalRepository = new PersonRepository(final);
        Assert.Null(await finalRepository.GetByIdAsync(person.Id));
        Assert.Equal(other.Id, Assert.Single(await finalRepository.GetAllAsync()).Id);
    }

    [Fact]
    public async Task Queries_ReturnOrderedResultsAndFindCodesIgnoringCase()
    {
        var first = Person("ONE", "Ana", "Alonso");
        var second = Person("TWO", "Ana", "Zapata");
        var third = Person("THREE", "Bea", "Garcia");
        await using (var setup = CreateContext())
        {
            setup.Persons.AddRange(third, second, first);
            await setup.SaveChangesAsync();
        }
        await using var context = CreateContext();
        var repository = new PersonRepository(context);
        Assert.Equal(new[] { first.Id, second.Id, third.Id }, (await repository.GetAllAsync()).Select(p => p.Id));
        Assert.Equal(second.Id, (await repository.GetByCodeAsync("two"))!.Id);
        Assert.True(await repository.ExistsWithCodeAsync("tWo"));
        Assert.Null(await repository.GetByCodeAsync("absent"));
        Assert.False(await repository.ExistsWithCodeAsync("absent"));
        Assert.Null(await repository.GetByIdAsync(Guid.NewGuid()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CodeQueries_RejectEmptyValues(string? code)
    {
        await using var context = CreateContext();
        var repository = new PersonRepository(context);
        Assert.Equal("code", (await Assert.ThrowsAsync<ArgumentException>(() => repository.GetByCodeAsync(code!))).ParamName);
        Assert.Equal("code", (await Assert.ThrowsAsync<ArgumentException>(() => repository.ExistsWithCodeAsync(code!))).ParamName);
    }

    [Fact]
    public async Task DuplicateCode_IsRejectedByDatabase_WithoutAddingAnotherPerson()
    {
        await using (var setup = CreateContext())
        {
            setup.Persons.Add(Person("ABC"));
            await setup.SaveChangesAsync();
        }
        await using (var writer = CreateContext())
        {
            var repository = new PersonRepository(writer);
            await repository.AddAsync(Person("abc"));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => repository.SaveChangesAsync());
            var sql = Assert.IsType<SqlException>(error.InnerException);
            Assert.Contains(sql.Number, new[] { 2601, 2627 });
        }
        await using var reader = CreateContext();
        Assert.Equal("ABC", Assert.Single(await new PersonRepository(reader).GetAllAsync()).Code);
    }
}

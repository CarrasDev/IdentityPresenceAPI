using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Data.Persistence;
using Data.Repositories;
using Domain;
using Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace WebApi.IntegrationTests;

public class PostSaveFailureTests : ApiTestBase
{
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddScoped<VisitRepository>();
        services.AddScoped<PersonRepository>();
        services.AddScoped<IRepository<VisitEntity, Guid>>(sp => new MissingReadRepository(sp.GetRequiredService<VisitRepository>()));
        services.AddScoped<IRepository<PersonEntity, Guid>>(sp => new DetachedPersonRepository(sp.GetRequiredService<PersonRepository>(), sp.GetRequiredService<ApplicationDbContext>()));
        services.AddScoped<ICodeRepository<PersonEntity>>(sp => new DetachedPersonRepository(sp.GetRequiredService<PersonRepository>(), sp.GetRequiredService<ApplicationDbContext>()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Entry_DetachedPersonAndFailingVisitRead_ReturnsCreatedAndPersists(bool byCode)
    {
        var created = await Client.PostAsJsonAsync("/api/persons", new { code = "ABC", firstName = "Ana", lastName = "Garcia", email = "ana@example.com", phoneNumber = "1234567" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var personId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var entry = new DateTime(2025, 1, 2, 10, 0, 0, DateTimeKind.Utc);
        object request = byCode ? new { code = "ABC", entryTime = entry } : new { personId, entryTime = entry };
        var response = await Client.PostAsJsonAsync("/api/visits/entry", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "duration", "entryTime", "exitTime", "id", "isActive", "person", "personId" }, body.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        var id = body.GetProperty("id").GetGuid();
        Assert.NotEqual(Guid.Empty, id);
        Assert.Equal(personId, body.GetProperty("personId").GetGuid());
        Assert.Equal(entry, body.GetProperty("entryTime").GetDateTime());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("exitTime").ValueKind);
        Assert.True(body.GetProperty("isActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("duration").ValueKind);
        var person = body.GetProperty("person");
        Assert.Equal(new[] { "code", "email", "firstName", "fullName", "id", "lastName", "phoneNumber" }, person.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal(personId, person.GetProperty("id").GetGuid());
        Assert.Equal("ABC", person.GetProperty("code").GetString());
        Assert.Equal("Ana", person.GetProperty("firstName").GetString());
        Assert.Equal("Garcia", person.GetProperty("lastName").GetString());
        Assert.Equal("Ana Garcia", person.GetProperty("fullName").GetString());
        Assert.Equal("ana@example.com", person.GetProperty("email").GetString());
        Assert.Equal("1234567", person.GetProperty("phoneNumber").GetString());
        Assert.Equal($"/api/visits/{id}", response.Headers.Location!.AbsolutePath);
        await using var scope = CreateScope();
        var visit = Assert.Single(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Visits.AsNoTracking().ToArrayAsync());
        Assert.Equal(id, visit.Id);
        Assert.Equal(personId, visit.PersonId);
        Assert.Equal(entry, visit.EntryTime);
        Assert.Null(visit.ExitTime);
    }

    private sealed class MissingReadRepository(VisitRepository inner) : IRepository<VisitEntity, Guid>
    {
        public Task<VisitEntity?> GetByIdAsync(Guid id) => throw new InvalidOperationException("Unexpected visit read");
        public Task<IEnumerable<VisitEntity>> GetAllAsync() => inner.GetAllAsync();
        public Task AddAsync(VisitEntity entity) => inner.AddAsync(entity);
        public Task UpdateAsync(VisitEntity entity) => inner.UpdateAsync(entity);
        public Task DeleteAsync(VisitEntity entity) => inner.DeleteAsync(entity);
        public Task<int> SaveChangesAsync() => inner.SaveChangesAsync();
    }

    private sealed class DetachedPersonRepository(PersonRepository inner, ApplicationDbContext db) : IRepository<PersonEntity, Guid>, ICodeRepository<PersonEntity>
    {
        public Task<PersonEntity?> GetByIdAsync(Guid id) => db.Persons.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id);
        public Task<PersonEntity?> GetByCodeAsync(string code) => db.Persons.AsNoTracking().SingleOrDefaultAsync(p => p.Code == code.ToUpperInvariant());
        public Task<bool> ExistsWithCodeAsync(string code) => inner.ExistsWithCodeAsync(code);
        public Task<IEnumerable<PersonEntity>> GetAllAsync() => inner.GetAllAsync();
        public Task AddAsync(PersonEntity entity) => inner.AddAsync(entity);
        public Task UpdateAsync(PersonEntity entity) => inner.UpdateAsync(entity);
        public Task DeleteAsync(PersonEntity entity) => inner.DeleteAsync(entity);
        public Task<int> SaveChangesAsync() => inner.SaveChangesAsync();
    }
}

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

public class EntryUnexpectedErrorTests : ApiTestBase
{
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddScoped<VisitRepository>();
        services.AddScoped<IRepository<VisitEntity, Guid>>(sp => new FailingRepository(sp.GetRequiredService<VisitRepository>()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Entry_UnexpectedInvalidOperation_ReturnsSafe500WithoutPersisting(bool byCode)
    {
        var created = await Client.PostAsJsonAsync("/api/persons", new { code = "ABC", firstName = "Ana", lastName = "Garcia", email = "ana@example.com", phoneNumber = "1234567" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var personId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        object request = byCode ? new { code = "ABC" } : new { personId };
        var response = await Client.PostAsJsonAsync("/api/visits/entry", request);
        await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.DoesNotContain("private failure", await response.Content.ReadAsStringAsync());
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Empty(await db.Visits.AsNoTracking().ToArrayAsync());
        Assert.Equal(personId, Assert.Single(await db.Persons.AsNoTracking().ToArrayAsync()).Id);
    }

    private sealed class FailingRepository(VisitRepository inner) : IRepository<VisitEntity, Guid>
    {
        public Task<VisitEntity?> GetByIdAsync(Guid id) => inner.GetByIdAsync(id);
        public Task<IEnumerable<VisitEntity>> GetAllAsync() => inner.GetAllAsync();
        public Task AddAsync(VisitEntity entity) => throw new InvalidOperationException("private failure");
        public Task UpdateAsync(VisitEntity entity) => inner.UpdateAsync(entity);
        public Task DeleteAsync(VisitEntity entity) => inner.DeleteAsync(entity);
        public Task<int> SaveChangesAsync() => inner.SaveChangesAsync();
    }
}

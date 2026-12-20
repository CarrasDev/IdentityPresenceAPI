using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Data.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace WebApi.IntegrationTests;

public class PersonEndpointsTests : ApiTestBase
{
    private static object Person(string code, string first = "Ana") => new { code, firstName = first, lastName = "Garcia", email = "ANA@example.com", phoneNumber = "1234567" };

    [Fact]
    public async Task Persons_CreateReadUpdateListAndDelete_PersistExpectedState()
    {
        var empty = await Client.GetFromJsonAsync<JsonElement>("/api/persons");
        Assert.Empty(empty.EnumerateArray());
        var create = await Client.PostAsJsonAsync("/api/persons", Person("abc"));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var body = await create.Content.ReadFromJsonAsync<JsonElement>();
        var id = body.GetProperty("id").GetGuid();
        Assert.NotEqual(Guid.Empty, id);
        Assert.Equal("ABC", body.GetProperty("code").GetString());
        Assert.Equal("Ana", body.GetProperty("firstName").GetString());
        Assert.Equal("Garcia", body.GetProperty("lastName").GetString());
        Assert.Equal("ana@example.com", body.GetProperty("email").GetString());
        Assert.Equal("1234567", body.GetProperty("phoneNumber").GetString());
        Assert.NotNull(create.Headers.Location);
        Assert.Equal($"/api/persons/{id}", create.Headers.Location.OriginalString);
        var locationResponse = await Client.GetAsync(create.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, locationResponse.StatusCode);
        var persisted = await locationResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, persisted.GetProperty("id").GetGuid());
        Assert.Equal("ABC", persisted.GetProperty("code").GetString());
        Assert.Equal("Ana", persisted.GetProperty("firstName").GetString());
        Assert.Equal("Garcia", persisted.GetProperty("lastName").GetString());
        Assert.Equal("ana@example.com", persisted.GetProperty("email").GetString());
        Assert.Equal("1234567", persisted.GetProperty("phoneNumber").GetString());
        await using (var createdScope = CreateScope())
        {
            var saved = await createdScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Persons.SingleAsync(p => p.Id == id);
            Assert.Equal("ABC", saved.Code);
            Assert.Equal("Ana", saved.FirstName);
            Assert.Equal("Garcia", saved.LastName);
            Assert.Equal("ana@example.com", saved.Email);
            Assert.Equal("1234567", saved.PhoneNumber);
        }
        var second = await Client.PostAsJsonAsync("/api/persons", Person("def", "Bea"));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var secondId = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var byId = await Client.GetFromJsonAsync<JsonElement>($"/api/persons/{id}");
        var byCode = await Client.GetFromJsonAsync<JsonElement>("/api/persons/code/abc");
        Assert.Equal(id, byId.GetProperty("id").GetGuid());
        Assert.Equal(id, byCode.GetProperty("id").GetGuid());
        var update = await Client.PutAsJsonAsync($"/api/persons/{id}", new { id, firstName = "Luis", lastName = "Perez", email = "luis@example.com", phoneNumber = "7654321" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ABC", updated.GetProperty("code").GetString());
        Assert.Equal("Luis", updated.GetProperty("firstName").GetString());
        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rows = await db.Persons.OrderBy(p => p.Code).ToArrayAsync();
            Assert.Equal(2, rows.Length);
            Assert.Equal(id, rows[0].Id);
            Assert.Equal("Luis", rows[0].FirstName);
            Assert.Equal("luis@example.com", rows[0].Email);
            Assert.Equal(secondId, rows[1].Id);
            Assert.Equal("Bea", rows[1].FirstName);
        }
        var list = await Client.GetFromJsonAsync<JsonElement>("/api/persons");
        Assert.Equal(new[] { secondId, id }, list.EnumerateArray().Select(p => p.GetProperty("id").GetGuid()));
        var delete = await Client.DeleteAsync($"/api/persons/{id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Empty(await delete.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/api/persons/{id}")).StatusCode);
        await using var verify = CreateScope();
        var remaining = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().Persons.ToArrayAsync();
        Assert.Equal(secondId, Assert.Single(remaining).Id);
    }

    [Fact]
    public async Task CreatePerson_ConcurrentDuplicateCodes_OnlyOneIsPersisted()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Client.PostAsJsonAsync("/api/persons", Person("race"))));

        var created = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        var createdId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(7, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        foreach (var response in responses.Where(response => response.StatusCode == HttpStatusCode.Conflict))
        {
            await AssertProblemAsync(response, HttpStatusCode.Conflict);
        }

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var person = Assert.Single(await db.Persons.ToArrayAsync());
        Assert.Equal(createdId, person.Id);
        Assert.Equal("RACE", person.Code);
        Assert.Empty(await db.Visits.ToArrayAsync());
    }

    [Fact]
    public async Task Persons_InvalidAndMissingRequests_DoNotChangePersistedRows()
    {
        var created = await Client.PostAsJsonAsync("/api/persons", Person("abc"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var missing = Guid.NewGuid();
        var duplicate = await Client.PostAsJsonAsync("/api/persons", Person(" abc ", "Bea"));
        var invalid = await Client.PostAsJsonAsync("/api/persons", Person("ab"));
        var mismatch = await Client.PutAsJsonAsync($"/api/persons/{id}", new { id = missing, firstName = "Luis", lastName = "Perez", email = "luis@example.com", phoneNumber = "7654321" });
        var invalidUpdate = await Client.PutAsJsonAsync($"/api/persons/{id}", new { id, firstName = "A", lastName = "Perez", email = "luis@example.com", phoneNumber = "7654321" });
        var missingUpdate = await Client.PutAsJsonAsync($"/api/persons/{missing}", new { id = missing, firstName = "Luis", lastName = "Perez", email = "luis@example.com", phoneNumber = "7654321" });
        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict);
        await AssertProblemAsync(invalid, HttpStatusCode.BadRequest);
        await AssertProblemAsync(mismatch, HttpStatusCode.BadRequest);
        await AssertProblemAsync(invalidUpdate, HttpStatusCode.BadRequest);
        await AssertProblemAsync(missingUpdate, HttpStatusCode.NotFound);
        var missingCode = await Client.GetAsync("/api/persons/code/notfound");
        await AssertProblemAsync(missingCode, HttpStatusCode.NotFound);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.DeleteAsync($"/api/persons/{missing}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/api/persons/not-a-guid")).StatusCode);
        using var malformed = new StringContent("{", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsync("/api/persons", malformed)).StatusCode);
        using var wrongType = new StringContent("{\"code\":123}", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsync("/api/persons", wrongType)).StatusCode);
        await using var scope = CreateScope();
        var person = Assert.Single(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Persons.ToArrayAsync());
        Assert.Equal(id, person.Id);
        Assert.Equal("Ana", person.FirstName);
        Assert.Equal("Garcia", person.LastName);
        Assert.Equal("ana@example.com", person.Email);
        Assert.Equal("1234567", person.PhoneNumber);
        Assert.Equal("ABC", person.Code);
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Visits.ToArrayAsync());
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Data.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace WebApi.IntegrationTests;

public class VisitEndpointsTests : ApiTestBase
{
    private static readonly DateTime Entry = new(2025, 1, 2, 10, 0, 0, DateTimeKind.Utc);

    private static Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status) => AssertProblemAsync(response, status);

    private async Task<Guid> CreatePersonAsync(string code)
    {
        var response = await Client.PostAsJsonAsync("/api/persons", new { code, firstName = "Ana", lastName = "Garcia", email = "ana@example.com", phoneNumber = "1234567" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Visit_EntryQueriesAndExit_PersistThroughHttp(bool byCode)
    {
        var personId = await CreatePersonAsync("ABC");
        var otherId = await CreatePersonAsync("DEF");
        var empty = await Client.GetFromJsonAsync<JsonElement>("/api/visits");
        Assert.Empty(empty.EnumerateArray());
        object request = byCode ? new { code = "abc", entryTime = Entry } : new { personId, entryTime = Entry };
        var response = await Client.PostAsJsonAsync("/api/visits/entry", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var visit = await response.Content.ReadFromJsonAsync<JsonElement>();
        var visitId = visit.GetProperty("id").GetGuid();
        Assert.NotEqual(Guid.Empty, visitId);
        Assert.Equal(personId, visit.GetProperty("personId").GetGuid());
        Assert.Equal(Entry, visit.GetProperty("entryTime").GetDateTime());
        Assert.Equal("ABC", visit.GetProperty("person").GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Null, visit.GetProperty("exitTime").ValueKind);
        Assert.NotNull(response.Headers.Location);
        Assert.Equal($"/api/visits/{visitId}", response.Headers.Location.AbsolutePath);
        var locationResponse = await Client.GetAsync(response.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, locationResponse.StatusCode);
        var persisted = await locationResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(visitId, persisted.GetProperty("id").GetGuid());
        Assert.Equal(personId, persisted.GetProperty("personId").GetGuid());
        Assert.Equal(Entry, persisted.GetProperty("entryTime").GetDateTime());
        Assert.Equal(JsonValueKind.Null, persisted.GetProperty("exitTime").ValueKind);
        Assert.Equal(personId, persisted.GetProperty("person").GetProperty("id").GetGuid());
        Assert.Equal("ABC", persisted.GetProperty("person").GetProperty("code").GetString());
        await using (var createdScope = CreateScope())
        {
            var saved = await createdScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Visits.SingleAsync(v => v.Id == visitId);
            Assert.Equal(personId, saved.PersonId);
            Assert.Equal(Entry, saved.EntryTime);
            Assert.Null(saved.ExitTime);
        }
        var other = await Client.PostAsJsonAsync("/api/visits/entry", new { personId = otherId, entryTime = Entry.AddHours(1) });
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
        var otherVisit = (await other.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var all = await Client.GetFromJsonAsync<JsonElement>("/api/visits");
        Assert.Equal(new[] { otherVisit, visitId }, all.EnumerateArray().Select(v => v.GetProperty("id").GetGuid()));
        Assert.Equal(new[] { otherId, personId }, all.EnumerateArray().Select(v => v.GetProperty("person").GetProperty("id").GetGuid()));
        var active = await Client.GetFromJsonAsync<JsonElement>("/api/visits/active");
        Assert.Equal(new[] { visitId, otherVisit }, active.EnumerateArray().Select(v => v.GetProperty("id").GetGuid()));
        Assert.Equal(new[] { personId, otherId }, active.EnumerateArray().Select(v => v.GetProperty("person").GetProperty("id").GetGuid()));
        var history = await Client.GetFromJsonAsync<JsonElement>($"/api/visits/person/{personId}");
        var historyVisit = Assert.Single(history.EnumerateArray());
        Assert.Equal(visitId, historyVisit.GetProperty("id").GetGuid());
        Assert.Equal(personId, historyVisit.GetProperty("person").GetProperty("id").GetGuid());
        var noHistory = await Client.GetFromJsonAsync<JsonElement>($"/api/visits/person/{Guid.NewGuid()}");
        Assert.Empty(noHistory.EnumerateArray());
        var duplicate = await Client.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = Entry.AddHours(2) });
        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict);
        var exitTime = Entry.AddMinutes(30);
        object exitRequest = byCode ? new { code = "abc", exitTime } : new { visitId, exitTime };
        var exit = await Client.PostAsJsonAsync("/api/visits/exit", exitRequest);
        Assert.Equal(HttpStatusCode.OK, exit.StatusCode);
        var closed = await exit.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(visitId, closed.GetProperty("id").GetGuid());
        Assert.Equal(exitTime, closed.GetProperty("exitTime").GetDateTime());
        active = await Client.GetFromJsonAsync<JsonElement>("/api/visits/active");
        Assert.Equal(otherVisit, Assert.Single(active.EnumerateArray()).GetProperty("id").GetGuid());
        await using var scope = CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Visits.OrderBy(v => v.EntryTime).ToArrayAsync();
        Assert.Equal(2, rows.Length);
        Assert.Equal(visitId, rows[0].Id);
        Assert.Equal(personId, rows[0].PersonId);
        Assert.Equal(Entry, rows[0].EntryTime);
        Assert.Equal(exitTime, rows[0].ExitTime);
        Assert.Equal(otherVisit, rows[1].Id);
        Assert.Null(rows[1].ExitTime);
    }

    [Fact]
    public async Task GetVisitById_UnknownId_ReturnsNotFound()
    {
        var response = await Client.GetAsync($"/api/visits/{Guid.NewGuid()}");
        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Visit_History_IsOrderedAndActiveListBecomesEmpty()
    {
        var personId = await CreatePersonAsync("ABC");
        var first = await Client.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = Entry });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var firstId = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync("/api/visits/exit", new { visitId = firstId, exitTime = Entry.AddMinutes(30) })).StatusCode);
        var second = await Client.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = Entry.AddHours(1) });
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var secondId = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync("/api/visits/exit", new { visitId = secondId, exitTime = Entry.AddHours(2) })).StatusCode);
        var history = await Client.GetFromJsonAsync<JsonElement>($"/api/visits/person/{personId}");
        Assert.Equal(new[] { secondId, firstId }, history.EnumerateArray().Select(v => v.GetProperty("id").GetGuid()));
        Assert.All(history.EnumerateArray(), v => Assert.Equal(personId, v.GetProperty("person").GetProperty("id").GetGuid()));
        var active = await Client.GetFromJsonAsync<JsonElement>("/api/visits/active");
        Assert.Empty(active.EnumerateArray());
    }

    [Fact]
    public async Task Visit_InvalidRequestsAndRestrictedDelete_LeaveRowsUnchanged()
    {
        var personId = await CreatePersonAsync("ABC");
        var create = await Client.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = Entry });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var visitId = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/entry", new { entryTime = Entry }), HttpStatusCode.BadRequest);
        await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/entry", new { personId = Guid.Empty, entryTime = Entry }), HttpStatusCode.BadRequest);
        await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/entry", new { code = "unknown", entryTime = Entry }), HttpStatusCode.NotFound);
        await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/entry", new { personId = Guid.NewGuid(), entryTime = Entry }), HttpStatusCode.NotFound);
        await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/entry", new { code = "abc", entryTime = Entry.AddHours(1) }), HttpStatusCode.Conflict);
        await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/exit", new { visitId = Guid.NewGuid() }), HttpStatusCode.NotFound);
        await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/exit", new { code = "unknown" }), HttpStatusCode.NotFound);
        await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/exit", new { }), HttpStatusCode.BadRequest);
        await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/exit", new { visitId, exitTime = Entry }), HttpStatusCode.BadRequest);
        await AssertErrorAsync(await Client.DeleteAsync($"/api/persons/{personId}"), HttpStatusCode.Conflict);
        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var person = Assert.Single(await db.Persons.ToArrayAsync());
            Assert.Equal(personId, person.Id);
            Assert.Equal("ABC", person.Code);
            Assert.Equal("Ana", person.FirstName);
            var saved = Assert.Single(await db.Visits.ToArrayAsync());
            Assert.Equal(visitId, saved.Id);
            Assert.Equal(personId, saved.PersonId);
            Assert.Equal(Entry, saved.EntryTime);
            Assert.Null(saved.ExitTime);
        }
        var exit = await Client.PostAsJsonAsync("/api/visits/exit", new { visitId, exitTime = Entry.AddHours(1) });
        Assert.Equal(HttpStatusCode.OK, exit.StatusCode);
        var repeated = await Client.PostAsJsonAsync("/api/visits/exit", new { visitId, exitTime = Entry.AddHours(2) });
        await AssertErrorAsync(repeated, HttpStatusCode.Conflict);
        await AssertErrorAsync(await Client.PostAsJsonAsync("/api/visits/exit", new { code = "ABC", exitTime = Entry.AddHours(2) }), HttpStatusCode.NotFound);
        await AssertErrorAsync(await Client.DeleteAsync($"/api/persons/{personId}"), HttpStatusCode.Conflict);
        await using var check = CreateScope();
        var dbAfter = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(personId, Assert.Single(await dbAfter.Persons.ToArrayAsync()).Id);
        var closed = Assert.Single(await dbAfter.Visits.ToArrayAsync());
        Assert.Equal(visitId, closed.Id);
        Assert.Equal(personId, closed.PersonId);
        Assert.Equal(Entry, closed.EntryTime);
        Assert.Equal(Entry.AddHours(1), closed.ExitTime);
    }
}

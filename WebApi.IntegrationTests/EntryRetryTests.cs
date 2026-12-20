using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Data.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace WebApi.IntegrationTests;

public class EntryRetryTests : ApiTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LostResponse_RetryDependsOnWhetherOriginalVisitIsStillActive(bool closeFirst)
    {
        var created = await Client.PostAsJsonAsync("/api/persons", new { code = "ABC", firstName = "Ana", lastName = "Garcia", email = "ana@example.com", phoneNumber = "1234567" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var personId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var entry = new DateTime(2025, 1, 2, 10, 0, 0, DateTimeKind.Utc);
        using var lossy = new HttpClient(new LostResponseHandler(Client)) { BaseAddress = Client.BaseAddress };
        await Assert.ThrowsAsync<HttpRequestException>(() => lossy.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = entry }));

        Guid firstId;
        await using (var scope = CreateScope())
        {
            var saved = Assert.Single(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Visits.AsNoTracking().ToArrayAsync());
            firstId = saved.Id;
            Assert.Equal(personId, saved.PersonId);
            Assert.Equal(entry, saved.EntryTime);
            Assert.Null(saved.ExitTime);
        }
        if (closeFirst)
        {
            var exit = await Client.PostAsJsonAsync("/api/visits/exit", new { visitId = firstId, exitTime = entry.AddHours(1) });
            Assert.Equal(HttpStatusCode.OK, exit.StatusCode);
        }

        var retry = await Client.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = entry });
        if (closeFirst)
            Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        else
            await AssertProblemAsync(retry, HttpStatusCode.Conflict);

        await using var verify = CreateScope();
        var rows = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().Visits.AsNoTracking().ToArrayAsync();
        Assert.Equal(closeFirst ? 2 : 1, rows.Length);
        var first = Assert.Single(rows, v => v.Id == firstId);
        Assert.Equal(personId, first.PersonId);
        Assert.Equal(entry, first.EntryTime);
        Assert.Equal(closeFirst ? entry.AddHours(1) : (DateTime?)null, first.ExitTime);
        if (closeFirst)
        {
            var second = Assert.Single(rows, v => v.Id != firstId);
            Assert.Equal(personId, second.PersonId);
            Assert.Equal(entry, second.EntryTime);
            Assert.Null(second.ExitTime);
            Assert.Equal(second.Id, (await retry.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        }
    }

    private sealed class LostResponseHandler(HttpClient inner) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var forwarded = new HttpRequestMessage(request.Method, request.RequestUri);
            foreach (var header in request.Headers)
                forwarded.Headers.TryAddWithoutValidation(header.Key, header.Value);
            if (request.Content is not null)
            {
                forwarded.Content = new ByteArrayContent(await request.Content.ReadAsByteArrayAsync(cancellationToken));
                foreach (var header in request.Content.Headers)
                    forwarded.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
            using var response = await inner.SendAsync(forwarded, cancellationToken);
            if (response.StatusCode != HttpStatusCode.Created)
                throw new InvalidOperationException($"Expected a committed creation, got {response.StatusCode}.");
            throw new HttpRequestException("Simulated loss of the response after creation.");
        }
    }
}

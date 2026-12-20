using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Data.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace WebApi.IntegrationTests;

public class ProblemDetailsTests : ApiTestBase
{
    [Fact]
    public async Task BindingRoutingAndNegotiation_ProduceProblemDetailsWithoutChangingData()
    {
        using var malformed = new StringContent("{", Encoding.UTF8, "application/json");
        await AssertProblemAsync(await Client.PostAsync("/api/persons", malformed), HttpStatusCode.BadRequest);
        using var wrongType = new StringContent("{\"code\":123}", Encoding.UTF8, "application/json");
        await AssertProblemAsync(await Client.PostAsync("/api/persons", wrongType), HttpStatusCode.BadRequest);
        using var nullBody = new StringContent("null", Encoding.UTF8, "application/json");
        await AssertProblemAsync(await Client.PostAsync("/api/persons", nullBody), HttpStatusCode.BadRequest);
        using var empty = new StringContent("", Encoding.UTF8, "application/json");
        await AssertProblemAsync(await Client.PostAsync("/api/persons", empty), HttpStatusCode.BadRequest);
        using var text = new StringContent("hello", Encoding.UTF8, "text/plain");
        await AssertProblemAsync(await Client.PostAsync("/api/persons", text), HttpStatusCode.UnsupportedMediaType);
        await AssertProblemAsync(await Client.GetAsync("/api/persons/not-a-guid"), HttpStatusCode.NotFound);
        await AssertProblemAsync(await Client.GetAsync("/no-such-route"), HttpStatusCode.NotFound);
        var method = await Client.PutAsync("/api/visits/entry", null);
        await AssertProblemAsync(method, HttpStatusCode.MethodNotAllowed);
        Assert.Contains("POST", method.Content.Headers.Allow);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/no-such-route");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        await AssertProblemAsync(await Client.SendAsync(request), HttpStatusCode.NotFound);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Empty(await db.Persons.ToArrayAsync());
        Assert.Empty(await db.Visits.ToArrayAsync());
    }
}

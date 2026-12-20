using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace WebApi.IntegrationTests;

public class VisitOpenApiTests : ApiTestBase
{
    protected override string EnvironmentName => "Development";

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/v1/swagger.json")]
    [InlineData("repository")]
    public async Task EntrySchema_MatchesCreatedAndRelatedVisitResponses(string documentPath)
    {
        var document = documentPath == "repository"
            ? JsonSerializer.Deserialize<JsonElement>(await File.ReadAllTextAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Docs", "openapi.json"))))
            : await Client.GetFromJsonAsync<JsonElement>(documentPath);
        var responseSpec = document.GetProperty("paths").GetProperty("/api/visits/entry").GetProperty("post").GetProperty("responses").GetProperty("201");
        var header = Resolve(document, responseSpec.GetProperty("headers").GetProperty("Location"));
        var headerSchema = Resolve(document, header.GetProperty("schema"));
        Assert.Equal("string", headerSchema.GetProperty("type").GetString());
        Assert.Equal("uri-reference", headerSchema.GetProperty("format").GetString());
        var schema = Resolve(document, responseSpec.GetProperty("content").GetProperty("application/json").GetProperty("schema"));
        var properties = schema.GetProperty("properties");
        var expected = new[] { "duration", "entryTime", "exitTime", "id", "isActive", "person", "personId" };
        Assert.Equal(expected, properties.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        AssertRequired(schema, expected);
        AssertProperty(document, properties, "id", "string", "uuid", false);
        AssertProperty(document, properties, "personId", "string", "uuid", false);
        AssertProperty(document, properties, "entryTime", "string", "date-time", false);
        AssertProperty(document, properties, "exitTime", "string", "date-time", true);
        AssertProperty(document, properties, "isActive", "boolean", null, false);
        AssertProperty(document, properties, "duration", "string", null, true);
        var durationSchema = Resolve(document, properties.GetProperty("duration"));
        if (durationSchema.TryGetProperty("format", out var durationFormat))
            Assert.NotEqual("duration", durationFormat.GetString());
        foreach (var (path, method, array) in new[]
        {
            ("/api/visits/{id}", "get", false), ("/api/visits/exit", "post", false),
            ("/api/visits", "get", true), ("/api/visits/active", "get", true), ("/api/visits/person/{personId}", "get", true)
        })
        {
            var other = document.GetProperty("paths").GetProperty(path).GetProperty(method).GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
            other = Resolve(document, other);
            if (array)
                other = Resolve(document, other.GetProperty("items"));
            Assert.Equal(expected, other.GetProperty("properties").EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
            AssertRequired(other, expected);
        }
        var personReference = properties.GetProperty("person");
        Assert.False(personReference.TryGetProperty("nullable", out var personNullable) && personNullable.GetBoolean());
        var personSchema = Resolve(document, personReference);
        Assert.False(personSchema.TryGetProperty("nullable", out var resolvedNullable) && resolvedNullable.GetBoolean());
        var personProperties = personSchema.GetProperty("properties");
        var expectedPerson = new[] { "code", "email", "firstName", "fullName", "id", "lastName", "phoneNumber" };
        Assert.Equal(expectedPerson, personProperties.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        AssertRequired(personSchema, expectedPerson);
        foreach (var name in expectedPerson)
            AssertProperty(document, personProperties, name, "string", name == "id" ? "uuid" : null, false);

        var createdPerson = await Client.PostAsJsonAsync("/api/persons", new { code = "ABC", firstName = "Ana", lastName = "Garcia", email = "ana@example.com", phoneNumber = "1234567" });
        Assert.Equal(HttpStatusCode.Created, createdPerson.StatusCode);
        var personId = (await createdPerson.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var entry = new DateTime(2025, 1, 2, 10, 0, 0, DateTimeKind.Utc);
        var created = await Client.PostAsJsonAsync("/api/visits/entry", new { personId, entryTime = entry });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("application/json", created.Content.Headers.ContentType?.MediaType);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        AssertShape(body, expected, expectedPerson);
        var id = body.GetProperty("id").GetGuid();
        Assert.Equal(personId, body.GetProperty("personId").GetGuid());
        Assert.Equal(personId, body.GetProperty("person").GetProperty("id").GetGuid());
        Assert.Null(body.GetProperty("exitTime").GetString());
        Assert.Null(body.GetProperty("duration").GetString());
        Assert.NotNull(created.Headers.Location);
        Assert.Equal($"/api/visits/{id}", created.Headers.Location.AbsolutePath);
        var retrieved = await Client.GetFromJsonAsync<JsonElement>(created.Headers.Location);
        AssertShape(retrieved, expected, expectedPerson);
        Assert.Equal(id, retrieved.GetProperty("id").GetGuid());
        foreach (var path in new[] { "/api/visits", "/api/visits/active" })
        {
            var list = await Client.GetFromJsonAsync<JsonElement>(path);
            var item = Assert.Single(list.EnumerateArray());
            AssertShape(item, expected, expectedPerson);
            Assert.Equal(id, item.GetProperty("id").GetGuid());
        }
        var exit = await Client.PostAsJsonAsync("/api/visits/exit", new { visitId = id, exitTime = entry.AddMinutes(30) });
        Assert.Equal(HttpStatusCode.OK, exit.StatusCode);
        var closed = await exit.Content.ReadFromJsonAsync<JsonElement>();
        AssertShape(closed, expected, expectedPerson);
        Assert.Equal("00:30:00", closed.GetProperty("duration").GetString());
        Assert.False(closed.GetProperty("isActive").GetBoolean());
        var history = await Client.GetFromJsonAsync<JsonElement>($"/api/visits/person/{personId}");
        AssertShape(Assert.Single(history.EnumerateArray()), expected, expectedPerson);
    }

    private static JsonElement Resolve(JsonElement document, JsonElement schema)
    {
        while (schema.TryGetProperty("$ref", out var reference))
        {
            var path = reference.GetString()!;
            Assert.StartsWith("#/", path);
            schema = document;
            foreach (var segment in path[2..].Split('/'))
                schema = schema.GetProperty(segment.Replace("~1", "/").Replace("~0", "~"));
        }
        return schema;
    }

    private static void AssertRequired(JsonElement schema, string[] expected)
    {
        Assert.True(schema.TryGetProperty("required", out var required), schema.ToString());
        Assert.Equal(expected, required.EnumerateArray().Select(p => p.GetString()).OrderBy(n => n, StringComparer.Ordinal));
    }

    private static void AssertProperty(JsonElement document, JsonElement properties, string name, string type, string? format, bool nullable)
    {
        var schema = Resolve(document, properties.GetProperty(name));
        var typeElement = schema.GetProperty("type");
        var types = typeElement.ValueKind == JsonValueKind.Array ? typeElement.EnumerateArray().Select(t => t.GetString()).ToArray() : new[] { typeElement.GetString() };
        Assert.Contains(type, types);
        var allowsNull = types.Contains("null") || (schema.TryGetProperty("nullable", out var nullableElement) && nullableElement.GetBoolean());
        Assert.Equal(nullable, allowsNull);
        if (format is not null)
            Assert.Equal(format, schema.GetProperty("format").GetString());
    }

    private static void AssertShape(JsonElement body, string[] expected, string[] expectedPerson)
    {
        Assert.Equal(expected, body.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal(expectedPerson, body.GetProperty("person").EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
    }
}

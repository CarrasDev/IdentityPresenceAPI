using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Exceptions;
using Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using WebApi.ErrorHandling;
using Xunit;

namespace WebApi.IntegrationTests;

public sealed class ErrorResponsesTests
{
    [Theory]
    [InlineData("Development", "{")]
    [InlineData("Production", "{")]
    [InlineData("Development", "{\"code\":123}")]
    [InlineData("Production", "{\"code\":123}")]
    [InlineData("Development", "")]
    [InlineData("Production", "")]
    public async Task InvalidJsonRequests_ProduceSafeBadRequest(string environment, string body)
    {
        using var factory = new ApiFactory(environment);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/api/persons/", content);

        await AssertFrameworkProblem(response, HttpStatusCode.BadRequest, "Solicitud no válida", "request.invalid");
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Category == typeof(ApiExceptionHandler).FullName && entry.Level == LogLevel.Error);
        Assert.Equal(0, factory.Persons.Reads);
        Assert.Equal(0, factory.Persons.Updates);
        Assert.Equal(0, factory.Persons.Saves);
    }

    [Theory]
    [InlineData("Development", "unsupported-media", 415, "Tipo de contenido no admitido", "request.unsupported_media_type")]
    [InlineData("Production", "unsupported-media", 415, "Tipo de contenido no admitido", "request.unsupported_media_type")]
    [InlineData("Development", "invalid-guid", 404, "Ruta no encontrada", "request.route_not_found")]
    [InlineData("Production", "invalid-guid", 404, "Ruta no encontrada", "request.route_not_found")]
    [InlineData("Development", "unknown-route", 404, "Ruta no encontrada", "request.route_not_found")]
    [InlineData("Production", "unknown-route", 404, "Ruta no encontrada", "request.route_not_found")]
    [InlineData("Development", "unsupported-method", 405, "Método no permitido", "request.method_not_allowed")]
    [InlineData("Production", "unsupported-method", 405, "Método no permitido", "request.method_not_allowed")]
    public async Task FrameworkStatus_ProducesSafeProblemAndPreservesHeaders(string environment, string scenario, int status, string title, string code)
    {
        using var factory = new ApiFactory(environment);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var request = scenario switch
        {
            "unsupported-media" => new HttpRequestMessage(HttpMethod.Post, "/api/persons/") { Content = new StringContent("PRIVATE_BODY_MARKER", System.Text.Encoding.UTF8, "text/plain") },
            "invalid-guid" => new HttpRequestMessage(HttpMethod.Get, "/api/persons/not-a-guid"),
            "unknown-route" => new HttpRequestMessage(HttpMethod.Get, "/private-route-marker"),
            "unsupported-method" => new HttpRequestMessage(HttpMethod.Patch, "/api/persons/"),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };

        using var response = await client.SendAsync(request);

        await AssertFrameworkProblem(response, (HttpStatusCode)status, title, code);
        if (scenario == "unsupported-method")
        {
            Assert.Equal(new[] { "GET", "POST" }, response.Content.Headers.Allow.OrderBy(method => method).ToArray());
        }
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Category == typeof(ApiExceptionHandler).FullName && entry.Level == LogLevel.Error);
    }

    private static async Task AssertFrameworkProblem(HttpResponseMessage response, HttpStatusCode status, string title, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);
        Assert.Equal("about:blank", json.RootElement.GetProperty("type").GetString());
        Assert.Equal((int)status, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(title, json.RootElement.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("detail").GetString()));
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("traceId").GetString()));
        Assert.DoesNotContain("PRIVATE_BODY_MARKER", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private-route-marker", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SELECT", body, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("validation", HttpStatusCode.BadRequest, "Solicitud no válida", "person.invalid_data")]
    [InlineData("not-found", HttpStatusCode.NotFound, "Recurso no encontrado", "person.not_found")]
    [InlineData("conflict", HttpStatusCode.Conflict, "Conflicto", "person.code_conflict")]
    public async Task KnownApplicationExceptions_ProduceProblemDetails(string kind, HttpStatusCode status, string title, string code)
    {
        using var factory = new ApiFactory();
        factory.Persons.ReadException = kind switch
        {
            "validation" => new RequestValidationException(code, "private validation detail"),
            "not-found" => new ResourceNotFoundException(code, "private missing detail"),
            "conflict" => new ConflictException(code, "private conflict detail"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        using var response = await client.GetAsync($"/api/persons/{Guid.NewGuid()}");

        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("about:blank", json.RootElement.GetProperty("type").GetString());
        Assert.Equal((int)status, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(title, json.RootElement.GetProperty("title").GetString());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("traceId").GetString()));
        Assert.DoesNotContain("private", json.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Category == typeof(ApiExceptionHandler).FullName && entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task TechnicalException_ProducesSafe500_AndOneCorrelatedErrorLog()
    {
        using var factory = new ApiFactory();
        var failure = new InvalidOperationException("INTERNAL_MESSAGE SELECT * FROM SecretTable STACK_MARKER");
        factory.Persons.ReadException = failure;
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        using var response = await client.GetAsync($"/api/persons/{Guid.NewGuid()}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("about:blank", json.RootElement.GetProperty("type").GetString());
        Assert.Equal(500, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Error interno", json.RootElement.GetProperty("title").GetString());
        Assert.Equal("Se produjo un error inesperado.", json.RootElement.GetProperty("detail").GetString());
        Assert.Equal("server.unexpected", json.RootElement.GetProperty("code").GetString());
        var traceId = json.RootElement.GetProperty("traceId").GetString();
        Assert.False(string.IsNullOrWhiteSpace(traceId));
        Assert.DoesNotContain("INTERNAL_MESSAGE", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SELECT", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SecretTable", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("STACK_MARKER", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(nameof(InvalidOperationException), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(nameof(TechnicalException_ProducesSafe500_AndOneCorrelatedErrorLog), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);

        var log = Assert.Single(factory.Logs.Entries, entry => ReferenceEquals(entry.Exception, failure));
        Assert.Equal(typeof(ApiExceptionHandler).FullName, log.Category);
        Assert.Equal(LogLevel.Error, log.Level);
        Assert.Equal(traceId, log.Properties["TraceId"]);
    }

    [Fact]
    public async Task UpdatePerson_DifferentIds_ReturnsProblemWithoutRepositoryAccess()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var routeId = Guid.NewGuid();
        var bodyId = Guid.NewGuid();

        using var response = await client.PutAsJsonAsync($"/api/persons/{routeId}", new
        {
            id = bodyId,
            firstName = "Ana",
            lastName = "Garcia",
            email = "ana@example.com",
            phoneNumber = "123456789"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("about:blank", json.RootElement.GetProperty("type").GetString());
        Assert.Equal(400, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Solicitud no válida", json.RootElement.GetProperty("title").GetString());
        Assert.Equal("Los identificadores no coinciden", json.RootElement.GetProperty("detail").GetString());
        Assert.Equal("request.id_mismatch", json.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("traceId").GetString()));
        Assert.Equal(0, factory.Persons.Reads);
        Assert.Equal(0, factory.Persons.Updates);
        Assert.Equal(0, factory.Persons.Saves);
    }

    [Fact]
    public async Task GetPerson_UsesRealEndpointAndPreservesSuccessContract()
    {
        using var factory = new ApiFactory();
        var person = new PersonEntity("VIS-101", "Ana", "Garcia", "ana@example.com", "123456789");
        factory.Persons.Person = person;
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        using var response = await client.GetAsync($"/api/persons/{person.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Headers.Location);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(person.Id, json.RootElement.GetProperty("id").GetGuid());
        Assert.Equal("VIS-101", json.RootElement.GetProperty("code").GetString());
        Assert.Equal("Ana", json.RootElement.GetProperty("firstName").GetString());
        Assert.Equal("Garcia", json.RootElement.GetProperty("lastName").GetString());
        Assert.Equal("Ana Garcia", json.RootElement.GetProperty("fullName").GetString());
    }
}

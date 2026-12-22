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

        var log = Assert.Single(factory.Logs.Entries.Where(entry => ReferenceEquals(entry.Exception, failure)));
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

using Application.DTOs.Person;
using Application.UseCases.Persons;
using Microsoft.Identity.Client.NativeInterop;
using System.Diagnostics;

namespace WebApi.EndPoints
{
    public static class PersonsEndpoints
    {
        public static void MapPersonsEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/persons")
                .WithTags("Persons");

            group.MapGet("/{id:guid}", async(Guid id, GetPersonByIdUseCase useCase) =>
            {
                var person = await useCase.ExecuteAsync(id);
                return Results.Ok(person);                              // Status 200 OK
            }).WithName("GetPersonById")
              .WithSummary("Gets a person by their unique identifier.")
              .WithDescription("Retrieves the details of a person using their unique identifier (GUID). Returns 200 if the person is found, or 404 if not found or not existing.")
              .Produces(StatusCodes.Status200OK)
              .ProducesProblem(StatusCodes.Status404NotFound)
              .ProducesProblem(StatusCodes.Status500InternalServerError);


            group.MapPost("/", async (CreatePersonDto dto, CreatePersonUseCase useCase) =>
            {
                var person = await useCase.ExecuteAsync(dto);
                return Results.Created($"/api/persons/{person.Id}", person);    // Status 201 Created
            }).WithName("CreatePerson")
              .WithSummary("Creates a new person.")
              .WithDescription("Creates a new person with the provided details. Returns 201 on success, 400 for invalid data, or 409 for a code conflict.")
              .Produces(StatusCodes.Status201Created)
              .ProducesProblem(StatusCodes.Status400BadRequest)
              .ProducesProblem(StatusCodes.Status409Conflict)
              .ProducesProblem(StatusCodes.Status500InternalServerError);


            group.MapGet("/", async (GetAllPersonsUseCase useCase) =>
            {
                var persons = await useCase.ExecuteAsync();
                return Results.Ok(persons);                                     // Status 200 OK
            }).WithName("GetAllPersons")
              .WithSummary("Gets all persons.")
              .WithDescription("Retrieves a list of all persons. Returns 200 if the list is successfully retrieved.")
              .Produces(StatusCodes.Status200OK)
              .ProducesProblem(StatusCodes.Status500InternalServerError);


            group.MapPut("/{id:guid}", async (Guid id, UpdatePersonDto dto, UpdatePersonUseCase useCase, HttpContext httpContext) =>
            {
                if (id != dto.Id)
                {
                    var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        type: "about:blank",
                        title: "Solicitud no válida",
                        detail: "Los identificadores no coinciden",
                        extensions: new Dictionary<string, object?> { ["code"] = "request.id_mismatch", ["traceId"] = traceId });
                }

                var person = await useCase.ExecuteAsync(dto);
                return Results.Ok(person);                                       // Status 200 OK
            }).WithName("UpdatePerson")
              .WithSummary("Updates an existing person.")
              .WithDescription("Updates the details of an existing person. Returns 200 if the update is successful, 400 if there is a validation error, or 404 if the person is not found.")
              .Produces(StatusCodes.Status200OK)
              .ProducesProblem(StatusCodes.Status400BadRequest)
              .ProducesProblem(StatusCodes.Status404NotFound)
              .ProducesProblem(StatusCodes.Status500InternalServerError);


            group.MapDelete("/{id:guid}", async (Guid id, DeletePersonUseCase useCase) =>
            {
                await useCase.ExecuteAsync(id);
                return Results.NoContent();                                      // Status 204 No Content
            }).WithName("DeletePerson")
              .WithSummary("Deletes an existing person.")
              .WithDescription("Deletes an existing person. Returns 204 if the deletion is successful, or 404 if the person is not found.")
              .Produces(StatusCodes.Status204NoContent)
              .ProducesProblem(StatusCodes.Status404NotFound)
              .ProducesProblem(StatusCodes.Status500InternalServerError);


            group.MapGet("/code/{code}", async (string code, GetPersonByCodeUseCase useCase) =>
            {
                var person = await useCase.ExecuteAsync(code);
                return Results.Ok(person);                                       // Status 200 OK
            }).WithName("GetPersonByCode")
              .WithSummary("Gets a person by code.")
              .WithDescription("Gets a person by their unique code. Returns 200 if the person is found, or 404 if the person is not found.")
              .Produces(StatusCodes.Status200OK)
              .ProducesProblem(StatusCodes.Status400BadRequest)
              .ProducesProblem(StatusCodes.Status404NotFound)
              .ProducesProblem(StatusCodes.Status500InternalServerError);


        }
    }
}

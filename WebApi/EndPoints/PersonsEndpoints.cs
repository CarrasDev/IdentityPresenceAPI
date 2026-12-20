using Application.DTOs.Person;
using Application.Exceptions;
using Application.UseCases.Persons;
using Data.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Identity.Client.NativeInterop;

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
                return Results.Ok(person);
            }).WithName("GetPersonById")
              .WithSummary("Gets a person by their unique identifier.")
              .WithDescription("Retrieves the details of a person using their unique identifier (GUID). Returns 200 if the person is found, or 404 if not found or not existing.")
              .Produces(StatusCodes.Status200OK)
              .Produces(StatusCodes.Status404NotFound);


            group.MapPost("/", async (CreatePersonDto dto, CreatePersonUseCase useCase, ApplicationDbContext db) =>
            {
                try
                {
                    var person = await useCase.ExecuteAsync(dto);
                    return Results.Created($"/api/persons/{person.Id}", person);    // Status 201 Created
                }
                catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 }
                    && ex.Entries.Count == 1 && ex.Entries[0].State == EntityState.Added
                    && ex.Entries[0].Entity is Domain.PersonEntity)
                {
                    var code = ((Domain.PersonEntity)ex.Entries[0].Entity).Code;
                    if (await db.Persons.AnyAsync(person => person.Code == code))
                        throw new ConflictException("El código ya existe en el sistema");
                    throw;
                }
            }).WithName("CreatePerson")
              .WithSummary("Creates a new person.")
              .WithDescription("Creates a new person. Returns 400 for invalid data or 409 for an existing code.")
              .Produces(StatusCodes.Status201Created)
              .Produces(StatusCodes.Status400BadRequest)
              .Produces(StatusCodes.Status409Conflict)
              .Produces(StatusCodes.Status500InternalServerError);


            group.MapGet("/", async (GetAllPersonsUseCase useCase) =>
            {
                var persons = await useCase.ExecuteAsync();
                return Results.Ok(persons);
            }).WithName("GetAllPersons")
              .WithSummary("Gets all persons.")
              .WithDescription("Retrieves a list of all persons. Returns 200 if the list is successfully retrieved.")
              .Produces(StatusCodes.Status200OK)
              .Produces(StatusCodes.Status500InternalServerError);


            group.MapPut("/{id:guid}", async (Guid id, UpdatePersonDto dto, UpdatePersonUseCase useCase) =>
            {
                if (id != dto.Id)
                {
                    throw new RequestValidationException("ID in the URL does not match ID in the request body.");
                }

                var person = await useCase.ExecuteAsync(dto);
                return Results.Ok(person);
            }).WithName("UpdatePerson")
              .WithSummary("Updates an existing person.")
              .WithDescription("Updates the details of an existing person. Returns 200 if the update is successful, 400 if there is a validation error, or 404 if the person is not found.")
              .Produces(StatusCodes.Status200OK)
              .Produces(StatusCodes.Status400BadRequest)
              .Produces(StatusCodes.Status404NotFound)
              .Produces(StatusCodes.Status500InternalServerError);


            group.MapDelete("/{id:guid}", async (Guid id, DeletePersonUseCase useCase, ApplicationDbContext db) =>
            {
                try
                {
                    await useCase.ExecuteAsync(id);
                    return Results.NoContent();                                      // Status 204 No Content
                }
                catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 547 }
                    && ex.Entries.Count == 1 && ex.Entries[0].State == EntityState.Deleted
                    && ex.Entries[0].Entity is Domain.PersonEntity person && person.Id == id)
                {
                    if (await db.Visits.AnyAsync(visit => visit.PersonId == id))
                        throw new ConflictException("No se puede eliminar una persona con visitas asociadas.");
                    throw;
                }
            }).WithName("DeletePerson")
              .WithSummary("Deletes an existing person.")
              .WithDescription("Deletes an existing person. Returns 404 if not found or 409 if the person has visits.")
              .Produces(StatusCodes.Status204NoContent)
              .Produces(StatusCodes.Status404NotFound)
              .Produces(StatusCodes.Status409Conflict)
              .Produces(StatusCodes.Status500InternalServerError);


            group.MapGet("/code/{code}", async (string code, GetPersonByCodeUseCase useCase) =>
            {
                var person = await useCase.ExecuteAsync(code);
                return Results.Ok(person);
            }).WithName("GetPersonByCode")
              .WithSummary("Gets a person by code.")
              .WithDescription("Gets a person by their unique code. Returns 200 if the person is found, or 404 if the person is not found.")
              .Produces(StatusCodes.Status200OK)
              .Produces(StatusCodes.Status404NotFound)
              .Produces(StatusCodes.Status500InternalServerError);


        }
    }
}

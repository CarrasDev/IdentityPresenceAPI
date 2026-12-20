using Application.DTOs.Visits;
using Application.Exceptions;
using Application.UseCases.Visits;
using Data.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using WebApi.DTOs;

namespace WebApi.EndPoints
{
    public static class VisitsEndpoints
    {
        public static void MapVisitsEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/visits")
                           .WithTags("Visits");

            group.MapGet("/", async (GetAllVisitsUseCase useCase) =>
            {
                var visits = await useCase.ExecuteAsync();
                return Results.Ok(visits);
            }).WithName("GetAllVisits")
              .WithSummary("Get all visits")
              .WithDescription("Retrieves a list of all visits from the system.")
              .Produces<IEnumerable<VisitResponse>>(StatusCodes.Status200OK)
              .Produces(StatusCodes.Status500InternalServerError);


            group.MapGet("/{id:guid}", async (Guid id, GetVisitByIdUseCase useCase) =>
            {
                var visit = await useCase.ExecuteAsync(id);
                if (visit is null)
                    throw new ResourceNotFoundException("No se encontró la visita.");
                return Results.Ok(visit);
            }).WithName("GetVisitById")
              .WithSummary("Get a visit by ID")
              .WithDescription("Retrieves a visit and its associated person by its unique identifier.")
              .Produces<VisitResponse>(StatusCodes.Status200OK)
              .Produces(StatusCodes.Status404NotFound);

            group.MapPost("/entry", async (RegisterEntryDto dto, RegisterEntryUseCase useCase, ApplicationDbContext db) =>
            {
                try
                {
                    var result = await useCase.ExecuteAsync(dto);
                    var response = VisitResponse.From(result.Visit, result.Person);
                    return Results.CreatedAtRoute("GetVisitById", new { id = response.Id }, response);
                }
                catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 }
                    && ex.Entries.Count == 1 && ex.Entries[0].State == EntityState.Added
                    && ex.Entries[0].Entity is Domain.VisitEntity)
                {
                    var visit = (Domain.VisitEntity)ex.Entries[0].Entity;
                    var otherUniqueIndexes = await db.Database.SqlQueryRaw<int>(
                        "SELECT COUNT(*) AS [Value] FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Visits') AND is_unique = 1 AND is_primary_key = 0 AND is_unique_constraint = 0 AND name <> N'IX_Visits_ActivePerson'").SingleAsync();
                    if (otherUniqueIndexes == 0 && await db.Visits.AnyAsync(existing => existing.PersonId == visit.PersonId && existing.ExitTime == null))
                        throw new ConflictException("Esta persona ya tiene una visita activa.");
                    throw;
                }
                catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 547 }
                    && ex.Entries.Count == 1 && ex.Entries[0].State == EntityState.Added
                    && ex.Entries[0].Entity is Domain.VisitEntity)
                {
                    var visit = (Domain.VisitEntity)ex.Entries[0].Entity;
                    if (!await db.Persons.AnyAsync(person => person.Id == visit.PersonId))
                        throw new ResourceNotFoundException("No se encontró la persona de la visita.");
                    throw;
                }
                }).WithName("RegisterEntry")
                  .WithSummary("Register a new visit entry")
                  .WithDescription("Registers a visit and returns its data and the associated person. Location identifies the created visit. Returns 404 if the person is missing or 409 if a visit is active. Not idempotent; check persisted state before retrying after a lost response.")
              .Produces<VisitResponse>(StatusCodes.Status201Created, "application/json")
              .Produces(StatusCodes.Status400BadRequest)
              .Produces(StatusCodes.Status404NotFound)
              .Produces(StatusCodes.Status409Conflict)
              .Produces(StatusCodes.Status500InternalServerError);


            group.MapGet("/active", async (GetActiveVisitsUseCase useCase) =>
            {
                var visits = await useCase.ExecuteAsync();
                return Results.Ok(visits);
            }).WithName("GetActiveVisits")
              .WithSummary("Get all active visits")
              .WithDescription("Retrieves a list of all active visits from the system and persons associated with them.")
              .Produces<IEnumerable<VisitResponse>>(StatusCodes.Status200OK)
              .Produces(StatusCodes.Status500InternalServerError);


            group.MapGet("/person/{personId:guid}", async (Guid personId, GetVisitsByPersonUseCase useCase) =>
            {
                var visits = await useCase.ExecuteAsync(personId);
                return Results.Ok(visits);
            }).WithName("GetVisitsByPerson")
              .WithSummary("Get visits by person")
              .WithDescription("Retrieves a list of all visits associated with a specific person.")
              .Produces<IEnumerable<VisitResponse>>(StatusCodes.Status200OK)
              .Produces(StatusCodes.Status500InternalServerError);


            group.MapPost("/exit", async (RegisterExitDto dto, RegisterExitUseCase useCase) =>
            {
                try
                {
                    var visit = await useCase.ExecuteAsync(dto);
                    return Results.Ok(visit);                                        // Status 200 OK
                }
                catch (DbUpdateConcurrencyException ex) when (ex.Entries.Count == 1 && ex.Entries[0].Entity is Domain.VisitEntity)
                {
                    var values = await ex.Entries[0].GetDatabaseValuesAsync();
                    if (values is null)
                        throw new ResourceNotFoundException("No se encontró la visita.");
                    if (values.GetValue<DateTime?>(nameof(Domain.VisitEntity.ExitTime)).HasValue)
                        throw new ConflictException("La salida ya fue registrada con anterioridad.");
                    throw;
                }
            }).WithName("RegisterExit")
              .WithSummary("Register a visit exit")
              .WithDescription("Registers an exit. Returns 404 if no visit is found or 409 if it is already closed.")
              .Produces<VisitResponse>(StatusCodes.Status200OK)
              .Produces(StatusCodes.Status400BadRequest)
              .Produces(StatusCodes.Status404NotFound)
              .Produces(StatusCodes.Status409Conflict)
              .Produces(StatusCodes.Status500InternalServerError);

        }

    }
}

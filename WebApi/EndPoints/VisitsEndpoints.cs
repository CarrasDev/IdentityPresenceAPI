using Application.DTOs.Visits;
using Application.UseCases.Visits;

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
                return Results.Ok(visits);                                       // Status 200 OK
            }).WithName("GetAllVisits")
              .WithSummary("Get all visits")
              .WithDescription("Retrieves a list of all visits from the system.")
              .Produces(StatusCodes.Status200OK)
              .ProducesProblem(StatusCodes.Status500InternalServerError);


            group.MapPost("/entry", async (RegisterEntryDto dto, RegisterEntryUseCase useCase) =>
            {
                var visit = await useCase.ExecuteAsync(dto);
                return Results.Created($"/api/visits/{visit.Id}", visit);       // Status 201 Created
            }).WithName("RegisterEntry")
              .WithSummary("Register a new visit entry")
              .WithDescription("Registers a new visit entry in the system (PersonId or Code).")
              .Produces(StatusCodes.Status201Created)
              .ProducesProblem(StatusCodes.Status400BadRequest)
              .ProducesProblem(StatusCodes.Status404NotFound)
              .ProducesProblem(StatusCodes.Status409Conflict)
              .ProducesProblem(StatusCodes.Status500InternalServerError);


            group.MapGet("/active", async (GetActiveVisitsUseCase useCase) =>
            {
                var visits = await useCase.ExecuteAsync();
                return Results.Ok(visits);                                       // Status 200 OK
            }).WithName("GetActiveVisits")
              .WithSummary("Get all active visits")
              .WithDescription("Retrieves a list of all active visits from the system and persons associated with them.")
              .Produces(StatusCodes.Status200OK)
              .ProducesProblem(StatusCodes.Status500InternalServerError);


            group.MapGet("/person/{personId:guid}", async (Guid personId, GetVisitsByPersonUseCase useCase) =>
            {
                var visits = await useCase.ExecuteAsync(personId);
                return Results.Ok(visits);                                       // Status 200 OK
            }).WithName("GetVisitsByPerson")
              .WithSummary("Get visits by person")
              .WithDescription("Retrieves a list of all visits associated with a specific person.")
              .Produces(StatusCodes.Status200OK)
              .ProducesProblem(StatusCodes.Status500InternalServerError);


            group.MapPost("/exit", async (RegisterExitDto dto, RegisterExitUseCase useCase) =>
            {
                var visit = await useCase.ExecuteAsync(dto);
                return Results.Ok(visit);                                        // Status 200 OK
            }).WithName("RegisterExit")
              .WithSummary("Register a visit exit")
              .WithDescription("Registers the exit of a visit in the system (VisitId or Code).")
              .Produces(StatusCodes.Status200OK)
              .ProducesProblem(StatusCodes.Status400BadRequest)
              .ProducesProblem(StatusCodes.Status404NotFound)
              .ProducesProblem(StatusCodes.Status409Conflict)
              .ProducesProblem(StatusCodes.Status500InternalServerError);

        }

    }
}

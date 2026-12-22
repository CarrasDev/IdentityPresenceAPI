using Application.UseCases.Persons;
using Application.UseCases.Visits;
using Data;
using Data.Repositories;
using Domain;
using Domain.Abstractions;
using Microsoft.AspNetCore.Routing;
using Microsoft.OpenApi;
using System.Diagnostics;
using System.Reflection;
using WebApi.EndPoints;
using WebApi.ErrorHandling;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
    {
        Title = "Identity & Presence API",
        Version = "v1",
        Description = "This API provides identity management, presence tracking, and activity registration for people accessing controlled environments.",
        Contact = new OpenApiContact
        {
            Name = "Daniel Carrasco - CarrasDev",
            Email = "carrasdev@example.com",
            Url = new Uri("https://www.carrasdev.com")
        }
    });
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

// En AddData() se registran los repositorios de la capa de datos, para que puedan ser inyectados en los casos de uso.
// Se ha implementado haciendo uso de la extensión de métodos, Usando el paquete Microsoft.Extensions.DependencyInjection.Abstractions,
// que permite agregar servicios a la colección de servicios de la aplicación.
// De esta manera podemos centralizar las dependencias de la capa de datos en un solo lugar.
builder.Services.AddData(connectionString);
// builder.Services.AddScoped<IRepository<PersonEntity, Guid>, PersonRepository>();
// builder.Services.AddScoped<ICodeRepository<PersonEntity>, PersonRepository>();


builder.Services.AddScoped<CreatePersonUseCase>();
builder.Services.AddScoped<GetPersonByIdUseCase>();
builder.Services.AddScoped<GetPersonByCodeUseCase>();
builder.Services.AddScoped<GetAllPersonsUseCase>();
builder.Services.AddScoped<UpdatePersonUseCase>();
builder.Services.AddScoped<DeletePersonUseCase>();

builder.Services.AddScoped<GetActiveVisitsUseCase>();
builder.Services.AddScoped<GetAllVisitsUseCase>();
builder.Services.AddScoped<GetVisitsByPersonUseCase>();
builder.Services.AddScoped<RegisterEntryUseCase>();
builder.Services.AddScoped<RegisterExitUseCase>();


var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages(async statusContext =>
{
    var httpContext = statusContext.HttpContext;
    var status = httpContext.Response.StatusCode;
    var (title, detail, code) = status switch
    {
        StatusCodes.Status400BadRequest => ("Solicitud no válida", "Los datos de la solicitud no son válidos.", "request.invalid"),
        StatusCodes.Status404NotFound when httpContext.GetEndpoint() is null => ("Ruta no encontrada", "No se encontró la ruta solicitada.", "request.route_not_found"),
        StatusCodes.Status405MethodNotAllowed => ("Método no permitido", "El método no está permitido para esta ruta.", "request.method_not_allowed"),
        StatusCodes.Status415UnsupportedMediaType => ("Tipo de contenido no admitido", "El tipo de contenido de la solicitud no está admitido.", "request.unsupported_media_type"),
        _ => ("Error HTTP", "No se pudo procesar la solicitud.", "http.error")
    };
    var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
    await Results.Problem(
        statusCode: status,
        type: "about:blank",
        title: title,
        detail: detail,
        extensions: new Dictionary<string, object?> { ["code"] = code, ["traceId"] = traceId })
        .ExecuteAsync(httpContext);
});

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.MapPersonsEndpoints();
app.MapVisitsEndpoints();

app.Run();
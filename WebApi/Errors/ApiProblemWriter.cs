using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace WebApi.Errors;

public static class ApiProblemWriter
{
    public static async ValueTask WriteAsync(HttpContext context, int status, string? detail = null)
    {
        var problem = new ProblemDetails
        {
            Type = "about:blank",
            Status = status,
            Title = status switch
            {
                400 => "Solicitud incorrecta",
                404 => "Recurso no encontrado",
                405 => "Método no permitido",
                409 => "Conflicto",
                415 => "Tipo de contenido no admitido",
                500 => "Error interno del servidor",
                _ => "Error HTTP"
            },
            Detail = detail
        };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        context.Response.StatusCode = status;
        var service = context.RequestServices.GetRequiredService<IProblemDetailsService>();
        if (!await service.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem }))
            await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken: context.RequestAborted);
    }
}

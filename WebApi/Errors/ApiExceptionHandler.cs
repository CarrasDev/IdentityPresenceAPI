using System.Diagnostics;
using Application.Exceptions;
using Microsoft.AspNetCore.Diagnostics;

namespace WebApi.Errors;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var (status, detail) = exception switch
        {
            RequestValidationException => (400, "Los datos proporcionados no son válidos."),
            ResourceNotFoundException => (404, "No se encontró el recurso solicitado."),
            ConflictException => (409, "La operación entra en conflicto con el estado actual."),
            BadHttpRequestException bad when bad.StatusCode >= 400 && bad.StatusCode < 500 => (bad.StatusCode, "La solicitud no es válida."),
            _ => (500, "Se produjo un error interno. Utilice el identificador de seguimiento para solicitar asistencia.")
        };
        if (status == 500)
            logger.LogError(exception, "Error inesperado. TraceId: {TraceId}", Activity.Current?.Id ?? context.TraceIdentifier);
        await ApiProblemWriter.WriteAsync(context, status, detail);
        return true;
    }
}

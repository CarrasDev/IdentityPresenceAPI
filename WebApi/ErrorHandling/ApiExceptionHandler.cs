using Application.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using System.Diagnostics;

namespace WebApi.ErrorHandling
{
    public sealed class ApiExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<ApiExceptionHandler> _logger;

        public ApiExceptionHandler(ILogger<ApiExceptionHandler> logger)
        {
            _logger = logger;
        }

        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            var (status, title, detail, code) = exception switch
            {
                RequestValidationException validation => (StatusCodes.Status400BadRequest, "Solicitud no válida", "Los datos de la solicitud no son válidos.",
                    validation.Code is "person.invalid_data" or "visit.invalid_identifier" or "visit.invalid_exit_time" ? validation.Code : "request.invalid"),
                ResourceNotFoundException notFound => (StatusCodes.Status404NotFound, "Recurso no encontrado", "No se encontró el recurso solicitado.",
                    notFound.Code is "person.not_found" or "visit.not_found" ? notFound.Code : "resource.not_found"),
                ConflictException conflict => (StatusCodes.Status409Conflict, "Conflicto", "La solicitud entra en conflicto con el estado actual.",
                    conflict.Code is "person.code_conflict" or "visit.already_active" or "visit.already_closed" ? conflict.Code : "request.conflict"),
                _ => (StatusCodes.Status500InternalServerError, "Error interno", "Se produjo un error inesperado.", "server.unexpected")
            };

            var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
            if (status == StatusCodes.Status500InternalServerError)
            {
                _logger.LogError(exception, "Error inesperado al procesar la solicitud. TraceId: {TraceId}", traceId);
            }

            var result = Results.Problem(
                statusCode: status,
                type: "about:blank",
                title: title,
                detail: detail,
                extensions: new Dictionary<string, object?> { ["code"] = code, ["traceId"] = traceId });

            await result.ExecuteAsync(httpContext);
            return true;
        }
    }
}

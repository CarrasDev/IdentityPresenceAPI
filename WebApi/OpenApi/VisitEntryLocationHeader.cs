using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace WebApi.OpenApi;

public sealed class VisitEntryLocationHeader : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context) => AddHeader(operation);

    public static void AddHeader(OpenApiOperation operation)
    {
        if (operation.OperationId != "RegisterEntry")
            return;
        if (operation.Responses is null || !operation.Responses.TryGetValue("201", out var response) || response is not OpenApiResponse created)
            throw new InvalidOperationException("RegisterEntry is missing its 201 response.");

        created.Headers ??= new Dictionary<string, IOpenApiHeader>();
        created.Headers["Location"] = new OpenApiHeader
        {
            Description = "URI of the created visit.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uri-reference" }
        };
    }
}

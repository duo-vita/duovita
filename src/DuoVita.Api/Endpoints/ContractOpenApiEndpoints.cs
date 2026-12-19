using System.Text.Json;
using System.Text.Json.Nodes;
using DuoVita.Api.OpenApi;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace DuoVita.Api.Endpoints;

/// <summary>
/// Serves the OpenAPI documents. <c>/openapi/v1.json</c> and <c>/swagger/v1/swagger.json</c> are the
/// canonical, code-generated document (see <see cref="ContractOpenApiSetup"/>); the approved contract is
/// embedded read-only at <c>/openapi/v1/contract.json</c> for drift comparison only. The raw generator
/// output is available at <c>/openapi/v1/generated.json</c> for diagnostics.
/// </summary>
public static class ContractOpenApiEndpoints
{
    private const string ResourceName = "DuoVita.Api.Contracts.openapi.json";

    private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true };

    public static IEndpointRouteBuilder MapContractOpenApi(this IEndpointRouteBuilder app)
    {
        var contract = LoadContract();

        app.MapGet("/openapi/v1.json", async ([FromKeyedServices(ContractOpenApiSetup.DocumentName)] IOpenApiDocumentProvider provider, CancellationToken cancellationToken) =>
                Results.Text(await GenerateCanonicalDocumentAsync(provider, cancellationToken), "application/json"))
            .AllowAnonymous()
            .ExcludeFromDescription();

        app.MapGet("/swagger/v1/swagger.json", async ([FromKeyedServices(ContractOpenApiSetup.DocumentName)] IOpenApiDocumentProvider provider, CancellationToken cancellationToken) =>
                Results.Text(await GenerateCanonicalDocumentAsync(provider, cancellationToken), "application/json"))
            .AllowAnonymous()
            .ExcludeFromDescription();

        app.MapGet("/openapi/v1/contract.json", () => Results.Text(contract, "application/json"))
            .AllowAnonymous()
            .ExcludeFromDescription();

        return app;
    }

    /// <summary>
    /// Serializes the generated document as OpenAPI 3.0 and materializes one spec default the writer
    /// omits (<c>requestBody.required</c> is absent when false) so the document can be compared
    /// structurally with the approved contract, which spells the default out.
    /// </summary>
    private static async Task<string> GenerateCanonicalDocumentAsync(IOpenApiDocumentProvider provider, CancellationToken cancellationToken)
    {
        var document = await provider.GetOpenApiDocumentAsync(cancellationToken);
        using var writer = new StringWriter();
        document.SerializeAsV3(new OpenApiJsonWriter(writer));

        var node = JsonNode.Parse(writer.ToString()) as JsonObject
            ?? throw new InvalidOperationException("The generated OpenAPI document is not a JSON object.");

        if (node["paths"] is JsonObject paths)
        {
            foreach (var (_, pathNode) in paths)
            {
                if (pathNode is not JsonObject pathItem)
                {
                    continue;
                }

                MaterializeOptionalRequestBody(pathItem);
                foreach (var (_, operationNode) in pathItem)
                {
                    if (operationNode is JsonObject operation)
                    {
                        MaterializeOptionalRequestBody(operation);
                    }
                }
            }
        }

        return node.ToJsonString(PrettyJson);
    }

    private static void MaterializeOptionalRequestBody(JsonObject node)
    {
        if (node["requestBody"] is JsonObject requestBody && !requestBody.ContainsKey("required"))
        {
            requestBody["required"] = false;
        }
    }

    private static string LoadContract()
    {
        var assembly = typeof(ContractOpenApiEndpoints).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded OpenAPI contract {ResourceName} was not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using DuoVita.Contracts;
using DuoVita.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace DuoVita.Api.OpenApi;

/// <summary>
/// Configures the OpenAPI document that the API generates from its own endpoints and types, and aligns
/// its structure with the approved contract (contracts/openapi.json): schema ids, required-by-nullability,
/// integer/enum/constraint annotations, shared parameters and error responses, path-level parameters and
/// the SignalR payload component. Nothing in here reads the contract file: every value comes from code,
/// so the drift check against contracts/openapi.json stays meaningful.
/// </summary>
public static class ContractOpenApiSetup
{
    public const string DocumentName = "v1";
    public const string ProblemDetailsSchemaId = "ProblemDetails";

    public static IServiceCollection AddContractOpenApi(this IServiceCollection services)
    {
        services.AddOpenApi(Configure);
        return services;
    }

    public static void Configure(OpenApiOptions options)
    {
        options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0;
        options.ShouldInclude = description =>
            !string.Equals(description.RelativePath, "health", StringComparison.Ordinal);

        // The contract names the catalog item schema after the domain concept, not the view type.
        options.CreateSchemaReferenceId = jsonTypeInfo =>
            jsonTypeInfo.Type == typeof(CatalogItemView)
                ? ContractComponents.CatalogItem
                : OpenApiOptions.CreateDefaultSchemaReferenceId(jsonTypeInfo);

        options.AddSchemaTransformer<ContractSchemaTransformer>();
        options.AddOperationTransformer<ContractOperationTransformer>();
        options.AddDocumentTransformer<ContractDocumentTransformer>();
    }
}

/// <summary>Component names shared by the operation and document transformers.</summary>
internal static class ContractComponents
{
    public const string CatalogItem = "CatalogItem";
    public const string PurchaseStatus = "PurchaseStatus";
    public const string WorldIdParameter = "WorldId";
    public const string PurchaseIdParameter = "PurchaseId";
    public const string IdempotencyKeyParameter = "IdempotencyKey";
    public const string BadRequestResponse = "BadRequest";
    public const string UnauthorizedResponse = "Unauthorized";
    public const string ForbiddenResponse = "Forbidden";
    public const string NotFoundResponse = "NotFound";
    public const string ConflictResponse = "Conflict";
    public const string PayloadTooLargeResponse = "PayloadTooLarge";

    /// <summary>Registers the shared parameters, error responses and enum schema. Idempotent.</summary>
    public static OpenApiComponents Ensure(OpenApiDocument document)
    {
        var components = document.Components ??= new OpenApiComponents();
        components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        components.Parameters ??= new Dictionary<string, IOpenApiParameter>();
        components.Responses ??= new Dictionary<string, IOpenApiResponse>();

        components.Schemas.TryAdd(PurchaseStatus, new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Enum = Enum.GetNames<Domain.PurchaseStatus>()
                .Select(name => (JsonNode)JsonValue.Create(name.ToLowerInvariant())!)
                .ToList(),
        });

        components.Parameters.TryAdd(WorldIdParameter, new OpenApiParameter
        {
            Name = "worldId",
            In = ParameterLocation.Path,
            Required = true,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1, MaxLength = World.MaxWorldIdLength },
        });
        components.Parameters.TryAdd(PurchaseIdParameter, new OpenApiParameter
        {
            Name = "purchaseId",
            In = ParameterLocation.Path,
            Required = true,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
        });
        components.Parameters.TryAdd(IdempotencyKeyParameter, new OpenApiParameter
        {
            Name = "Idempotency-Key",
            In = ParameterLocation.Header,
            Required = true,
            Description = "Client-generated key (8-128 chars). Retries with the same key return the stored result without repeating the operation.",
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                MinLength = IdempotencyKey.MinLength,
                MaxLength = IdempotencyKey.MaxLength,
            },
        });

        components.Responses.TryAdd(BadRequestResponse, ProblemResponse(document, "Validation error"));
        components.Responses.TryAdd(UnauthorizedResponse, ProblemResponse(document, "Missing or invalid synthetic session"));
        components.Responses.TryAdd(ForbiddenResponse, ProblemResponse(document, "Authenticated but not allowed"));
        components.Responses.TryAdd(NotFoundResponse, ProblemResponse(document, "Unknown resource"));
        components.Responses.TryAdd(ConflictResponse, ProblemResponse(document, "State conflict"));
        components.Responses.TryAdd(PayloadTooLargeResponse, ProblemResponse(document, "Request body exceeds the endpoint limit"));

        // The scheme and the global requirement mirror the cookie every non-anonymous endpoint needs.
        components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        components.SecuritySchemes.TryAdd(CookieAuthScheme, new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Cookie,
            Name = DuoVita.Api.Auth.CookieAuthenticationSetup.CookieName,
            Description = "HttpOnly synthetic demo session cookie issued by /api/auth/login.",
        });
        return components;
    }

    public const string CookieAuthScheme = "cookieAuth";

    public static OpenApiSecurityRequirement CookieRequirement(OpenApiDocument document) =>
        new() { [new OpenApiSecuritySchemeReference(CookieAuthScheme, document, null)] = [] };

    private static OpenApiResponse ProblemResponse(OpenApiDocument document, string description) => new()
    {
        Description = description,
        Content = new Dictionary<string, OpenApiMediaType>
        {
            ["application/json"] = new OpenApiMediaType
            {
                Schema = new OpenApiSchemaReference(ContractOpenApiSetup.ProblemDetailsSchemaId, document, null),
            },
        },
    };

    public static bool IsPathParameter(OpenApiDocument document, string referenceId) =>
        document.Components?.Parameters is { } parameters
        && parameters.TryGetValue(referenceId, out var parameter)
        && parameter.In == ParameterLocation.Path;
}

/// <summary>Schemas for the problem details the API actually emits (ASP.NET ProblemDetails + traceId/errors).</summary>
internal static class ProblemDetailsSchema
{
    public static IDictionary<string, IOpenApiSchema> Properties { get; } =
        new Dictionary<string, IOpenApiSchema>
        {
            ["type"] = Nullable(JsonSchemaType.String),
            ["title"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" },
            ["detail"] = Nullable(JsonSchemaType.String),
            ["traceId"] = Nullable(JsonSchemaType.String),
            ["errors"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Object | JsonSchemaType.Null,
                AdditionalProperties = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    Items = new OpenApiSchema { Type = JsonSchemaType.String },
                },
            },
        };

    public static ISet<string> Required { get; } = new HashSet<string>(StringComparer.Ordinal) { "title", "status" };

    private static OpenApiSchema Nullable(JsonSchemaType type) => new() { Type = type | JsonSchemaType.Null };
}

/// <summary>
/// Schema-level alignment. Runs for every schema the generator creates from a contract type: collapses
/// number-or-string integers, derives required from nullability and applies enum/constraint annotations.
/// </summary>
public sealed class ContractSchemaTransformer : IOpenApiSchemaTransformer
{
    private static readonly NullabilityInfoContext Nullability = new();

    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        CollapseIntegerAnyOf(schema);

        if (context.JsonPropertyInfo is { } property)
        {
            var declaringType = (property.AttributeProvider as PropertyInfo)?.DeclaringType ?? context.JsonTypeInfo.Type;
            ApplyPropertyRules(schema, declaringType, property.Name);
            return Task.CompletedTask;
        }

        ApplyTypeRules(schema, context.JsonTypeInfo, context.Document!);
        return Task.CompletedTask;
    }

    /// <summary>
    /// The generator emits integers as anyOf[integer, string] (JSON number-or-string reading). The
    /// contract documents plain integers with the CLR width; nullable integers keep nullable: true.
    /// </summary>
    private static void CollapseIntegerAnyOf(OpenApiSchema schema)
    {
        // Minimal API defaults read numbers from strings, so the exporter marks integers as
        // integer-or-string: a JsonSchemaType flags union that serializes as anyOf[integer, string].
        if (schema.Type is { } union
            && union.HasFlag(JsonSchemaType.Integer)
            && union.HasFlag(JsonSchemaType.String)
            && schema.Format is "int32" or "int64")
        {
            schema.Type = union.HasFlag(JsonSchemaType.Null)
                ? JsonSchemaType.Integer | JsonSchemaType.Null
                : JsonSchemaType.Integer;
            schema.Pattern = null;
            schema.AnyOf = null;
            return;
        }

        if (schema.AnyOf is not { Count: > 1 } || schema.Format is not ("int32" or "int64"))
        {
            return;
        }

        var hasInteger = false;
        var hasString = false;
        var hasNull = schema.Type is { } type && type.HasFlag(JsonSchemaType.Null);
        foreach (var item in schema.AnyOf)
        {
            if (item.Type is { } itemType)
            {
                hasInteger |= itemType.HasFlag(JsonSchemaType.Integer);
                hasString |= itemType.HasFlag(JsonSchemaType.String);
                hasNull |= itemType.HasFlag(JsonSchemaType.Null);
            }

            hasNull |= item.Enum is { Count: 1 } && item.Enum[0] is null;
        }

        if (!hasInteger || !hasString)
        {
            return;
        }

        schema.Type = hasNull ? JsonSchemaType.Integer | JsonSchemaType.Null : JsonSchemaType.Integer;
        schema.AnyOf = null;
        schema.Pattern = null;
    }

    private static void ApplyTypeRules(OpenApiSchema schema, JsonTypeInfo typeInfo, OpenApiDocument document)
    {
        var type = typeInfo.Type;
        if (type == typeof(ProblemDetails))
        {
            schema.Type = JsonSchemaType.Object;
            schema.AllOf = null;
            schema.AnyOf = null;
            schema.OneOf = null;
            schema.Properties = new Dictionary<string, IOpenApiSchema>(ProblemDetailsSchema.Properties);
            schema.Required = new HashSet<string>(ProblemDetailsSchema.Required, StringComparer.Ordinal);
            return;
        }

        if (type == typeof(ConfirmPurchaseRequest))
        {
            schema.Type = JsonSchemaType.Object;
            schema.Properties = null;
            schema.Required = null;
            schema.AdditionalPropertiesAllowed = false;
            return;
        }

        if (schema.Properties is null)
        {
            return;
        }

        // Positional records make every constructor parameter "required" for the generator; the contract
        // marks a property required only when it is non-nullable.
        schema.Required = RequiredByNullability(typeInfo);

        // Component references cannot be created here: the generator resolves and componentizes
        // schemas after the schema transformers run (see ContractDocumentTransformer).
        foreach (var (name, propertySchema) in schema.Properties.ToList())
        {
            if (propertySchema is OpenApiSchema propertyValue)
            {
                ApplyPropertyRules(propertyValue, type, name);
            }
        }
    }

    private static HashSet<string>? RequiredByNullability(JsonTypeInfo typeInfo)
    {
        HashSet<string>? required = null;
        foreach (var property in typeInfo.Properties)
        {
            if (property.AttributeProvider is PropertyInfo propertyInfo
                && Nullability.Create(propertyInfo).ReadState == NullabilityState.NotNull)
            {
                (required ??= new HashSet<string>(StringComparer.Ordinal)).Add(property.Name);
            }
        }

        return required;
    }

    /// <summary>Value constraints and enums that the runtime (validators, domain rules) enforces.</summary>
    private static void ApplyPropertyRules(OpenApiSchema schema, Type declaringType, string name)
    {
        if (declaringType == typeof(SignalRWorldEvent))
        {
            switch (name)
            {
                case "type":
                    schema.Enum = EnumValues(SignalRWorldEventTypes.All);
                    break;

            }

            return;
        }

        if (declaringType == typeof(HealthView))
        {
            switch (name)
            {
                case "status":
                    schema.Enum = EnumValues(HealthValues.Statuses);
                    break;
                case "database":
                case "orleans":
                    schema.Enum = EnumValues(HealthValues.Dependencies);
                    break;
            }

            return;
        }

        if (declaringType == typeof(WorldView))
        {
            switch (name)
            {
                case "version":
                    schema.Minimum = "1";
                    break;
                case "budget":
                    schema.Minimum = "0";
                    break;
                case "currency":
                    schema.Enum = EnumValues([World.DefaultCurrency]);
                    break;
                case "participants":
                    schema.MinItems = World.MinParticipants;
                    schema.MaxItems = World.MaxParticipants;
                    break;
            }

            return;
        }

        if (declaringType == typeof(PurchaseView))
        {
            switch (name)
            {
                case "quantity":
                    schema.Minimum = "1";
                    break;
                case "unitCost":
                case "totalCost":
                    schema.Minimum = "1";
                    break;
                case "note":
                    schema.MaxLength = World.MaxNoteLength;
                    break;
                case "version":
                    schema.Minimum = "1";
                    break;
            }

            return;
        }

        if (declaringType == typeof(ProposePurchaseRequest))
        {
            switch (name)
            {
                case "itemId":
                    schema.MinLength = 1;
                    schema.MaxLength = World.MaxWorldIdLength;
                    break;
                case "quantity":
                    schema.Minimum = "1";
                    schema.Maximum = World.MaxQuantity.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "note":
                    schema.MaxLength = World.MaxNoteLength;
                    break;
            }

            return;
        }

        if (declaringType == typeof(CatalogItemView) && name == "cost")
        {
            schema.Minimum = "1";
            return;
        }

        if (declaringType == typeof(InventoryItemView) && name == "quantity")
        {
            schema.Minimum = "0";
            return;
        }

        if (declaringType == typeof(LoginRequest) && name == "userName")
        {
            schema.MinLength = 1;
            schema.MaxLength = 32;
        }
    }

    private static List<JsonNode> EnumValues(IReadOnlyList<string> values) =>
        values.Select(value => (JsonNode)JsonValue.Create(value)!).ToList();
}

/// <summary>
/// Operation-level alignment: shared parameter references, shared ProblemDetails responses and the
/// optional confirmation body.
/// </summary>
public sealed class ContractOperationTransformer : IOpenApiOperationTransformer
{
    private static readonly Dictionary<(string Name, ParameterLocation Location), string> ParameterComponents = new()
    {
        [("worldId", ParameterLocation.Path)] = ContractComponents.WorldIdParameter,
        [("purchaseId", ParameterLocation.Path)] = ContractComponents.PurchaseIdParameter,
        [("Idempotency-Key", ParameterLocation.Header)] = ContractComponents.IdempotencyKeyParameter,
    };

    private static readonly Dictionary<int, string> ProblemResponses = new()
    {
        [StatusCodes.Status400BadRequest] = ContractComponents.BadRequestResponse,
        [StatusCodes.Status401Unauthorized] = ContractComponents.UnauthorizedResponse,
        [StatusCodes.Status403Forbidden] = ContractComponents.ForbiddenResponse,
        [StatusCodes.Status404NotFound] = ContractComponents.NotFoundResponse,
        [StatusCodes.Status409Conflict] = ContractComponents.ConflictResponse,
        [StatusCodes.Status413PayloadTooLarge] = ContractComponents.PayloadTooLargeResponse,
    };

    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var document = context.Document!;
        ContractComponents.Ensure(document);

        // Endpoints that opt out of authentication say so explicitly, like the contract does.
        operation.Security = context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any()
            ? []
            : null;

        if (operation.Parameters is { Count: > 0 })
        {
            var parameters = new List<IOpenApiParameter>(operation.Parameters.Count);
            foreach (var parameter in operation.Parameters)
            {
                if (parameter is OpenApiParameter value
                    && value.Name is { } name
                    && value.In is { } location
                    && ParameterComponents.TryGetValue((name, location), out var component))
                {
                    parameters.Add(new OpenApiParameterReference(component, document, null));
                }
                else
                {
                    parameters.Add(parameter);
                }
            }

            operation.Parameters = parameters;
        }

        if (operation.Responses is not { } responses)
        {
            return Task.CompletedTask;
        }

        if (operation.RequestBody is not null)
        {
            responses.TryAdd(
                StatusCodes.Status413PayloadTooLarge.ToString(CultureInfo.InvariantCulture),
                new OpenApiResponseReference(ContractComponents.PayloadTooLargeResponse, document, null));
        }

        foreach (var statusCode in responses.Keys.ToList())
        {
            if (!int.TryParse(statusCode, out var code)
                || !ProblemResponses.TryGetValue(code, out var component)
                || responses[statusCode] is not { Content: { } content }
                || content["application/json"]?.Schema is not OpenApiSchemaReference { Reference.Id: ContractOpenApiSetup.ProblemDetailsSchemaId })
            {
                continue;
            }

            responses[statusCode] = new OpenApiResponseReference(component, document, null);
        }

        // Optional JSON bodies (the confirmation carries no fields): document the component reference
        // and make the optional-ness explicit.
        if (operation.RequestBody is OpenApiRequestBody { Content: { } bodyContent } requestBody
            && bodyContent["application/json"] is { } media
            && context.Description.ParameterDescriptions.Any(description => description.Type == typeof(ConfirmPurchaseRequest)))
        {
            media.Schema = new OpenApiSchemaReference(nameof(ConfirmPurchaseRequest), document, null);
            requestBody.Required = false;
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Document-level alignment: registers components that no REST endpoint references (the SignalR payload),
/// uses a relative server URL and hoists parameters to the path level like the contract does.
/// </summary>
public sealed class ContractDocumentTransformer : IOpenApiDocumentTransformer
{
    public async Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var components = ContractComponents.Ensure(document);

        // Hub payloads are not REST endpoints; generate their component from the record so property
        // changes are detected by the drift check like any other type.
        // The context returns the unresolved schema without registering it, so register it here.
        (components.Schemas ??= new Dictionary<string, IOpenApiSchema>())
            .TryAdd(nameof(SignalRWorldEvent), await context.GetOrCreateSchemaAsync(typeof(SignalRWorldEvent), null, cancellationToken));

        // The generator componentizes schemas only after the schema transformers have run, so shared
        // enum/reference shapes are wired in here, on the fully resolved components.
        ReplaceProperty(components, nameof(PurchaseView), "status",
            () => new OpenApiSchemaReference(ContractComponents.PurchaseStatus, document, null));
        ReplaceProperty(components, nameof(SignalRWorldEvent), "budget",
            () => new OpenApiSchema { Type = JsonSchemaType.Integer | JsonSchemaType.Null, Format = "int64" });
        ReplaceProperty(components, nameof(SignalRWorldEvent), "purchase",
            () => new OpenApiSchema
            {
                Type = JsonSchemaType.Null,
                AllOf = [new OpenApiSchemaReference(nameof(PurchaseView), document, null)],
            });

        document.Servers = [new OpenApiServer { Url = "/" }];
        document.Security = [ContractComponents.CookieRequirement(document)];
        HoistPathParameters(document);
    }

    private static void ReplaceProperty(OpenApiComponents components, string schemaId, string property, Func<IOpenApiSchema> replacement)
    {
        if (components.Schemas is { } schemas
            && schemas.TryGetValue(schemaId, out var schema)
            && schema is OpenApiSchema { Properties: { } properties }
            && properties.ContainsKey(property))
        {
            properties[property] = replacement();
        }
    }

    /// <summary>
    /// Parameters shared by every operation of a path (and, for single-operation paths, all of them)
    /// are declared once at the path level, as in the contract.
    /// </summary>
    private static void HoistPathParameters(OpenApiDocument document)
    {
        foreach (var (_, item) in document.Paths)
        {
            if (item.Operations is not { Count: > 0 } operations)
            {
                continue;
            }

            var singleOperation = operations.Count == 1;
            List<string>? common = null;
            foreach (var operation in operations.Values)
            {
                var candidates = (operation.Parameters ?? [])
                    .OfType<OpenApiParameterReference>()
                    .Select(reference => reference.Reference.Id)
                    .OfType<string>()
                    .Where(referenceId => singleOperation || ContractComponents.IsPathParameter(document, referenceId))
                    .ToList();
                common = common is null ? candidates : common.Where(candidates.Contains).ToList();
            }

            if (common is not { Count: > 0 })
            {
                continue;
            }

            var hoisted = common
                .Select(referenceId => (IOpenApiParameter)new OpenApiParameterReference(referenceId, document, null))
                .ToList();
            if (item is OpenApiPathItem pathItem)
            {
                pathItem.Parameters = hoisted;
            }
            else if (item.Parameters is { } existing)
            {
                existing.Clear();
                foreach (var parameter in hoisted)
                {
                    existing.Add(parameter);
                }
            }

            foreach (var operation in operations.Values)
            {
                var remaining = (operation.Parameters ?? [])
                    .Where(parameter => parameter is not OpenApiParameterReference reference
                        || reference.Reference.Id is not { } referenceId
                        || !common.Contains(referenceId))
                    .ToList();
                operation.Parameters = remaining.Count == 0 ? null : remaining;
            }
        }
    }
}

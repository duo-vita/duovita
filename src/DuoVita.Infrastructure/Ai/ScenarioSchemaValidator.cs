using System.Reflection;
using System.Text.Json;
using DuoVita.Application;
using Json.Schema;

namespace DuoVita.Infrastructure.Ai;

/// <summary>Validates scenario JSON against the checked-in JSON Schema before any AI or persistence call.</summary>
public sealed class ScenarioSchemaValidator : IScenarioSchemaValidator
{
    private static readonly Lazy<JsonSchema> Schema = new(LoadSchema);

    public Task<ScenarioValidationResult> ValidateAsync(string scenarioJson, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            using var document = JsonDocument.Parse(scenarioJson);
            var results = Schema.Value.Evaluate(document.RootElement, new EvaluationOptions
            {
                OutputFormat = OutputFormat.List,
                RequireFormatValidation = true,
            });

            var errors = (results.Details ?? [])
                .Where(detail => !detail.IsValid && (detail.Errors?.Count ?? 0) > 0)
                .SelectMany(detail => (detail.Errors ?? []).Values)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            return Task.FromResult(new ScenarioValidationResult(results.IsValid, errors));
        }
        catch (JsonException exception)
        {
            return Task.FromResult(new ScenarioValidationResult(
                false,
                [$"Scenario is not valid JSON: {exception.Message}"]));
        }
    }

    private static JsonSchema LoadSchema()
    {
        var assembly = typeof(ScenarioSchemaValidator).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith("ScenarioSchema.json", StringComparison.Ordinal));

        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource {resourceName} was not found.");
        using var reader = new StreamReader(stream);
        return JsonSchema.FromText(reader.ReadToEnd());
    }
}

namespace DuoVita.Application;

/// <summary>Provider-independent prompt. No real user data; synthetic scenario text only.</summary>
public sealed record AiPrompt(string SystemInstructions, string UserPrompt);

public sealed record AiCompletion(
    string Text,
    string ModelId,
    long InputTokenCount,
    long OutputTokenCount);

/// <summary>Microsoft.Extensions.AI abstraction port. Infrastructure supplies the adapter and deterministic mock.</summary>
public interface ILifeAgent
{
    Task<AiCompletion> CompleteAsync(AiPrompt prompt, CancellationToken cancellationToken);
}

public sealed record TranslationResult(
    string OriginalText,
    string TranslatedText,
    string TargetLocale,
    string ModelId);

/// <summary>Translation is opt-in and provider-agnostic; the original text is always preserved.</summary>
public interface ITranslationService
{
    Task<TranslationResult> TranslateAsync(
        string text,
        string targetLocale,
        CancellationToken cancellationToken);
}

public sealed record ScenarioValidationResult(bool IsValid, IReadOnlyList<string> Errors);

/// <summary>Validates scenario documents against the checked-in JSON Schema before any AI call.</summary>
public interface IScenarioSchemaValidator
{
    Task<ScenarioValidationResult> ValidateAsync(string scenarioJson, CancellationToken cancellationToken);
}

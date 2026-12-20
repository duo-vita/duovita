using DuoVita.Application;
using Microsoft.Extensions.Options;

namespace DuoVita.Infrastructure.Ai;

/// <summary>Provider-agnostic translation. The original text is always preserved; only ru/en are valid targets.</summary>
public sealed class AiTranslationService(ILifeAgent lifeAgent, IOptions<AiOptions> aiOptions) : ITranslationService
{
    private static readonly HashSet<string> SupportedLocales = new(StringComparer.Ordinal) { "ru", "en" };

    public async Task<TranslationResult> TranslateAsync(
        string text,
        string targetLocale,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new Domain.DomainException(Domain.DomainErrorCode.Validation, "Text is required.");
        }

        if (!SupportedLocales.Contains(targetLocale))
        {
            throw new Domain.DomainException(Domain.DomainErrorCode.Validation, "Locale must be ru or en.");
        }

        if (text.Length > aiOptions.Value.MaxInputCharacters)
        {
            throw new Domain.DomainException(
                Domain.DomainErrorCode.Validation,
                $"Text exceeds the {aiOptions.Value.MaxInputCharacters}-character synthetic limit.");
        }

        var prompt = new AiPrompt(
            "You are a deterministic synthetic translation adapter for a demo. Never invent facts and never output personal data.",
            $"Translate the following synthetic text to {targetLocale}. Return only the translation.\nText: {text}");

        var completion = await lifeAgent.CompleteAsync(prompt, cancellationToken);
        return new TranslationResult(text, completion.Text, targetLocale, completion.ModelId);
    }
}

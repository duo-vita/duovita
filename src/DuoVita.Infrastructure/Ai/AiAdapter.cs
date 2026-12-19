using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DuoVita.Application;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace DuoVita.Infrastructure.Ai;

/// <summary>
/// Deterministic offline chat client. It never makes a network call and produces stable output for
/// the same prompt, so tests and CI cannot depend on an external provider.
/// </summary>
public sealed class DeterministicMockChatClient(string modelId = "duovita-mock") : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var text = string.Join("\n", messages.Select(message => message.Text));
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, BuildResponse(text)))
        {
            ModelId = modelId,
            Usage = new UsageDetails
            {
                InputTokenCount = Math.Max(1, text.Length / 4),
                OutputTokenCount = Math.Max(1, BuildResponse(text).Length / 4),
            },
        };

        return Task.FromResult(response);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The deterministic mock does not stream.");

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType == typeof(IChatClient) ? this : null;

    public void Dispose()
    {
    }

    internal static string BuildResponse(string prompt)
    {
        if (prompt.Contains("Translate the following synthetic text to ru", StringComparison.Ordinal))
        {
            return "[ru] " + ExtractText(prompt);
        }

        if (prompt.Contains("Translate the following synthetic text to en", StringComparison.Ordinal))
        {
            return "[en] " + ExtractText(prompt);
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(prompt)))[..12].ToLowerInvariant();
        return $"mock-response:{hash}";
    }

    private static string ExtractText(string prompt)
    {
        var marker = prompt.LastIndexOf("Text:", StringComparison.Ordinal);
        return marker < 0 ? prompt : prompt[(marker + "Text:".Length)..].Trim();
    }
}

/// <summary>Microsoft.Extensions.AI adapter with timeout, input limits, output token limits and cancellation.</summary>
public sealed class MicrosoftExtensionsAiLifeAgent(
    IChatClient chatClient,
    Microsoft.Extensions.Options.IOptions<AiOptions> aiOptions,
    Microsoft.Extensions.Logging.ILogger<MicrosoftExtensionsAiLifeAgent> logger) : ILifeAgent
{
    public async Task<AiCompletion> CompleteAsync(AiPrompt prompt, CancellationToken cancellationToken)
    {
        var options = aiOptions.Value;
        if (string.IsNullOrWhiteSpace(prompt.UserPrompt))
        {
            throw new Domain.DomainException(Domain.DomainErrorCode.Validation, "Prompt is required.");
        }

        if (prompt.UserPrompt.Length > options.MaxInputCharacters)
        {
            throw new Domain.DomainException(
                Domain.DomainErrorCode.Validation,
                $"Prompt exceeds the {options.MaxInputCharacters}-character synthetic limit.");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.TimeoutSeconds)));

        try
        {
            var response = await chatClient.GetResponseAsync(
                [
                    new ChatMessage(ChatRole.System, prompt.SystemInstructions),
                    new ChatMessage(ChatRole.User, prompt.UserPrompt),
                ],
                new ChatOptions
                {
                    MaxOutputTokens = options.MaxOutputTokens,
                    Temperature = 0f,
                },
                linked.Token);

            var text = response.Text ?? string.Empty;
            return new AiCompletion(
                text,
                response.ModelId ?? options.DefaultModelId,
                response.Usage?.InputTokenCount ?? 0,
                response.Usage?.OutputTokenCount ?? 0);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("AI request timed out after {TimeoutSeconds}s", options.TimeoutSeconds);
            throw new Domain.DomainException(
                Domain.DomainErrorCode.Conflict,
                "The AI provider timed out; the synthetic request was cancelled.");
        }
    }
}

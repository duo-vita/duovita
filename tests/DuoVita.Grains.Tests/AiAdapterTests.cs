using System.Diagnostics;
using DuoVita.Application;
using DuoVita.Domain;
using DuoVita.Infrastructure.Ai;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// AI adapter (T006) tests. Only synthetic data, only the deterministic in-process mock or a test
/// stub: no network, no external provider, no secrets.
/// </summary>
public sealed class AiAdapterTests
{
    private const string ValidScenario = """
        {
          "scenarioId": "shared-groceries",
          "title": "Groceries run",
          "locale": "ru",
          "steps": [
            { "stepId": "propose", "text": "Alice proposes the groceries." },
            { "stepId": "confirm", "text": "Bob confirms the purchase." }
          ]
        }
        """;

    [Fact]
    public async Task DeterministicMock_IsStableForTheSamePromptAndReportsUsage()
    {
        var client = new DeterministicMockChatClient("duovita-mock");
        var messages = new[] { new ChatMessage(ChatRole.User, "Synthetic prompt") };

        var first = await client.GetResponseAsync(messages);
        var second = await client.GetResponseAsync(messages);

        Assert.Equal(first.Text, second.Text);
        Assert.Equal("duovita-mock", first.ModelId);
        Assert.StartsWith("mock-response:", first.Text, StringComparison.Ordinal);
        Assert.True(first.Usage?.InputTokenCount > 0);
        Assert.True(first.Usage?.OutputTokenCount > 0);
    }

    [Fact]
    public async Task Adapter_RejectsBlankAndOversizedPrompts_WithoutCallingTheProvider()
    {
        var stub = new RecordingChatClient((_, _) => Task.FromResult("unused"));
        var agent = CreateAgent(stub, new AiOptions { MaxInputCharacters = 16, TimeoutSeconds = 2 });

        var blank = await Assert.ThrowsAsync<DomainException>(() =>
            agent.CompleteAsync(new AiPrompt("system", "   "), CancellationToken.None));
        Assert.Equal(DomainErrorCode.Validation, blank.Code);

        var oversized = await Assert.ThrowsAsync<DomainException>(() =>
            agent.CompleteAsync(new AiPrompt("system", new string('x', 17)), CancellationToken.None));
        Assert.Equal(DomainErrorCode.Validation, oversized.Code);
        Assert.Equal(0, stub.Calls);
    }

    [Fact]
    public async Task Adapter_TimeoutCancelsTheProviderCallAndReportsConflict()
    {
        var stub = new RecordingChatClient(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return "never";
        });
        var agent = CreateAgent(stub, new AiOptions { TimeoutSeconds = 1 });
        var stopwatch = Stopwatch.StartNew();

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            agent.CompleteAsync(new AiPrompt("system", "Synthetic prompt"), CancellationToken.None));

        stopwatch.Stop();
        Assert.Equal(DomainErrorCode.Conflict, exception.Code);
        Assert.Contains("timed out", exception.Message, StringComparison.Ordinal);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Timeout took {stopwatch.Elapsed}.");
        Assert.Equal(1, stub.Calls);
    }

    [Fact]
    public async Task Adapter_CallerCancellationPropagatesAsCancellation()
    {
        var stub = new RecordingChatClient(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return "never";
        });
        var agent = CreateAgent(stub, new AiOptions { TimeoutSeconds = 30 });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            agent.CompleteAsync(new AiPrompt("system", "Synthetic prompt"), cancellation.Token));
    }

    [Fact]
    public async Task Adapter_PassesLimitsToTheProviderAndReturnsModelAndUsage()
    {
        ChatOptions? capturedOptions = null;
        var stub = new RecordingChatClient((options, _) =>
        {
            capturedOptions = options;
            return Task.FromResult("provider-text");
        });
        var agent = CreateAgent(stub, new AiOptions { MaxOutputTokens = 128, TimeoutSeconds = 2 });

        var completion = await agent.CompleteAsync(new AiPrompt("system", "Synthetic prompt"), CancellationToken.None);

        Assert.Equal("provider-text", completion.Text);
        Assert.Equal("stub-model", completion.ModelId);
        Assert.Equal(3, completion.InputTokenCount);
        Assert.Equal(2, completion.OutputTokenCount);
        Assert.NotNull(capturedOptions);
        Assert.Equal(128, capturedOptions.MaxOutputTokens);
        Assert.Equal(0f, capturedOptions.Temperature);
    }

    [Fact]
    public async Task Translation_PreservesTheOriginalAndRejectsUnsupportedLocales()
    {
        var agent = CreateAgent(new DeterministicMockChatClient(), new AiOptions());
        var translation = new AiTranslationService(agent, Options.Create(new AiOptions()));

        var result = await translation.TranslateAsync("Groceries run", "ru", CancellationToken.None);

        Assert.Equal("Groceries run", result.OriginalText);
        Assert.Equal("[ru] Groceries run", result.TranslatedText);
        Assert.Equal("ru", result.TargetLocale);
        Assert.Equal("duovita-mock", result.ModelId);

        var unsupported = await Assert.ThrowsAsync<DomainException>(() =>
            translation.TranslateAsync("Groceries run", "de", CancellationToken.None));
        Assert.Equal(DomainErrorCode.Validation, unsupported.Code);

        var blank = await Assert.ThrowsAsync<DomainException>(() =>
            translation.TranslateAsync(" ", "ru", CancellationToken.None));
        Assert.Equal(DomainErrorCode.Validation, blank.Code);
    }

    [Fact]
    public async Task ScenarioSchema_AcceptsValidScenario_AndRejectsInvalidOrMalformedDocuments()
    {
        var validator = new ScenarioSchemaValidator();

        var valid = await validator.ValidateAsync(ValidScenario, CancellationToken.None);
        Assert.True(valid.IsValid);
        Assert.Empty(valid.Errors);

        var invalid = await validator.ValidateAsync(
            """
            {
              "scenarioId": "Bad Id",
              "locale": "de",
              "steps": [],
              "unexpected": true
            }
            """,
            CancellationToken.None);
        Assert.False(invalid.IsValid);
        Assert.NotEmpty(invalid.Errors);

        var malformed = await validator.ValidateAsync("{ not json", CancellationToken.None);
        Assert.False(malformed.IsValid);
        Assert.Single(malformed.Errors, error => error.Contains("not valid JSON", StringComparison.Ordinal));
    }

    private static MicrosoftExtensionsAiLifeAgent CreateAgent(IChatClient client, AiOptions options) =>
        new(client, Options.Create(options), NullLogger<MicrosoftExtensionsAiLifeAgent>.Instance);

    /// <summary>Stub provider: records calls and options, never touches the network.</summary>
    private sealed class RecordingChatClient(Func<ChatOptions?, CancellationToken, Task<string>> respond) : IChatClient
    {
        private int _calls;

        public int Calls => _calls;

        public async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);
            var text = await respond(options, cancellationToken);
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, text))
            {
                ModelId = "stub-model",
                Usage = new UsageDetails { InputTokenCount = 3, OutputTokenCount = 2 },
            };
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceType == typeof(IChatClient) ? this : null;

        public void Dispose()
        {
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;


using System.Text.Json;
using System.Text.Json.Nodes;
using DuoVita.Contracts;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

public sealed class ApiIntegrationTests : IClassFixture<ApiFixture>
{
    private const string WorldId = "demo-world-1";

    private readonly ApiFixture _fixture;

    public ApiIntegrationTests(ApiFixture fixture)
    {
        _fixture = fixture;
    }

    private async Task<HttpClient> LoginAsync(string userName)
    {
        var client = _fixture.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return client;
    }

    private static async Task<HttpResponseMessage> PostJsonAsync<TValue>(
        HttpClient client,
        string uri,
        TValue value,
        string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = JsonContent.Create(value),
        };
        if (idempotencyKey is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        return await client.SendAsync(request);
    }

    private static async Task<WorldView> GetWorldAsync(HttpClient client)
    {
        var world = await client.GetFromJsonAsync<WorldView>($"/api/worlds/{WorldId}");
        Assert.NotNull(world);
        return world;
    }

    [Fact]
    public async Task CatalogReturnsTheThreeSyntheticItems()
    {
        using var client = _fixture.CreateClient();

        var catalog = await client.GetFromJsonAsync<CatalogResponse>("/api/catalog");

        Assert.NotNull(catalog);
        Assert.Equal(3, catalog.Items.Count);
        Assert.Contains(catalog.Items, item => item.ItemId == "groceries" && item.Cost == 80);
        Assert.Contains(catalog.Items, item => item.ItemId == "flowers" && item.Cost == 120);
        Assert.Contains(catalog.Items, item => item.ItemId == "board-game" && item.Cost == 150);
    }

    [Fact]
    public async Task HealthEndpointsReportOk()
    {
        using var client = _fixture.CreateClient();

        using var aggregate = await client.GetAsync("/api/health");
        using var live = await client.GetAsync("/api/health/live");
        using var ready = await client.GetAsync("/api/health/ready");
        using var rootAlias = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, aggregate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal(HttpStatusCode.OK, rootAlias.StatusCode);

        var view = await aggregate.Content.ReadFromJsonAsync<HealthView>();
        Assert.NotNull(view);
        Assert.Equal("ok", view.Status);
        Assert.Equal("ok", view.Database);
        Assert.Equal("ok", view.Orleans);
    }

    [Fact]
    public async Task AnonymousCannotReadWorlds()
    {
        using var client = _fixture.CreateClient();

        using var response = await client.GetAsync("/api/worlds");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task LoginUnknownUserReturns401ProblemDetails()
    {
        using var client = _fixture.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("nobody"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task LoginSetsCookieAndMeReturnsSession()
    {
        using var anonymous = _fixture.CreateClient();
        using var meAnonymous = await anonymous.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, meAnonymous.StatusCode);

        using var alice = await LoginAsync("alice");
        var me = await alice.GetFromJsonAsync<SessionInfo>("/api/auth/me");

        Assert.NotNull(me);
        Assert.Equal("alice", me.UserName);
        Assert.True(me.IsAuthenticated);
        Assert.Contains("participant", me.Roles);
    }

    [Fact]
    public async Task AliceReadsHerWorld()
    {
        using var alice = await LoginAsync("alice");

        var world = await GetWorldAsync(alice);

        Assert.Equal(WorldId, world.WorldId);
        Assert.True(world.Budget >= 0);
        Assert.Equal("DV", world.Currency);
        Assert.True(world.Version >= 1);
        Assert.Equal(2, world.Participants.Count);
    }

    [Fact]
    public async Task MalloryCannotReadWorld()
    {
        using var mallory = await LoginAsync("mallory");

        using var response = await mallory.GetAsync($"/api/worlds/{WorldId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task MalloryCannotPropose()
    {
        using var mallory = await LoginAsync("mallory");

        using var response = await PostJsonAsync(
            mallory,
            $"/api/worlds/{WorldId}/purchases",
            new ProposePurchaseRequest("flowers", 1, null),
            "mallory-propose-0001");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdminReadsAllWorldsButCannotPropose()
    {
        using var admin = await LoginAsync("admin");

        var worlds = await admin.GetFromJsonAsync<IReadOnlyList<AdminWorldView>>("/api/admin/worlds");
        Assert.NotNull(worlds);
        Assert.Contains(worlds, world => world.WorldId == WorldId);

        using var propose = await PostJsonAsync(
            admin,
            $"/api/worlds/{WorldId}/purchases",
            new ProposePurchaseRequest("flowers", 1, null),
            "admin-propose-0001");

        Assert.Equal(HttpStatusCode.Forbidden, propose.StatusCode);
    }

    [Fact]
    public async Task NonAdminCannotReadAdminWorlds()
    {
        using var alice = await LoginAsync("alice");

        using var response = await alice.GetAsync("/api/admin/worlds");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ProposeAndConfirmDebitsExactlyOnce()
    {
        using var alice = await LoginAsync("alice");
        using var bob = await LoginAsync("bob");
        var initial = await GetWorldAsync(alice);
        var initialFlowers = initial.Inventory.FirstOrDefault(item => item.ItemId == "flowers")?.Quantity ?? 0;

        using var proposalResponse = await PostJsonAsync(
            alice,
            $"/api/worlds/{WorldId}/purchases",
            new ProposePurchaseRequest("flowers", 2, "anniversary"),
            "propose-key-0001");
        Assert.Equal(HttpStatusCode.Created, proposalResponse.StatusCode);
        var proposal = await proposalResponse.Content.ReadFromJsonAsync<PurchaseView>();
        Assert.NotNull(proposal);
        Assert.Equal("proposed", proposal.Status);
        Assert.Equal(240, proposal.TotalCost);

        var afterProposal = await GetWorldAsync(alice);
        Assert.Equal(initial.Budget, afterProposal.Budget);
        Assert.Equal(initial.Inventory.Count, afterProposal.Inventory.Count);

        using var confirmResponse = await PostJsonAsync(
            bob,
            $"/api/worlds/{WorldId}/purchases/{proposal.PurchaseId}/confirm",
            new ConfirmPurchaseRequest(),
            "confirm-key-0001");
        Assert.Equal(HttpStatusCode.OK, confirmResponse.StatusCode);
        var confirmed = await confirmResponse.Content.ReadFromJsonAsync<PurchaseView>();
        Assert.NotNull(confirmed);
        Assert.Equal("confirmed", confirmed.Status);
        Assert.Equal("bob", confirmed.ConfirmedBy);

        var afterConfirm = await GetWorldAsync(bob);
        Assert.Equal(initial.Budget - 240, afterConfirm.Budget);
        Assert.Equal(initialFlowers + 2, afterConfirm.Inventory.Single(item => item.ItemId == "flowers").Quantity);

        using var retryResponse = await PostJsonAsync(
            bob,
            $"/api/worlds/{WorldId}/purchases/{proposal.PurchaseId}/confirm",
            new ConfirmPurchaseRequest(),
            "confirm-key-0001");
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        var retry = await retryResponse.Content.ReadFromJsonAsync<PurchaseView>();
        Assert.Equal(proposal.PurchaseId, retry!.PurchaseId);

        using var secondKeyResponse = await PostJsonAsync(
            bob,
            $"/api/worlds/{WorldId}/purchases/{proposal.PurchaseId}/confirm",
            new ConfirmPurchaseRequest(),
            "confirm-key-0002");
        Assert.Equal(HttpStatusCode.Conflict, secondKeyResponse.StatusCode);

        Assert.Equal(initial.Budget - 240, (await GetWorldAsync(bob)).Budget);
    }

    [Fact]
    public async Task ProposerCannotConfirmOwnProposal()
    {
        using var alice = await LoginAsync("alice");

        using var proposalResponse = await PostJsonAsync(
            alice,
            $"/api/worlds/{WorldId}/purchases",
            new ProposePurchaseRequest("groceries", 1, null),
            "propose-key-0002");
        var proposal = await proposalResponse.Content.ReadFromJsonAsync<PurchaseView>();
        Assert.NotNull(proposal);

        using var confirmResponse = await PostJsonAsync(
            alice,
            $"/api/worlds/{WorldId}/purchases/{proposal.PurchaseId}/confirm",
            new ConfirmPurchaseRequest(),
            "confirm-key-0003");

        Assert.Equal(HttpStatusCode.Conflict, confirmResponse.StatusCode);
    }

    [Fact]
    public async Task ConfirmWithMalformedPurchaseIdReturnsProblemDetails400()
    {
        using var bob = await LoginAsync("bob");

        // A non-GUID purchaseId used to escape as a 500 (route binding failure surfaced as an exception).
        foreach (var malformed in new[] { "not-a-guid", "123", "00000000-0000-0000-0000-00000000000g" })
        {
            using var response = await PostJsonAsync(
                bob,
                $"/api/worlds/{WorldId}/purchases/{malformed}/confirm",
                new ConfirmPurchaseRequest(),
                $"confirm-malformed-{Guid.NewGuid():N}");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(400, problem.RootElement.GetProperty("status").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));
        }

        // A well-formed id that does not exist is the contract's 404 ProblemDetails, never 400/500.
        using var missing = await PostJsonAsync(
            bob,
            $"/api/worlds/{WorldId}/purchases/{Guid.NewGuid()}/confirm",
            new ConfirmPurchaseRequest(),
            $"confirm-missing-{Guid.NewGuid():N}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);

        // The Idempotency-Key header is mandatory: 400 ProblemDetails, never 500.
        using var withoutKey = await PostJsonAsync(
            bob,
            $"/api/worlds/{WorldId}/purchases/{Guid.NewGuid()}/confirm",
            new ConfirmPurchaseRequest());
        Assert.Equal(HttpStatusCode.BadRequest, withoutKey.StatusCode);
        Assert.Equal("application/problem+json", withoutKey.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task OverBudgetProposalIsAcceptedWithoutDebitAndRejectedAtConfirmWith409()
    {
        using var alice = await LoginAsync("alice");
        using var bob = await LoginAsync("bob");
        var before = await GetWorldAsync(alice);

        // Ten board games cost 1500, more than the seeded world can ever have left (1000 at most).
        using var proposalResponse = await PostJsonAsync(
            alice,
            $"/api/worlds/{WorldId}/purchases",
            new ProposePurchaseRequest("board-game", 10, "over-budget"),
            $"propose-over-{Guid.NewGuid():N}");
        Assert.Equal(HttpStatusCode.Created, proposalResponse.StatusCode);
        var proposal = await proposalResponse.Content.ReadFromJsonAsync<PurchaseView>();
        Assert.NotNull(proposal);
        Assert.Equal("proposed", proposal.Status);
        Assert.Equal(before.Budget, (await GetWorldAsync(alice)).Budget);

        using var confirmResponse = await PostJsonAsync(
            bob,
            $"/api/worlds/{WorldId}/purchases/{proposal.PurchaseId}/confirm",
            new ConfirmPurchaseRequest(),
            $"confirm-over-{Guid.NewGuid():N}");
        Assert.Equal(HttpStatusCode.Conflict, confirmResponse.StatusCode);
        Assert.Equal("application/problem+json", confirmResponse.Content.Headers.ContentType?.MediaType);

        // The failed confirmation debits nothing and leaves the proposal open for a later decision.
        Assert.Equal(before.Budget, (await GetWorldAsync(bob)).Budget);
        var purchases = await bob.GetFromJsonAsync<IReadOnlyList<PurchaseView>>($"/api/worlds/{WorldId}/purchases");
        Assert.Equal("proposed", Assert.Single(purchases!, purchase => purchase.PurchaseId == proposal.PurchaseId).Status);
    }
    [Fact]
    public async Task RetryProposeWithSameIdempotencyKeyReturnsOriginalPurchase()
    {
        using var alice = await LoginAsync("alice");

        using var firstResponse = await PostJsonAsync(
            alice,
            $"/api/worlds/{WorldId}/purchases",
            new ProposePurchaseRequest("board-game", 1, null),
            "propose-key-0003");
        using var retryResponse = await PostJsonAsync(
            alice,
            $"/api/worlds/{WorldId}/purchases",
            new ProposePurchaseRequest("board-game", 1, null),
            "propose-key-0003");

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, retryResponse.StatusCode);

        var first = await firstResponse.Content.ReadFromJsonAsync<PurchaseView>();
        var retry = await retryResponse.Content.ReadFromJsonAsync<PurchaseView>();
        Assert.Equal(first!.PurchaseId, retry!.PurchaseId);

        var purchases = await alice.GetFromJsonAsync<IReadOnlyList<PurchaseView>>(
            $"/api/worlds/{WorldId}/purchases");
        Assert.NotNull(purchases);
        Assert.Single(purchases, purchase => purchase.PurchaseId == first.PurchaseId);
    }

    [Fact]
    public async Task HubNegotiateRequiresAuthenticationAndAllowsParticipants()
    {
        using var anonymous = _fixture.CreateClient();
        using var anonymousNegotiate = await anonymous.PostAsync("/hubs/worlds/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousNegotiate.StatusCode);

        using var alice = await LoginAsync("alice");
        using var negotiate = await alice.PostAsync("/hubs/worlds/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.OK, negotiate.StatusCode);
    }

        private async Task<string> LoginAndGetCookieAsync(string userName)
    {
        using var client = _fixture.CreateCookielessClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(
            response.Headers.TryGetValues("Set-Cookie", out var values),
            "Expected a Set-Cookie header after login.");
        return values.First().Split(';')[0];
    }

    private HubConnection CreateHubConnection(string cookieHeader)
    {
        return new HubConnectionBuilder()
            .WithUrl(
                new Uri(_fixture.BaseAddress, "hubs/worlds"),
                options =>
                {
                    options.HttpMessageHandlerFactory = _ => _fixture.CreateHandler();
                    options.Headers.Add("Cookie", cookieHeader);
                    options.Transports = HttpTransportType.LongPolling;
                })
            .Build();
    }

    [Fact]
    public async Task ParticipantReceivesPurchaseConfirmedAndOutsiderDoesNot()
    {
        var aliceCookie = await LoginAndGetCookieAsync("alice");
        var malloryCookie = await LoginAndGetCookieAsync("mallory");

        await using var aliceConnection = CreateHubConnection(aliceCookie);
        await using var malloryConnection = CreateHubConnection(malloryCookie);

        var aliceReceived = new TaskCompletionSource<SignalRWorldEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var malloryReceived = new TaskCompletionSource<SignalRWorldEvent>(TaskCreationOptions.RunContinuationsAsynchronously);

        aliceConnection.On<SignalRWorldEvent>("purchaseConfirmed", worldEvent => aliceReceived.TrySetResult(worldEvent));
        malloryConnection.On<SignalRWorldEvent>("purchaseConfirmed", worldEvent => malloryReceived.TrySetResult(worldEvent));

        await aliceConnection.StartAsync();
        await malloryConnection.StartAsync();

        await aliceConnection.InvokeAsync("JoinWorld", WorldId);
        await Assert.ThrowsAsync<HubException>(() => malloryConnection.InvokeAsync("JoinWorld", WorldId));

        using var alice = await LoginAsync("alice");
        using var bob = await LoginAsync("bob");
        var initial = await GetWorldAsync(alice);
        var initialFlowers = initial.Inventory.FirstOrDefault(item => item.ItemId == "flowers")?.Quantity ?? 0;

        using var proposalResponse = await PostJsonAsync(
            alice,
            $"/api/worlds/{WorldId}/purchases",
            new ProposePurchaseRequest("flowers", 1, null),
            "signalr-propose-0001");
        var proposal = await proposalResponse.Content.ReadFromJsonAsync<PurchaseView>();
        Assert.NotNull(proposal);

        using var confirmResponse = await PostJsonAsync(
            bob,
            $"/api/worlds/{WorldId}/purchases/{proposal.PurchaseId}/confirm",
            new ConfirmPurchaseRequest(),
            "signalr-confirm-0001");
        Assert.Equal(HttpStatusCode.OK, confirmResponse.StatusCode);

        var received = await aliceReceived.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal("purchaseConfirmed", received.Type);
        Assert.Equal(WorldId, received.WorldId);
        Assert.Equal(proposal.PurchaseId, received.Purchase!.PurchaseId);

        await Assert.ThrowsAsync<TimeoutException>(
            () => malloryReceived.Task.WaitAsync(TimeSpan.FromSeconds(3)));
    }

    // -------------------------------------------------------------------------------------------
    // OpenAPI drift: the canonical document is generated from the code (not the embedded contract)
    // and must be structurally identical to contracts/openapi.json after dropping volatile keys,
    // mirroring scripts/ops/openapi_normalize.py.
    // -------------------------------------------------------------------------------------------

    [Fact]
    public async Task GeneratedOpenApiContainsEveryContractPathAndOperation()
    {
        using var client = _fixture.CreateClient();

        var generated = await client.GetFromJsonAsync<JsonNode>("/openapi/v1.json");
        var contract = JsonNode.Parse(await File.ReadAllTextAsync(FindContractPath()));

        var generatedPaths = generated!["paths"]!.AsObject();
        var contractPaths = contract!["paths"]!.AsObject();

        Assert.Equal(
            contractPaths.Select(property => property.Key).OrderBy(key => key, StringComparer.Ordinal),
            generatedPaths.Select(property => property.Key).OrderBy(key => key, StringComparer.Ordinal));

        foreach (var (path, contractPath) in contractPaths)
        {
            var contractOperations = contractPath!.AsObject()
                .Where(property => property.Key is "get" or "post" or "put" or "patch" or "delete")
                .Select(property => property.Key)
                .OrderBy(key => key, StringComparer.Ordinal);
            var generatedOperations = generatedPaths[path]!.AsObject()
                .Where(property => property.Key is "get" or "post" or "put" or "patch" or "delete")
                .Select(property => property.Key)
                .OrderBy(key => key, StringComparer.Ordinal);

            Assert.True(contractOperations.SequenceEqual(generatedOperations), $"Operations for {path} differ.");
        }
    }

    [Fact]
    public async Task OpenApiMatchesTheApprovedContract()
    {
        using var client = _fixture.CreateClient();

        var generated = await client.GetFromJsonAsync<JsonNode>("/openapi/v1.json");
        Assert.NotNull(generated);
        var contract = JsonNode.Parse(await File.ReadAllTextAsync(FindContractPath()));
        Assert.NotNull(contract);

        var firstDifference = FirstDifference(Normalize(contract), Normalize(generated));
        Assert.True(
            firstDifference is null,
            $"Generated OpenAPI document differs from contracts/openapi.json after normalization: {firstDifference}");

        // The normalizer drops `security`; compare schemes and requirements explicitly so the
        // generated document cannot silently lose its authentication requirements.
        var securityDifference = FirstSecurityDifference(contract, generated);
        Assert.True(
            securityDifference is null,
            $"Generated OpenAPI security differs from contracts/openapi.json: {securityDifference}");
    }

    [Fact]
    public async Task OpenApiComparisonIsNotATautology()
    {
        using var client = _fixture.CreateClient();

        // The canonical document is the generated one, not the embedded contract served for comparison.
        var canonical = await client.GetStringAsync("/openapi/v1.json");
        var contract = await client.GetStringAsync("/openapi/v1/contract.json");
        Assert.NotEqual(contract, canonical);
        Assert.Equal((await File.ReadAllTextAsync(FindContractPath())).Trim(), contract.Trim());

        // ...and the comparator rejects a contract that drifted (one response removed).
        var drifted = JsonNode.Parse(contract)!;
        drifted["paths"]!["/api/worlds/{worldId}/purchases/{purchaseId}/confirm"]!["post"]!["responses"]!
            .AsObject().Remove("409");
        Assert.False(JsonNode.DeepEquals(Normalize(drifted), Normalize(JsonNode.Parse(canonical)!)));
    }

    [Fact]
    public async Task OpenApiComponentNamesMatchTheContract()
    {
        using var client = _fixture.CreateClient();

        var generated = await client.GetFromJsonAsync<JsonNode>("/openapi/v1.json");
        var contract = JsonNode.Parse(await File.ReadAllTextAsync(FindContractPath()));

        foreach (var section in new[] { "schemas", "parameters", "responses" })
        {
            var expected = contract!["components"]![section]!.AsObject().Select(property => property.Key).OrderBy(key => key, StringComparer.Ordinal);
            var actual = generated!["components"]![section]!.AsObject().Select(property => property.Key).OrderBy(key => key, StringComparer.Ordinal);
            Assert.True(expected.SequenceEqual(actual), $"components.{section} differ: [{string.Join(", ", expected)}] vs [{string.Join(", ", actual)}]");
        }
    }

    private static string FindContractPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "contracts", "openapi.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("contracts/openapi.json was not found in a parent directory.");
    }

    // Same volatile keys as scripts/ops/openapi_normalize.py.
    private static readonly HashSet<string> VolatileKeys =
    [
        "description", "summary", "operationId", "externalDocs", "example", "examples",
        "security", "tags", "deprecated",
    ];

    private static JsonObject Normalize(JsonNode node)
    {
        var document = node as JsonObject
            ?? throw new InvalidOperationException("OpenAPI document must be a JSON object.");

        return new JsonObject
        {
            ["paths"] = Scrub(document["paths"] ?? new JsonObject()),
            ["components"] = new JsonObject
            {
                ["schemas"] = Scrub(document["components"]?["schemas"] ?? new JsonObject()),
                ["parameters"] = Scrub(document["components"]?["parameters"] ?? new JsonObject()),
                ["responses"] = Scrub(document["components"]?["responses"] ?? new JsonObject()),
            },
        };
    }

    private static JsonNode Scrub(JsonNode? node)
    {
        if (node is JsonObject objectNode)
        {
            var result = new JsonObject();
            foreach (var (key, value) in objectNode)
            {
                if (VolatileKeys.Contains(key))
                {
                    continue;
                }

                result[key] = Scrub(value);
            }

            return result;
        }

        if (node is JsonArray arrayNode)
        {
            var result = new JsonArray();
            foreach (var item in arrayNode)
            {
                result.Add(Scrub(item));
            }

            return result;
        }

        return node?.DeepClone() ?? JsonValue.Create((string?)null)!;
    }

    /// <summary>Returns the JSON path of the first structural difference, or null when both trees are equal.</summary>
    private static string? FirstDifference(JsonNode? expected, JsonNode? actual, string path = "$")
    {
        if (expected is null || actual is null)
        {
            return expected is null && actual is null
                ? null
                : $"{path}: expected {Describe(expected)} but found {Describe(actual)}";
        }

        if (expected is JsonObject expectedObject)
        {
            if (actual is not JsonObject actualObject)
            {
                return $"{path}: expected object but found {actual.GetType().Name}";
            }

            var keys = expectedObject.Select(property => property.Key)
                .Union(actualObject.Select(property => property.Key))
                .OrderBy(key => key, StringComparer.Ordinal);
            foreach (var key in keys)
            {
                var difference = FirstDifference(expectedObject[key], actualObject[key], $"{path}.{key}");
                if (difference is not null)
                {
                    return difference;
                }
            }

            return null;
        }

        if (expected is JsonArray expectedArray)
        {
            if (actual is not JsonArray actualArray || expectedArray.Count != actualArray.Count)
            {
                return $"{path}: expected array of length {expectedArray.Count}, found {Describe(actual)}";
            }

            for (var index = 0; index < expectedArray.Count; index++)
            {
                var difference = FirstDifference(expectedArray[index], actualArray[index], $"{path}[{index}]");
                if (difference is not null)
                {
                    return difference;
                }
            }

            return null;
        }

        return JsonNode.DeepEquals(expected, actual)
            ? null
            : $"{path}: expected {Describe(expected)} but found {Describe(actual)}";
    }

    private static string Describe(JsonNode? node) => node?.ToJsonString() ?? "null";

    /// <summary>Compares components.securitySchemes, the global requirement and every operation's security.</summary>
    private static string? FirstSecurityDifference(JsonNode contract, JsonNode generated)
    {
        var schemeDifference = FirstDifference(
            Scrub(contract["components"]?["securitySchemes"] ?? new JsonObject()),
            Scrub(generated["components"]?["securitySchemes"] ?? new JsonObject()),
            "$.components.securitySchemes");
        if (schemeDifference is not null)
        {
            return schemeDifference;
        }

        var globalDifference = FirstDifference(
            contract["security"] ?? new JsonArray(),
            generated["security"] ?? new JsonArray(),
            "$.security");
        if (globalDifference is not null)
        {
            return globalDifference;
        }

        foreach (var (path, contractPath) in contract["paths"]!.AsObject())
        {
            foreach (var (method, contractOperation) in contractPath!.AsObject()
                         .Where(property => property.Key is "get" or "post" or "put" or "patch" or "delete"))
            {
                // Absent means "inherit the global requirement"; the contract spells out anonymous opt-outs as [].
                var expected = Describe(contractOperation!["security"]) is "null" ? "<inherit>" : Describe(contractOperation["security"]);
                var generatedOperation = generated["paths"]![path]![method];
                var actual = generatedOperation?["security"] is null ? "<inherit>" : Describe(generatedOperation["security"]);
                if (!string.Equals(expected, actual, StringComparison.Ordinal))
                {
                    return "$.paths." + path + "." + method + ".security: expected " + expected + " but found " + actual;
                }
            }
        }

        return null;
    }
}

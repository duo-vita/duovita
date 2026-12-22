using System.Net;
using System.Net.Http.Json;
using System.Text;
using DuoVita.Api.Auth;
using DuoVita.Contracts;
using DuoVita.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using Npgsql;
using System.Security.Claims;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

/// <summary>
/// Security regressions: synthetic authentication is Development/explicit-flag only (H1), the session
/// cookie is Secure outside Development and behind the TLS-terminating proxy (H2), authorization denies
/// by default (M1), role changes apply on the next request (M2), idempotency keys are scoped to the
/// actor and the request (M4/HIGH-3), malformed bodies are ProblemDetails, and the public liveness
/// alias is minimal (L4/L5/L6).
/// </summary>
public sealed class AuthSecurityTests : IClassFixture<ApiFixture>
{
    private const string WorldId = "demo-world-1";

    private readonly ApiFixture _fixture;

    public AuthSecurityTests(ApiFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void CookieSecurePolicy_IsSameAsRequestInDevelopmentAndAlwaysElsewhere()
    {
        Assert.Equal(CookieSecurePolicy.SameAsRequest, CookieAuthenticationSetup.SelectSecurePolicy(isDevelopment: true));
        Assert.Equal(CookieSecurePolicy.Always, CookieAuthenticationSetup.SelectSecurePolicy(isDevelopment: false));
    }

    [Fact]
    public void DataProtectionKeyDirectory_IsCreatedWhenMissing()
    {
        var keyDirectory = Path.Combine(Path.GetTempPath(), "duovita-data-protection-" + Guid.NewGuid().ToString("N"));
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:KeyDirectory"] = keyDirectory })
                .Build();

            var services = new ServiceCollection();
            services.AddDataProtectionKeyPersistence(configuration);

            Assert.True(Directory.Exists(keyDirectory));
            Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IDataProtectionProvider));
        }
        finally
        {
            if (Directory.Exists(keyDirectory))
            {
                Directory.Delete(keyDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public void DataProtectionKeyPersistence_KeepsFrameworkDefaultsWithoutKeyDirectory()
    {
        var services = new ServiceCollection();

        services.AddDataProtectionKeyPersistence(new ConfigurationBuilder().Build());

        Assert.Empty(services);
    }

    [Fact]
    public void DataProtectionKeyPersistence_FailsFastWhenTheDirectoryIsNotWritable()
    {
        // A file where the key directory should be makes the path unusable: startup must fail with an
        // error naming the directory instead of surfacing a 500 on the first login.
        var blockingFile = Path.Combine(Path.GetTempPath(), "duovita-data-protection-blocker-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blockingFile, "not a directory");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:KeyDirectory"] = blockingFile })
                .Build();

            var exception = Assert.Throws<InvalidOperationException>(() =>
                new ServiceCollection().AddDataProtectionKeyPersistence(configuration));

            Assert.Contains(blockingFile, exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(blockingFile);
        }
    }

    [Fact]
    public void ForwardedHeaders_HonorProxySchemeOnlyFromLoopbackAndDockerNetworks()
    {
        var options = new ForwardedHeadersOptions();
        CookieAuthenticationSetup.ConfigureForwardedHeaders(options, CookieAuthenticationSetup.DockerKnownNetworks);

        Assert.Equal(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, options.ForwardedHeaders);
        Assert.Equal(1, options.ForwardLimit);
        var networks = options.KnownIPNetworks.Select(network => network.ToString()).ToList();
        Assert.Contains("172.16.0.0/12", networks);
        Assert.Contains("10.0.0.0/8", networks);
        Assert.Contains("192.168.0.0/16", networks);
        Assert.DoesNotContain("0.0.0.0/0", networks);
    }

    [Fact]
    public async Task Login_OverPlainHttpInDevelopment_DoesNotMarkTheCookieSecure()
    {
        using var client = _fixture.CreateCookielessClient();

        var response = await LoginAsync(client, "alice");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.DoesNotContain("secure", SetCookie(response), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_BehindTheTlsTerminatingProxy_MarksTheCookieSecureWhenForwardedProtoIsHttps()
    {
        using var client = _fixture.CreateCookielessClient();

        var response = await LoginAsync(client, "alice", forwardedProto: "https");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("secure", SetCookie(response), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", SetCookie(response), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", SetCookie(response), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SessionCookie_IsValidOnAnotherHostSharingTheDataProtectionKeyDirectory()
    {
        // Two independent hosts pointing at the same key directory stand in for one API before and
        // after a restart (or two replicas): the cookie issued by the first host must decrypt on the second.
        var keyDirectory = Path.Combine(Path.GetTempPath(), "duovita-data-protection-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var issuer = _fixture.CreateIsolatedFactory(builder =>
            {
                builder.UseSetting("DataProtection:KeyDirectory", keyDirectory);
                builder.UseSetting("Orleans:SiloPort", "12211");
                builder.UseSetting("Orleans:GatewayPort", "31211");
                builder.UseSetting("Orleans:ClusterId", "duovita-api-tests-key-sharing-a");
                builder.UseSetting("Orleans:ServiceId", "duovita-api-tests-key-sharing-a");
            });
            using var replica = _fixture.CreateIsolatedFactory(builder =>
            {
                builder.UseSetting("DataProtection:KeyDirectory", keyDirectory);
                builder.UseSetting("Orleans:SiloPort", "12212");
                builder.UseSetting("Orleans:GatewayPort", "31212");
                builder.UseSetting("Orleans:ClusterId", "duovita-api-tests-key-sharing-b");
                builder.UseSetting("Orleans:ServiceId", "duovita-api-tests-key-sharing-b");
            });

            using var issuerClient = issuer.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false,
            });
            var login = await LoginAsync(issuerClient, "alice");
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            var cookie = SetCookie(login).Split(';')[0];
            Assert.StartsWith(CookieAuthenticationSetup.CookieName + "=", cookie, StringComparison.Ordinal);

            using var replicaClient = replica.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false,
            });
            replicaClient.DefaultRequestHeaders.Add(HeaderNames.Cookie, cookie);

            var session = await replicaClient.GetFromJsonAsync<SessionInfo>("/api/auth/me");
            Assert.NotNull(session);
            Assert.Equal("alice", session.UserName);
            Assert.True(session.IsAuthenticated);
        }
        finally
        {
            if (Directory.Exists(keyDirectory))
            {
                Directory.Delete(keyDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task DisablingSyntheticAuth_RevokesAlreadyIssuedCookies()
    {
        // Both hosts deliberately share the Data Protection key ring, so the only reason the session
        // stops working is the operator switch, not an undecryptable cookie.
        var keyDirectory = Path.Combine(Path.GetTempPath(), "duovita-data-protection-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var enabled = _fixture.CreateIsolatedFactory(builder =>
            {
                builder.UseSetting("DataProtection:KeyDirectory", keyDirectory);
                builder.UseSetting("Orleans:SiloPort", "12221");
                builder.UseSetting("Orleans:GatewayPort", "31221");
                builder.UseSetting("Orleans:ClusterId", "duovita-api-tests-revoke-on");
                builder.UseSetting("Orleans:ServiceId", "duovita-api-tests-revoke-on");
            });
            using var disabled = _fixture.CreateIsolatedFactory(builder =>
            {
                builder.UseSetting("DataProtection:KeyDirectory", keyDirectory);
                builder.UseSetting("Auth:AllowSyntheticAuth", "false");
                builder.UseSetting("Orleans:SiloPort", "12222");
                builder.UseSetting("Orleans:GatewayPort", "31222");
                builder.UseSetting("Orleans:ClusterId", "duovita-api-tests-revoke-off");
                builder.UseSetting("Orleans:ServiceId", "duovita-api-tests-revoke-off");
            });

            using var issuer = enabled.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false,
            });
            var login = await LoginAsync(issuer, "alice");
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            var cookie = SetCookie(login).Split(';')[0];

            // Sanity check: the same cookie is still accepted while the flag is on.
            using var stillEnabled = enabled.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false,
            });
            stillEnabled.DefaultRequestHeaders.Add(HeaderNames.Cookie, cookie);
            Assert.Equal(HttpStatusCode.OK, (await stillEnabled.GetAsync("/api/auth/me")).StatusCode);

            // The operator flips Auth:AllowSyntheticAuth=false: the issued cookie is revoked at once.
            using var revoked = disabled.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false,
            });
            revoked.DefaultRequestHeaders.Add(HeaderNames.Cookie, cookie);
            Assert.Equal(HttpStatusCode.Unauthorized, (await revoked.GetAsync("/api/auth/me")).StatusCode);
        }
        finally
        {
            if (Directory.Exists(keyDirectory))
            {
                Directory.Delete(keyDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Login_IsRefusedAndIssuesNoCookie_WhenSyntheticAuthIsDisabledByFlag()
    {
        using var factory = _fixture.CreateIsolatedFactory(builder =>
            builder.UseSetting("Auth:AllowSyntheticAuth", "false"));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
        });

        var login = await LoginAsync(client, "admin");
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.False(login.Headers.Contains(HeaderNames.SetCookie));
        Assert.Equal("application/problem+json", login.Content.Headers.ContentType?.MediaType);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/worlds")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/catalog")).StatusCode);
    }

    [Fact]
    public async Task FallbackPolicy_DeniesAnonymousUsersAndRequiresAuthenticatedUser()
    {
        // The fallback policy is what protects any endpoint that ships without explicit
        // authorization metadata, so evaluate it directly through the configured services.
        using var factory = _fixture.CreateIsolatedFactory();
        var policyProvider = factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var authorization = factory.Services.GetRequiredService<IAuthorizationService>();

        var fallback = await policyProvider.GetFallbackPolicyAsync();
        Assert.NotNull(fallback);
        Assert.Contains(fallback.Requirements, requirement => requirement is DenyAnonymousAuthorizationRequirement);

        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());
        var alice = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "alice"), new Claim(ClaimTypes.Name, "alice")],
            "Test", ClaimTypes.Name, ClaimTypes.Role));

        Assert.False((await authorization.AuthorizeAsync(anonymous, fallback)).Succeeded);
        Assert.True((await authorization.AuthorizeAsync(alice, fallback)).Succeeded);
    }

    [Fact]
    public void EveryEndpoint_EitherRequiresAuthorizationOrIsExplicitlyAnonymous()
    {
        using var factory = _fixture.CreateIsolatedFactory();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints;

        Assert.NotEmpty(endpoints);
        foreach (var endpoint in endpoints)
        {
            var explicitlyAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            var requiresAuthorization = endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null;
            Assert.True(explicitlyAnonymous || requiresAuthorization,
                $"{endpoint.DisplayName} relies on the fallback policy instead of explicit metadata.");
        }

        // Public-by-contract endpoints must stay reachable without a cookie.
        // Every operation the contract marks `security: []` must be explicitly anonymous.
        var publicPaths = new[]
        {
            "/api/catalog", "/api/auth/login", "/api/auth/logout", "/health",
            "/api/health", "/api/health/live", "/api/health/ready",
        };
        var publicEndpoints = endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint => endpoint.RoutePattern.RawText!.TrimEnd('/'))
            .ToHashSet();
        foreach (var path in publicPaths)
        {
            Assert.Contains(path, publicEndpoints);
        }

        // Authenticated-by-contract operations must never be anonymous.
        var protectedPaths = new[] { "/api/auth/me", "/api/worlds", "/api/admin/worlds" };
        foreach (var path in protectedPaths)
        {
            Assert.DoesNotContain(path, publicEndpoints);
        }
    }

    [Fact]
    public async Task DemotedAdmin_LosesTheAdminRoleOnTheNextRequest()
    {
        using var client = _fixture.CreateClient();
        await LoginAsync(client, "admin");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/worlds")).StatusCode);

        try
        {
            await ExecuteAsync("UPDATE \"SyntheticUsers\" SET \"Roles\" = 'participant' WHERE \"UserName\" = 'admin'");
            SyntheticUserDirectory.InvalidateCache(_fixture.Services.GetRequiredService<IMemoryCache>());

            var afterDemotion = await client.GetAsync("/api/admin/worlds");
            Assert.Equal(HttpStatusCode.Forbidden, afterDemotion.StatusCode);
            var session = await client.GetFromJsonAsync<SessionInfo>("/api/auth/me");
            Assert.NotNull(session);
            Assert.DoesNotContain("admin", session.Roles);
        }
        finally
        {
            await ExecuteAsync("UPDATE \"SyntheticUsers\" SET \"Roles\" = 'admin' WHERE \"UserName\" = 'admin'");
            SyntheticUserDirectory.InvalidateCache(_fixture.Services.GetRequiredService<IMemoryCache>());
        }
    }

    [Fact]
    public async Task IdempotencyKey_IsScopedToTheActorAndTheIdenticalRequest()
    {
        using var alice = _fixture.CreateClient();
        using var bob = _fixture.CreateClient();
        await LoginAsync(alice, "alice");
        await LoginAsync(bob, "bob");
        var key = NewKey();

        // alice records the key with a specific request (her private note must never leak).
        var proposeRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/worlds/{WorldId}/purchases")
        {
            Content = JsonContent.Create(new { itemId = "flowers", quantity = 1, note = "alice-private-note" }),
        };
        proposeRequest.Headers.Add("Idempotency-Key", key);
        var recorded = await alice.SendAsync(proposeRequest);
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        var recordedPurchase = await recorded.Content.ReadFromJsonAsync<PurchaseView>();
        Assert.NotNull(recordedPurchase);

        // The identical retry replays her own response.
        var retry = await SendWithKeyAsync(alice, key, new { itemId = "flowers", quantity = 1, note = "alice-private-note" });
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        var replayed = await retry.Content.ReadFromJsonAsync<PurchaseView>();
        Assert.Equal(recordedPurchase.PurchaseId, replayed!.PurchaseId);

        // The same actor with a different request is rejected, never handed the stored response.
        var differentRequest = await SendWithKeyAsync(alice, key, new { itemId = "flowers", quantity = 2, note = "two" });
        Assert.Equal(HttpStatusCode.Conflict, differentRequest.StatusCode);
        var differentBody = await differentRequest.Content.ReadAsStringAsync();
        Assert.DoesNotContain("alice-private-note", differentBody, StringComparison.Ordinal);
        Assert.DoesNotContain(recordedPurchase.PurchaseId.ToString(), differentBody, StringComparison.Ordinal);

        // Another participant using the same key is rejected without seeing her purchase.
        var otherActor = await SendWithKeyAsync(bob, key, new { itemId = "flowers", quantity = 1 });
        Assert.Equal(HttpStatusCode.Conflict, otherActor.StatusCode);
        var otherBody = await otherActor.Content.ReadAsStringAsync();
        Assert.DoesNotContain("alice-private-note", otherBody, StringComparison.Ordinal);
        Assert.DoesNotContain(recordedPurchase.PurchaseId.ToString(), otherBody, StringComparison.Ordinal);

        // Confirmations are scoped the same way: the proposer reusing the confirmer's key gets 409, not a replay.
        var confirmKey = NewKey();
        var bobConfirms = await SendConfirmAsync(bob, recordedPurchase.PurchaseId, confirmKey);
        Assert.Equal(HttpStatusCode.OK, bobConfirms.StatusCode);
        var aliceReusesKey = await SendConfirmAsync(alice, recordedPurchase.PurchaseId, confirmKey);
        Assert.Equal(HttpStatusCode.Conflict, aliceReusesKey.StatusCode);
        var reuseBody = await aliceReusesKey.Content.ReadAsStringAsync();
        Assert.DoesNotContain("confirmedBy", reuseBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MalformedRequestBodies_ReturnProblemDetails()
    {
        using var client = _fixture.CreateClient();
        await LoginAsync(client, "alice");

        var empty = await client.PostAsync("/api/worlds/demo-world-1/purchases", new StringContent(string.Empty, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal("application/problem+json", empty.Content.Headers.ContentType?.MediaType);

        empty.Headers.Add("Idempotency-Key", NewKey());
        var invalidJson = await client.PostAsync(
            "/api/auth/login",
            new StringContent("{ not json", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, invalidJson.StatusCode);
        Assert.Equal("application/problem+json", invalidJson.Content.Headers.ContentType?.MediaType);

        var wrongType = await client.PostAsync(
            "/api/worlds/demo-world-1/purchases",
            new StringContent("{\"itemId\":\"flowers\",\"quantity\":\"lots\"}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
        Assert.Equal("application/problem+json", wrongType.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PublicLivenessAlias_IsMinimalAndAnonymous()
    {
        using var client = _fixture.CreateCookielessClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = System.Text.Json.Nodes.JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        Assert.Equal("ok", (string)document["status"]!);
        Assert.Single(document);
    }

    [Fact]
    public async Task Production_RefusesSyntheticLoginByDefault_AndDoesNotExposeOpenApi()
    {
        using var factory = _fixture.CreateIsolatedFactory(builder => builder.UseEnvironment("Production"));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
        });

        var login = await LoginAsync(client, "admin");
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.False(login.Headers.Contains(HeaderNames.SetCookie));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/worlds")).StatusCode);
        // The document is not mapped outside Development; anonymous callers never see it (401 through the
        // fallback policy for unmapped routes, or 404) but never 200.
        foreach (var path in new[] { "/openapi/v1.json", "/swagger/v1/swagger.json", "/openapi/v1/contract.json", "/openapi/v1/generated.json" })
        {
            var response = await client.GetAsync(path);
            Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.NotFound });
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health/ready")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Production_WithExplicitParticipantAndAdminOptIns_IssuesOnlySecureCookies()
    {
        using var factory = _fixture.CreateIsolatedFactory(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Auth:AllowSyntheticAuth", "true");
            builder.UseSetting("Auth:AllowSyntheticAdminAuth", "true");
        });
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
        });

        var login = await LoginAsync(client, "admin");
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var cookie = SetCookie(login);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);

        // A Production cookie is only ever sent over HTTPS by browsers; prove the session still carries admin.
        using var authenticated = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        var cookieValue = cookie.Split(';')[0];
        authenticated.DefaultRequestHeaders.Add(HeaderNames.Cookie, cookieValue);
        Assert.Equal(HttpStatusCode.OK, (await authenticated.GetAsync("/api/admin/worlds")).StatusCode);
    }

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string userName, string? forwardedProto = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { userName }),
        };
        if (forwardedProto is not null)
        {
            request.Headers.Add("X-Forwarded-Proto", forwardedProto);
        }

        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> SendWithKeyAsync(HttpClient client, string key, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/worlds/{WorldId}/purchases")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("Idempotency-Key", key);
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> SendConfirmAsync(HttpClient client, Guid purchaseId, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/worlds/{WorldId}/purchases/{purchaseId}/confirm")
        {
            Content = JsonContent.Create(new { }),
        };
        request.Headers.Add("Idempotency-Key", key);
        return client.SendAsync(request);
    }

    private static string SetCookie(HttpResponseMessage response) =>
        string.Join(" ", response.Headers.GetValues(HeaderNames.SetCookie));

    private static string NewKey() => "key-" + Guid.NewGuid().ToString("N");

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}

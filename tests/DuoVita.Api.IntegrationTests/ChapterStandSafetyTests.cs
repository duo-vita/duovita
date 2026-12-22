using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DuoVita.Api.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Net.Http.Headers;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

/// <summary>Regression coverage for the #46 synthetic test-stand safety controls.</summary>
public sealed class ChapterStandSafetyTests : IClassFixture<ApiFixture>
{
		private readonly ApiFixture _fixture;

		public ChapterStandSafetyTests(ApiFixture fixture)
		{
				_fixture = fixture;
		}

		[Fact]
		public async Task Production_PreservesSyntheticParticipantsButDeniesAdminWithoutSeparateOptIn()
		{
				using var factory = _fixture.CreateIsolatedFactory(builder =>
				{
						builder.UseEnvironment("Production");
						builder.UseSetting("Auth:AllowSyntheticAuth", "true");
				});
				using var client = CreateCookielessClient(factory);

				foreach (var participant in new[] { "alice", "bob", "mallory" })
				{
						using var response = await LoginAsync(client, participant);
						Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
				}

				using var admin = await LoginAsync(client, "admin");
				Assert.Equal(HttpStatusCode.Forbidden, admin.StatusCode);
				Assert.False(admin.Headers.Contains(HeaderNames.SetCookie));
				Assert.Equal("application/problem+json", admin.Content.Headers.ContentType?.MediaType);
		}

		[Fact]
		public async Task Production_AdminLoginRequiresBothSyntheticAndAdminSwitches()
		{
				using var factory = _fixture.CreateIsolatedFactory(builder =>
				{
						builder.UseEnvironment("Production");
						builder.UseSetting("Auth:AllowSyntheticAuth", "true");
						builder.UseSetting("Auth:AllowSyntheticAdminAuth", "true");
				});
				using var client = CreateCookielessClient(factory);

				using var response = await LoginAsync(client, "admin");

				Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
				Assert.True(response.Headers.Contains(HeaderNames.SetCookie));
				Assert.Contains("secure", string.Join(" ", response.Headers.GetValues(HeaderNames.SetCookie)), StringComparison.OrdinalIgnoreCase);
		}

		[Fact]
		public async Task ApiRateLimit_UsesAuthenticatedParticipantPartitions()
		{
				using var factory = CreateRateLimitedFactory(_fixture, 3);
				using var alice = CreateCookieClient(factory);
				using var bob = CreateCookieClient(factory);

				Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(alice, "alice")).StatusCode);
				Assert.Equal(HttpStatusCode.NoContent, (await LoginAsync(bob, "bob")).StatusCode);

				for (var attempt = 0; attempt < 3; attempt++)
				{
						using var response = await alice.GetAsync("/api/auth/me");
						Assert.Equal(HttpStatusCode.OK, response.StatusCode);
				}

				using var aliceRejected = await alice.GetAsync("/api/auth/me");
				await AssertRateLimitedAsync(aliceRejected);

				using var bobOwnPartition = await bob.GetAsync("/api/auth/me");
				Assert.Equal(HttpStatusCode.OK, bobOwnPartition.StatusCode);
		}

		[Fact]
		public async Task ApiRateLimit_UsesTrustedForwardedClientAddressAndBypassesNonApiRoutes()
		{
				using var factory = CreateRateLimitedFactory(_fixture, 2);
				using var client = CreateCookielessClient(factory);

				for (var attempt = 0; attempt < 2; attempt++)
				{
						using var response = await GetFromForwardedAddressAsync(client, "/api/catalog", "203.0.113.10");
						Assert.Equal(HttpStatusCode.OK, response.StatusCode);
				}

				using var rejected = await GetFromForwardedAddressAsync(client, "/api/catalog", "203.0.113.10");
				await AssertRateLimitedAsync(rejected);

				using var independentAddress = await GetFromForwardedAddressAsync(client, "/api/catalog", "203.0.113.11");
				Assert.Equal(HttpStatusCode.OK, independentAddress.StatusCode);

				for (var attempt = 0; attempt < 3; attempt++)
				{
						using var health = await client.GetAsync("/health");
						Assert.Equal(HttpStatusCode.OK, health.StatusCode);
				}
		}

		private static WebApplicationFactory<Program> CreateRateLimitedFactory(ApiFixture fixture, int permitLimit) =>
				fixture.CreateIsolatedFactory(builder =>
						builder.UseSetting("ApiRateLimit:PermitLimit", permitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture)));

		private static HttpClient CreateCookielessClient(WebApplicationFactory<Program> factory) =>
				factory.CreateClient(new WebApplicationFactoryClientOptions
				{
						AllowAutoRedirect = false,
						HandleCookies = false,
				});

		private static HttpClient CreateCookieClient(WebApplicationFactory<Program> factory) =>
				factory.CreateClient(new WebApplicationFactoryClientOptions
				{
						AllowAutoRedirect = false,
						HandleCookies = true,
				});

		private static Task<HttpResponseMessage> GetFromForwardedAddressAsync(HttpClient client, string path, string address)
		{
				var request = new HttpRequestMessage(HttpMethod.Get, path);
				request.Headers.Add("X-Forwarded-For", address);
				return client.SendAsync(request);
		}

		private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string userName) =>
				client.PostAsJsonAsync("/api/auth/login", new { userName });

		private static async Task AssertRateLimitedAsync(HttpResponseMessage response)
		{
				Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
				Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
				Assert.True(response.Headers.Contains(HeaderNames.RetryAfter));

				using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
				var root = document.RootElement;
				Assert.Equal(StatusCodes.Status429TooManyRequests, root.GetProperty("status").GetInt32());
				Assert.Equal("Too Many Requests", root.GetProperty("title").GetString());
				Assert.Contains("/problems/too many requests", root.GetProperty("type").GetString(), StringComparison.OrdinalIgnoreCase);
				Assert.NotNull(root.GetProperty("traceId").GetString());
		}
}

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

public sealed class RequestBodyLimitTests : IClassFixture<ApiFixture>
{
		private const int JsonRequestBodyLimitBytes = 256 * 1024;
		private const long ServerRequestBodyLimitBytes = 25 * 1024 * 1024;

		private readonly ApiFixture _fixture;

		public RequestBodyLimitTests(ApiFixture fixture)
		{
				_fixture = fixture;
		}

		[Fact]
		public void KestrelHasConcreteTwentyFiveMegabyteRequestBodyLimit()
		{
				var options = _fixture.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value;

				Assert.Equal(ServerRequestBodyLimitBytes, options.Limits.MaxRequestBodySize);
		}

		[Fact]
		public async Task JsonEndpointAcceptsBodyAtLimit()
		{
				using var client = _fixture.CreateClient();
				using var content = CreateLoginContent(JsonRequestBodyLimitBytes);

				using var response = await client.PostAsync("/api/auth/login", content);

				Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		}

		[Fact]
		public async Task JsonEndpointRejectsBodyOverLimitWithRfc7807ProblemDetails()
		{
				using var client = _fixture.CreateClient();
				using var content = CreateLoginContent(JsonRequestBodyLimitBytes + 1);

				using var response = await client.PostAsync("/api/auth/login", content);

				Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
				Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

				using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
				Assert.Equal(StatusCodes.Status413PayloadTooLarge, problem.RootElement.GetProperty("status").GetInt32());
				Assert.Equal("Payload Too Large", problem.RootElement.GetProperty("title").GetString());
				Assert.Equal("https://duovita.invalid/problems/payload-too-large", problem.RootElement.GetProperty("type").GetString());
				Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));
				Assert.Contains("256 KB", problem.RootElement.GetProperty("detail").GetString());
		}

		private static StringContent CreateLoginContent(int byteLength)
		{
				const string prefix = "{\"userName\":\"alice\",\"padding\":\"";
				const string suffix = "\"}";
				var paddingLength = byteLength - Encoding.UTF8.GetByteCount(prefix) - Encoding.UTF8.GetByteCount(suffix);
				Assert.True(paddingLength >= 0);

				return new StringContent(prefix + new string('x', paddingLength) + suffix, Encoding.UTF8, "application/json");
		}
}

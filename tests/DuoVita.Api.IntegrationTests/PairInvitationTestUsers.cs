using System.Text.RegularExpressions;
using DuoVita.Infrastructure.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

internal sealed record PairInvitationTestUsers(string Inviter, string Invitee, string Outsider);

internal static partial class PairInvitationTestFixtures
{
		public static async Task<PairInvitationTestUsers> CreateAsync(ApiFixture fixture)
		{
				var suffix = Guid.NewGuid().ToString("N")[..8];
				var users = new PairInvitationTestUsers(
						$"inviter-{suffix}",
						$"invitee-{suffix}",
						$"outsider-{suffix}");
				await using var connection = new NpgsqlConnection(fixture.ConnectionString);
				await connection.OpenAsync();
				foreach (var (userName, order) in new[]
				{
						(users.Inviter, 0),
						(users.Invitee, 1),
						(users.Outsider, 2),
				})
				{
						await using var command = connection.CreateCommand();
						command.CommandText = """
								INSERT INTO "SyntheticUsers"
										("UserName", "DisplayNameRu", "DisplayNameEn", "Roles", "WorldId")
								VALUES
										(@name, @nameRu, @nameEn, 'participant', NULL)
								""";
						command.Parameters.AddWithValue("name", userName);
						command.Parameters.AddWithValue("nameRu", $"Тестовый пользователь {order + 1}");
						command.Parameters.AddWithValue("nameEn", $"Test user {order + 1}");
						await command.ExecuteNonQueryAsync();
				}

				using var scope = fixture.Services.CreateScope();
				SyntheticUserDirectory.InvalidateCache(scope.ServiceProvider.GetRequiredService<IMemoryCache>());
				return users;
		}

		[GeneratedRegex("^[0-9a-z-]{1,32}$", RegexOptions.CultureInvariant)]
		private static partial Regex ValidUserName();

		public static void AssertValid(PairInvitationTestUsers users)
		{
				Assert.Matches(ValidUserName(), users.Inviter);
				Assert.Matches(ValidUserName(), users.Invitee);
				Assert.Matches(ValidUserName(), users.Outsider);
		}
}

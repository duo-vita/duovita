using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Xunit;

namespace DuoVita.Grains.Tests;

public sealed class ScenarioDefinitionTests
{
		private const string ExpectedSnapshotHash = "3b899b16c9a5c9c97a85ab8d585c836a66b5fdd0b3308ab681f24c20fa4e82c7";

		[Fact]
		public void FirstHomeContract_MatchesApprovedSchemaContentAndSnapshotHash()
		{
				var repositoryRoot = FindRepositoryRoot();
				var scenarioPath = ResolveScenarioPath(repositoryRoot);
				var schemaPath = Path.Combine(
						repositoryRoot,
						"specs",
						"002-first-playable-chapter",
						"contracts",
						"scenario-v1.schema.json");

				using var scenario = JsonDocument.Parse(File.ReadAllText(scenarioPath));
				using var schema = JsonDocument.Parse(File.ReadAllText(schemaPath));
				var root = scenario.RootElement;

				Assert.Equal("first-home", root.GetProperty("scenarioId").GetString());
				Assert.Equal(1, root.GetProperty("version").GetInt32());
				Assert.Equal(1000, root.GetProperty("startingBalance").GetInt32());
				Assert.Equal("DV", root.GetProperty("currency").GetString());
				Assert.Equal(2, root.GetProperty("maxWishes").GetInt32());
				Assert.False(root.GetProperty("proposal").GetProperty("expires").GetBoolean());
				Assert.Equal("1", schema.RootElement.GetProperty("properties").GetProperty("version").GetProperty("const").GetRawText());

				var items = root.GetProperty("items").EnumerateArray().ToArray();
				var approved = new[]
				{
						(Id: "bed", Price: 350, Position: "sleeping-area", Ordering: 1),
						(Id: "sofa", Price: 300, Position: "sitting-area", Ordering: 2),
						(Id: "table-kitchen", Price: 200, Position: "dining-area", Ordering: 3),
						(Id: "game-console", Price: 400, Position: "entertainment-corner", Ordering: 4),
						(Id: "weekend-trip", Price: 450, Position: "memory-board", Ordering: 5),
				};

				Assert.Equal(
						approved,
						items.Select(item => (
								Id: item.GetProperty("itemId").GetString()!,
								Price: item.GetProperty("price").GetInt32(),
								Position: item.GetProperty("scenePosition").GetString()!,
								Ordering: item.GetProperty("ordering").GetInt32())));
				Assert.Equal(
						5,
						items.Select(item => item.GetProperty("itemId").GetString()).Distinct(StringComparer.Ordinal).Count());
				Assert.Equal(
						Enumerable.Range(1, 5),
						items.Select(item => item.GetProperty("ordering").GetInt32()));
				Assert.Equal("reserve", root.GetProperty("reserve").GetProperty("itemId").GetString());
				Assert.Equal(0, root.GetProperty("reserve").GetProperty("price").GetInt32());
				Assert.Equal(6, root.GetProperty("reserve").GetProperty("ordering").GetInt32());
				Assert.Equal(
						new[] { "comfort", "fun-together", "practical", "i-like-it", "save-for-later" },
						root.GetProperty("reasonCodes").EnumerateArray().Select(reason => reason.GetString()));
				Assert.Equal(ExpectedSnapshotHash, ComputeCanonicalSha256(root));
		}

		[Fact]
		public void CanonicalSnapshotHash_IgnoresFormattingAndObjectPropertyOrder()
		{
				const string compact = "{\"scenarioId\":\"first-home\",\"localized\":{\"ru\":\"Дом\",\"en\":\"Home\"}}";
				const string reordered = "{\n  \"localized\": { \"en\": \"Home\", \"ru\": \"Дом\" },\n  \"scenarioId\": \"first-home\"\n}";
				using var first = JsonDocument.Parse(compact);
				using var second = JsonDocument.Parse(reordered);

				Assert.Equal(ComputeCanonicalSha256(first.RootElement), ComputeCanonicalSha256(second.RootElement));
		}

		private static string ComputeCanonicalSha256(JsonElement root)
		{
				using var stream = new MemoryStream();
				using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
				{
						Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
						SkipValidation = true,
				}))
				{
						WriteCanonical(writer, root);
				}

				return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
		}

		private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element)
		{
				switch (element.ValueKind)
				{
						case JsonValueKind.Object:
								writer.WriteStartObject();
								foreach (var property in element.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
								{
										writer.WritePropertyName(property.Name);
										WriteCanonical(writer, property.Value);
								}
								writer.WriteEndObject();
								break;
						case JsonValueKind.Array:
								writer.WriteStartArray();
								foreach (var child in element.EnumerateArray())
								{
										WriteCanonical(writer, child);
								}
								writer.WriteEndArray();
								break;
						case JsonValueKind.String:
								writer.WriteStringValue(element.GetString());
								break;
						case JsonValueKind.Number:
								writer.WriteRawValue(element.GetRawText(), skipInputValidation: true);
								break;
						case JsonValueKind.True:
						case JsonValueKind.False:
								writer.WriteBooleanValue(element.GetBoolean());
								break;
						case JsonValueKind.Null:
								writer.WriteNullValue();
								break;
						default:
								throw new InvalidOperationException($"Unsupported JSON value kind {element.ValueKind}.");
				}
		}

		private static string ResolveScenarioPath(string repositoryRoot)
		{
				var configured = Environment.GetEnvironmentVariable("DUOVITA_SCENARIO_PATH");
				if (!string.IsNullOrWhiteSpace(configured))
				{
						return Path.GetFullPath(configured, repositoryRoot);
				}

				var runtime = Path.Combine(repositoryRoot, "content", "scenarios", "first-home", "v1", "scenario.json");
				return File.Exists(runtime)
						? runtime
						: Path.Combine(
								repositoryRoot,
								"specs",
								"002-first-playable-chapter",
								"contracts",
								"first-home.v1.json");
		}

		private static string FindRepositoryRoot()
		{
				var directory = new DirectoryInfo(AppContext.BaseDirectory);
				while (directory is not null)
				{
						if (File.Exists(Path.Combine(directory.FullName, "DuoVita.slnx")))
						{
								return directory.FullName;
						}

						directory = directory.Parent;
				}

				throw new DirectoryNotFoundException("Could not locate the DuoVita repository root.");
		}
}

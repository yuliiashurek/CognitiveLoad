using Npgsql;
using Testcontainers.PostgreSql;

namespace CognitiveLoad.IntegrationTests;

public class TestDatabase : IAsyncDisposable
{
	PostgreSqlContainer? container;
	string? local;
	readonly string schema = "test_" + Guid.NewGuid().ToString("N");
	public string Connection { get; private set; } = "";


	#region Публічні методи

	/// <summary>
	/// Розпочинає виконання поточного компонента.
	/// </summary>
	public static async Task<TestDatabase> StartAsync()
	{
		var result = new TestDatabase();
		result.local = Environment.GetEnvironmentVariable("COGNITIVELOAD_TEST_CONNECTION");
		if (result.local is null)
		{
			result.container = new PostgreSqlBuilder("postgres:18-alpine").Build();
			await result.container.StartAsync();
			result.Connection = result.container.GetConnectionString();
		}
		else
		{
			await using var c = new NpgsqlConnection(result.local);
			await c.OpenAsync();
			await using var cmd = new NpgsqlCommand("CREATE SCHEMA " + result.schema, c);
			await cmd.ExecuteNonQueryAsync();
			result.Connection = new NpgsqlConnectionStringBuilder(result.local)
			{
				SearchPath = result.schema
			}.ConnectionString;
		}

		return result;
	}

	/// <summary>
	/// Звільняє ресурси, створені під час роботи компонента.
	/// </summary>
	public async ValueTask DisposeAsync()
	{
		if (container is not null)
		{
			await container.DisposeAsync();
		}
		else if (local is not null)
		{
			await using var c = new NpgsqlConnection(local);
			await c.OpenAsync();
			await using var cmd = new NpgsqlCommand("DROP SCHEMA " + schema + " CASCADE", c);
			await cmd.ExecuteNonQueryAsync();
		}
	}

	#endregion
}

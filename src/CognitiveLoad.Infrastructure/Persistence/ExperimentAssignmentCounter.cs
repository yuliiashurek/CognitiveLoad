using CognitiveLoad.Application.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Persistence;

internal class ExperimentAssignmentCounter
{
	public Guid ExperimentId { get; set; }
	public long NextOrdinal { get; set; }
}

internal class ConditionOrderAssignment(CognitiveLoadDbContext db) : IConditionOrderAssignment
{

	#region Публічні методи

	/// <summary>
	/// Визначає наступний номер проходження для розподілу умов.
	/// </summary>
	public async Task<long> NextOrdinalAsync(Guid experimentId, CancellationToken cancellationToken)
	{
		var connection = db.Database.GetDbConnection();
		if (connection.State != System.Data.ConnectionState.Open)
		{
			await connection.OpenAsync(cancellationToken);
		}

		await using var command = connection.CreateCommand();
		command.CommandText = """
            INSERT INTO experiment_assignment_counters (experiment_id, next_ordinal)
            VALUES (@experiment_id, 1)
            ON CONFLICT (experiment_id) DO UPDATE
            SET next_ordinal = experiment_assignment_counters.next_ordinal + 1
            RETURNING next_ordinal
            """;
		var parameter = command.CreateParameter();
		parameter.ParameterName = "experiment_id";
		parameter.Value = experimentId;
		command.Parameters.Add(parameter);
		return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken));
	}

	#endregion
}

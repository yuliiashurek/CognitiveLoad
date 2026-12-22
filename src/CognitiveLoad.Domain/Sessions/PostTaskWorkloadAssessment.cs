using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Sessions;

public class PostTaskWorkloadAssessment : Entity
{
	public const string RawNasaTlxVersion = "NASA-TLX-RAW-1.0";
	public const string RawNasaTlxType = "RawNASA-TLX";
	public Guid SessionTaskExecutionId { get; private set; }
	public string AssessmentType { get; private set; } = RawNasaTlxType;
	public int MentalDemand { get; private set; }
	public int PhysicalDemand { get; private set; }
	public int TemporalDemand { get; private set; }
	public int Performance { get; private set; }
	public int Effort { get; private set; }
	public int Frustration { get; private set; }
	public double RawScore { get; private set; }
	public DateTimeOffset CompletedAt { get; private set; }
	public string AssessmentVersion { get; private set; } = RawNasaTlxVersion;


	#region Публічні методи

	/// <summary>
	/// Створює новий об'єкт оцінювання навантаження.
	/// </summary>
	public static PostTaskWorkloadAssessment Create(Guid taskExecutionId, int mentalDemand, int physicalDemand,
		int temporalDemand, int performance, int effort, int frustration, DateTimeOffset completedAt)
	{
		return new(taskExecutionId, mentalDemand, physicalDemand, temporalDemand, performance, effort, frustration,
			completedAt);
	}

	#endregion


	#region Приватні методи

	private PostTaskWorkloadAssessment()
	{
	}

	private PostTaskWorkloadAssessment(Guid taskExecutionId, int mentalDemand, int physicalDemand, int temporalDemand,
		int performance, int effort, int frustration, DateTimeOffset completedAt) : base(Guid.NewGuid())
	{
		SessionTaskExecutionId = Guard.Identifier(taskExecutionId, nameof(taskExecutionId));
		MentalDemand = Scale(mentalDemand, nameof(MentalDemand));
		PhysicalDemand = Scale(physicalDemand, nameof(PhysicalDemand));
		TemporalDemand = Scale(temporalDemand, nameof(TemporalDemand));
		Performance = Scale(performance, nameof(Performance));
		Effort = Scale(effort, nameof(Effort));
		Frustration = Scale(frustration, nameof(Frustration));
		RawScore = (mentalDemand + physicalDemand + temporalDemand + performance + effort + frustration) / 6.0;
		CompletedAt = completedAt;
		AssessmentType = RawNasaTlxType;
		AssessmentVersion = RawNasaTlxVersion;
	}

	private static int Scale(int value, string name)
	{
		return value is >= 0 and <= 100 ? value : throw new DomainRuleViolationException($"{name} must be between 0 and 100.");
	}

	#endregion
}

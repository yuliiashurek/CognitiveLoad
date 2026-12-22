using System.ComponentModel.DataAnnotations;

namespace CognitiveLoad.Application.Accounts;

public sealed class AccountCommand
{
	public string Email { get; set; } = "";
	public string Name { get; set; } = "";
	public string Role { get; set; } = "Administrator";
	public string? FirstName { get; set; }
	public string? LastName { get; set; }
	public string? Password { get; set; }
	public string? CurrentPassword { get; set; }
	public Guid Id { get; set; }
	public string? Token { get; set; }
	public ParticipantProfileInput? Profile { get; set; }
	public Guid? ExperimentId { get; set; }
}

public class ParticipantProfileInput
{
	public Guid AccountId { get; set; }

	[Range(18, 120)]
	public int Age { get; set; }
	public DateTimeOffset AgeUpdatedAt { get; set; }
	public string Activity { get; set; } = "";

	[StringLength(120)]
	public string? ActivityOther { get; set; }
	public string? Gender { get; set; }
	public string? ComputerExperience { get; set; }
	public string? WebFrequency { get; set; }
	public bool IsPublic { get; set; }
	public bool AllowExperimentInvitations { get; set; }
}

public sealed class AudienceFilters
{
	public Guid ExperimentId { get; set; }
	public int? MinimumAge { get; set; }
	public int? MaximumAge { get; set; }
	public string? Gender { get; set; }
	public string? Activity { get; set; }
	public string? ComputerExperience { get; set; }
	public string? WebFrequency { get; set; }


	#region Публічні методи

	/// <summary>
	/// Перевіряє відповідність очікуваним даним.
	/// </summary>
	public bool Matches(ParticipantProfileInput p)
	{
		return (!MinimumAge.HasValue || p.Age >= MinimumAge) && (!MaximumAge.HasValue || p.Age <= MaximumAge)
			&& (Gender is null || Gender == p.Gender) && (Activity is null || Activity == p.Activity)
			&& (ComputerExperience is null || ComputerExperience == p.ComputerExperience) && (WebFrequency is null
			|| WebFrequency == p.WebFrequency);
	}

	#endregion
}

public sealed record AudienceCommand(bool IsPublic, AudienceFilters? Filters);

using System.ComponentModel.DataAnnotations;
namespace CognitiveLoad.Contracts;

public sealed class AccountRequest
{
	public string Email { get; set; } = ""; public string Name { get; set; } = ""; public string Role { get; set; } = "Administrator";
	public string? FirstName
	{
		get; set;
	}
	public string? LastName
	{
		get; set;
	}
	public string? Password
	{
		get; set;
	}
	public string? CurrentPassword
	{
		get; set;
	}
	public Guid Id
	{
		get; set;
	}
	public string? Token
	{
		get; set;
	}
	public ParticipantProfileRequest? Profile
	{
		get; set;
	}
	public Guid? ExperimentId
	{
		get; set;
	}
}

public sealed class ParticipantProfileRequest
{
	public Guid AccountId
	{
		get; set;
	}
	[Range(18, 120)]
	public int Age
	{
		get; set;
	}
	public DateTimeOffset AgeUpdatedAt
	{
		get; set;
	}
	public string Activity { get; set; } = "";
	[StringLength(120)]
	public string? ActivityOther
	{
		get; set;
	}
	public string? Gender
	{
		get; set;
	}
	public string? ComputerExperience
	{
		get; set;
	}
	public string? WebFrequency
	{
		get; set;
	}
	public bool IsPublic
	{
		get; set;
	}
	public bool AllowExperimentInvitations
	{
		get; set;
	}
}


public sealed class AudienceFiltersRequest
{
	public Guid ExperimentId
	{
		get; set;
	}
	public int? MinimumAge
	{
		get; set;
	}
	public int? MaximumAge
	{
		get; set;
	}
	public string? Gender
	{
		get; set;
	}
	public string? Activity
	{
		get; set;
	}
	public string? ComputerExperience
	{
		get; set;
	}
	public string? WebFrequency
	{
		get; set;
	}
}

public sealed record AudienceRequest(bool IsPublic, AudienceFiltersRequest? Filters);

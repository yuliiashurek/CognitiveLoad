using A = CognitiveLoad.Application.Accounts;
using C = CognitiveLoad.Contracts;

namespace CognitiveLoad.Api.Mapping;

internal static class AccountMapping
{

	#region Публічні методи

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.AccountCommand ToApplication(C.AccountRequest c)
	{
		return new()
		{
			Email = c.Email,
			Name = c.Name,
			Role = c.Role,
			FirstName = c.FirstName,
			LastName = c.LastName,
			Password = c.Password,
			CurrentPassword = c.CurrentPassword,
			Id = c.Id,
			Token = c.Token,
			ExperimentId = c.ExperimentId,
			Profile = c.Profile is null ? null : new A.ParticipantProfileInput
			{
				AccountId = c.Profile.AccountId,
				Age = c.Profile.Age,
				AgeUpdatedAt = c.Profile.AgeUpdatedAt,
				Activity = c.Profile.Activity,
				ActivityOther = c.Profile.ActivityOther,
				Gender = c.Profile.Gender,
				ComputerExperience = c.Profile.ComputerExperience,
				WebFrequency = c.Profile.WebFrequency,
				IsPublic = c.Profile.IsPublic,
				AllowExperimentInvitations = c.Profile.AllowExperimentInvitations
			}
		};
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.AudienceCommand ToApplication(C.AudienceRequest c)
	{
		return new(c.IsPublic,
			c.Filters is null ? null : new A.AudienceFilters { ExperimentId = c.Filters.ExperimentId,
				MinimumAge = c.Filters.MinimumAge, MaximumAge = c.Filters.MaximumAge, Gender = c.Filters.Gender,
				Activity = c.Filters.Activity, ComputerExperience = c.Filters.ComputerExperience,
				WebFrequency = c.Filters.WebFrequency });
	}

	#endregion
}

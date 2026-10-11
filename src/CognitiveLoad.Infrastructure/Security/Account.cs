using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;

namespace CognitiveLoad.Infrastructure.Security;

public sealed class Account : IdentityUser<Guid>
{
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public bool IsDeleted { get; set; }
    public string? LastMode { get; set; }
    public string? PendingRole { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastMailAt { get; set; }
}

public sealed class ParticipantProfile
{
    public Guid AccountId { get; set; }
    [Range(18, 120)] public int Age { get; set; }
    public DateTimeOffset AgeUpdatedAt { get; set; }
    public string Activity { get; set; } = "";
    [StringLength(120)] public string? ActivityOther { get; set; }
    public string? Gender { get; set; }
    public string? ComputerExperience { get; set; }
    public string? WebFrequency { get; set; }
    public bool IsPublic { get; set; }
    public bool AllowExperimentInvitations { get; set; }
}

public sealed class Invitation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AdministratorId { get; set; }
    public string Email { get; set; } = "";
    public Guid? ExperimentId { get; set; }
    public string Status { get; set; } = "Pending";
    public string DeliveryStatus { get; set; } = "Pending";
    public Guid TokenVersion { get; set; } = Guid.NewGuid();
    public DateTimeOffset ExpiresAt { get; set; } = DateTimeOffset.UtcNow.AddDays(7);
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public Guid? RecipientId { get; set; }
}
public sealed class AdministratorParticipant
{
    public Guid AdministratorId { get; set; }
    public Guid ParticipantId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
public sealed class ExperimentAssignment
{
    public bool IsSelfEnrolled { get; set; }
    public Guid ExperimentId { get; set; }
    public Guid ParticipantId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ExperimentAudience
{
    public Guid ExperimentId { get; set; }
    public int? MinimumAge { get; set; }
    public int? MaximumAge { get; set; }
    public string? Gender { get; set; }
    public string? Activity { get; set; }
    public string? ComputerExperience { get; set; }
    public string? WebFrequency { get; set; }
    public bool Matches(ParticipantProfile p) => (!MinimumAge.HasValue || p.Age >= MinimumAge) && (!MaximumAge.HasValue || p.Age <= MaximumAge)
        && (Gender is null || Gender == p.Gender) && (Activity is null || Activity == p.Activity)
        && (ComputerExperience is null || ComputerExperience == p.ComputerExperience) && (WebFrequency is null || WebFrequency == p.WebFrequency);
}

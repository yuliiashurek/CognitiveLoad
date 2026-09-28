using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Experiments;

public sealed class ExperimentAccessLink : Entity
{
    public const int TokenHashLength = 32;

    private ExperimentAccessLink()
    {
    }

    private ExperimentAccessLink(
        Guid id,
        Guid experimentId,
        byte[] tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset? expiresAt,
        bool isVerification)
        : base(id)
    {
        if (tokenHash.Length != TokenHashLength)
        {
            throw new DomainRuleViolationException(
                $"TokenHash must contain exactly {TokenHashLength} bytes.");
        }

        if (expiresAt.HasValue)
        {
            Guard.Chronological(createdAt, expiresAt.Value, nameof(ExpiresAt));
            if (expiresAt.Value == createdAt)
            {
                throw new DomainRuleViolationException("ExpiresAt must be later than CreatedAt.");
            }
        }

        ExperimentId = Guard.Identifier(experimentId, nameof(ExperimentId));
        TokenHash = tokenHash.ToArray();
        Status = ExperimentAccessLinkStatus.Active;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        IsVerification = isVerification;
    }

    public Guid ExperimentId { get; private set; }

    public byte[] TokenHash { get; private set; } = [];

    public ExperimentAccessLinkStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }
    public bool IsVerification { get; private set; }

    internal static ExperimentAccessLink Create(
        Guid experimentId,
        byte[] tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset? expiresAt,
        bool isVerification = false)
    {
        return new ExperimentAccessLink(
            Guid.NewGuid(),
            experimentId,
            tokenHash,
            createdAt,
            expiresAt,
            isVerification);
    }

    public bool IsUsableAt(DateTimeOffset timestamp)
    {
        return Status == ExperimentAccessLinkStatus.Active
            && (!ExpiresAt.HasValue || timestamp < ExpiresAt.Value);
    }

    public void Revoke(DateTimeOffset revokedAt)
    {
        if (Status != ExperimentAccessLinkStatus.Active)
        {
            throw new DomainRuleViolationException("The access link is already revoked.");
        }

        Guard.Chronological(CreatedAt, revokedAt, nameof(RevokedAt));
        Status = ExperimentAccessLinkStatus.Revoked;
        RevokedAt = revokedAt;
    }
}

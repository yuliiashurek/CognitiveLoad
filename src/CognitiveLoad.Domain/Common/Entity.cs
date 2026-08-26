namespace CognitiveLoad.Domain.Common;

public abstract class Entity : IEquatable<Entity>
{
    protected Entity()
    {
    }

    protected Entity(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolationException("An entity identifier cannot be empty.");
        }

        Id = id;
    }

    public Guid Id { get; private set; }

    public bool Equals(Entity? other)
    {
        return other is not null
            && GetType() == other.GetType()
            && Id != Guid.Empty
            && Id == other.Id;
    }

    public override bool Equals(object? obj) => Equals(obj as Entity);

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);

    public static bool operator ==(Entity? left, Entity? right) => Equals(left, right);

    public static bool operator !=(Entity? left, Entity? right) => !Equals(left, right);
}

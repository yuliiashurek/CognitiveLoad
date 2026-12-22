namespace CognitiveLoad.Domain.Common;

public abstract class Entity : IEquatable<Entity>
{
	public Guid Id { get; private set; }

	public static bool operator ==(Entity? left, Entity? right) => Equals(left, right);
	public static bool operator !=(Entity? left, Entity? right) => !Equals(left, right);

	#region Публічні методи

	/// <summary>
	/// Порівнює сутності за їхніми ідентифікаторами.
	/// </summary>
	public bool Equals(Entity? other)
	{
		return other is not null && GetType() == other.GetType() && Id != Guid.Empty && Id == other.Id;
	}

	/// <summary>
	/// Порівнює сутності за їхніми ідентифікаторами.
	/// </summary>
	public override bool Equals(object? obj)
	{
		return Equals(obj as Entity);
	}

	/// <summary>
	/// Повертає хеш-код ідентифікатора сутності.
	/// </summary>
	public override int GetHashCode()
	{
		return HashCode.Combine(GetType(), Id);
	}

	#endregion


	#region Захищені методи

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

	#endregion
}

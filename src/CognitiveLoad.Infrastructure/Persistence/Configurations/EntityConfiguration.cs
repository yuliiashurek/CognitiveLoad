using CognitiveLoad.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal abstract class EntityConfiguration<TEntity> : IEntityTypeConfiguration<TEntity> where TEntity : Entity
{

	#region Публічні методи

	/// <summary>
	/// Налаштовує структуру та зв'язки даних.
	/// </summary>
	public virtual void Configure(EntityTypeBuilder<TEntity> builder)
	{
		builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
	}

	#endregion
}

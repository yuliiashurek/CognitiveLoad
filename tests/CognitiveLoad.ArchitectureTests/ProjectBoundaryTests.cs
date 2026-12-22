using CognitiveLoad.Application;
using CognitiveLoad.Contracts;
using CognitiveLoad.Domain;
using CognitiveLoad.Infrastructure.Persistence;

namespace CognitiveLoad.ArchitectureTests;

public sealed class ProjectBoundaryTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Core_assemblies_are_loadable».
	/// </summary>
	[Fact]
	public void Core_assemblies_are_loadable()
	{
		Assert.NotNull(typeof(DomainAssemblyMarker).Assembly);
		Assert.NotNull(typeof(ServiceInfoResponse).Assembly);
		Assert.NotNull(typeof(DependencyInjection).Assembly);
		Assert.NotNull(typeof(CognitiveLoadDbContext).Assembly);
	}

	#endregion
}

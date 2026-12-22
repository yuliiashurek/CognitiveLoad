using System.Xml.Linq;
using CognitiveLoad.Application;

namespace CognitiveLoad.ArchitectureTests;

public sealed class DependencyRulesTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Application_has_no_transport_or_infrastructure_reference».
	/// </summary>
	[Fact]
	public void Application_has_no_transport_or_infrastructure_reference()
	{
		var referencesSource = typeof(DependencyInjection).Assembly.GetReferencedAssemblies();
		System.ArgumentNullException.ThrowIfNull(referencesSource, "source");
		var referencesItems = new List<string?>();
		foreach (var item in referencesSource)
		{
			var selectedItem = item.Name;
			referencesItems.Add(selectedItem);
		}

		var references = referencesItems.ToArray();
		Assert.DoesNotContain("CognitiveLoad.Contracts", references);
		Assert.DoesNotContain("CognitiveLoad.Infrastructure", references);
	}

	/// <summary>
	/// Перевіряє сценарій «Api_has_no_direct_infrastructure_reference_or_database_access».
	/// </summary>
	[Fact]
	public void Api_has_no_direct_infrastructure_reference_or_database_access()
	{
		var root = Root();
		Assert.DoesNotContain(typeof(CognitiveLoad.Api.Endpoints.AccountEndpoints).Assembly.GetReferencedAssemblies(),
			DoesNotContainApi_has_no_direct_infrastructure_reference_or_database_access);
		var project = XDocument.Load(Path.Combine(root, "src/CognitiveLoad.Api/CognitiveLoad.Api.csproj"));
		Assert.DoesNotContain(project.Descendants("ProjectReference"),
			DoesNotContainApi_has_no_direct_infrastructure_reference_or_database_access2);
		foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "src/CognitiveLoad.Api"), "*.cs",
			SearchOption.AllDirectories).Where(IsIncluded))
		{
			var source = File.ReadAllText(path);
			Assert.DoesNotContain("CognitiveLoad.Infrastructure", source);
			Assert.DoesNotContain("CognitiveLoadDbContext", source);
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Project_dependency_graph_is_acyclic».
	/// </summary>
	[Fact]
	public void Project_dependency_graph_is_acyclic()
	{
		var graph = Directory.EnumerateFiles(Path.Combine(Root(), "src"), "*.csproj", SearchOption.AllDirectories)
			.ToDictionary(Path.GetFullPath,
			ToDictionaryProject_dependency_graph_is_acyclic);
		var active = new HashSet<string>();
		var finished = new HashSet<string>();
		foreach (var p in graph.Keys)
		{
			VisitProjectDependencies(finished, active, graph, p);
		}
	}

	#endregion


	#region Приватні методи

	private static string Root()
	{
		var dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CognitiveLoad.sln")))
		{
			dir = dir.Parent;
		}

		return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
	}

	private bool DoesNotContainApi_has_no_direct_infrastructure_reference_or_database_access(System.Reflection.AssemblyName x)
	{
		return x.Name == "CognitiveLoad.Infrastructure";
	}

	private bool DoesNotContainApi_has_no_direct_infrastructure_reference_or_database_access2(XElement x)
	{
		return x.Attribute("Include")!.Value.Contains("Infrastructure");
	}

	private bool IsIncluded(string x)
	{
		return !x.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
			&& !x.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar);
	}

	private string[] ToDictionaryProject_dependency_graph_is_acyclic(string p)
	{
		return XDocument.Load(p).Descendants("ProjectReference")
			.Select(x => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(p)!,
			x.Attribute("Include")!.Value.Replace('\\',
			Path.DirectorySeparatorChar)))).ToArray();
	}

	private void VisitProjectDependencies(HashSet<string> finished, HashSet<string> active,
		Dictionary<string, string[]> graph, string p)
	{
		if (finished.Contains(p))
		{
			return;
		}

		Assert.True(active.Add(p), "Dependency cycle: " + p);
		foreach (var next in graph[p])
		{
			VisitProjectDependencies(finished, active, graph, next);
		}

		active.Remove(p);
		finished.Add(p);
	}

	#endregion
}

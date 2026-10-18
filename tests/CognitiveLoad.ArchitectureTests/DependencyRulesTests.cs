using System.Xml.Linq;
using CognitiveLoad.Application;

namespace CognitiveLoad.ArchitectureTests;

public sealed class DependencyRulesTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CognitiveLoad.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void Application_has_no_transport_or_infrastructure_reference()
    {
        var references = typeof(DependencyInjection).Assembly.GetReferencedAssemblies().Select(x => x.Name).ToArray();
        Assert.DoesNotContain("CognitiveLoad.Contracts", references);
        Assert.DoesNotContain("CognitiveLoad.Infrastructure", references);
    }

    [Fact]
    public void Api_has_no_direct_infrastructure_reference_or_database_access()
    {
        var root = Root();
        Assert.DoesNotContain(typeof(CognitiveLoad.Api.Endpoints.AccountEndpoints).Assembly.GetReferencedAssemblies(),
            x => x.Name == "CognitiveLoad.Infrastructure");
        var project = XDocument.Load(Path.Combine(root, "src/CognitiveLoad.Api/CognitiveLoad.Api.csproj"));
        Assert.DoesNotContain(project.Descendants("ProjectReference"), x => x.Attribute("Include")!.Value.Contains("Infrastructure"));
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "src/CognitiveLoad.Api"), "*.cs", SearchOption.AllDirectories)
            .Where(x => !x.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !x.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)))
        {
            var source = File.ReadAllText(path);
            Assert.DoesNotContain("CognitiveLoad.Infrastructure", source);
            Assert.DoesNotContain("CognitiveLoadDbContext", source);
        }
    }

    [Fact]
    public void Project_dependency_graph_is_acyclic()
    {
        var graph = Directory.EnumerateFiles(Path.Combine(Root(), "src"), "*.csproj", SearchOption.AllDirectories)
            .ToDictionary(Path.GetFullPath, p => XDocument.Load(p).Descendants("ProjectReference")
                .Select(x => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(p)!, x.Attribute("Include")!.Value.Replace('\\', Path.DirectorySeparatorChar)))).ToArray());
        var active = new HashSet<string>(); var finished = new HashSet<string>();
        void Visit(string p) { if (finished.Contains(p)) return; Assert.True(active.Add(p), "Dependency cycle: " + p); foreach (var next in graph[p]) Visit(next); active.Remove(p); finished.Add(p); }
        foreach (var p in graph.Keys) Visit(p);
    }
}

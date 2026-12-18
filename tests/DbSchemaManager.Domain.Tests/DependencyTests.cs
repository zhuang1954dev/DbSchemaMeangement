using System.Reflection;

namespace DbSchemaManager.Domain.Tests;

public class DependencyTests
{
    [Fact]
    public void Domain_references_only_framework_assemblies()
    {
        var references = Assembly.Load("DbSchemaManager.Domain").GetReferencedAssemblies();

        Assert.All(references, r => Assert.True(
            r.Name is "netstandard" || r.Name!.StartsWith("System", StringComparison.Ordinal),
            $"Domain 不可引用 {r.Name}"));
    }
}

using System.Reflection;

namespace DbSchemaManager.Application.Tests;

public class DependencyTests
{
    [Fact]
    public void Application_references_only_framework_and_domain()
    {
        var references = Assembly.Load("DbSchemaManager.Application").GetReferencedAssemblies();

        Assert.All(references, r => Assert.True(
            r.Name is "netstandard" or "DbSchemaManager.Domain" || r.Name!.StartsWith("System", StringComparison.Ordinal),
            $"Application 不可引用 {r.Name}"));
    }
}

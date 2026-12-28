using System.Reflection;

namespace SimpleReviewApp.UnitTests;

/// <summary>Keeps dependencies pointing inwards: Infrastructure → Application → Domain.</summary>
public class ArchitectureTests
{
    [Theory]
    [InlineData("SimpleReviewApp.Domain", "SimpleReviewApp.", "Microsoft.", "Azure.")]
    [InlineData("SimpleReviewApp.Application", "SimpleReviewApp.Infrastructure", "SimpleReviewApp.Server", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Azure.")]
    [InlineData("SimpleReviewApp.Infrastructure", "SimpleReviewApp.Server")]
    public void Layer_does_not_reference_forbidden_assemblies(string layer, params string[] forbiddenPrefixes)
    {
        var references = Assembly.Load(layer).GetReferencedAssemblies().Select(a => a.Name!);

        var violations = references.Where(name =>
            forbiddenPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)));

        Assert.Empty(violations);
    }
}

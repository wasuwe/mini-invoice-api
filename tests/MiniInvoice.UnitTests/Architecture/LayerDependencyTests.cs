using System.Reflection;
using FluentAssertions;
using MiniInvoice.Application;
using MiniInvoice.Domain.Documents;

namespace MiniInvoice.UnitTests.Architecture;

public class LayerDependencyTests
{
    private static readonly Assembly DomainAssembly = typeof(DocumentSequence).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(DependencyInjection).Assembly;

    [Theory]
    [InlineData("MiniInvoice.Application")]
    [InlineData("MiniInvoice.Infrastructure")]
    [InlineData("MiniInvoice.Api")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("MongoDB.Driver")]
    public void Domain_does_not_depend_on_outer_layers_or_data_access(string forbidden)
    {
        ReferencedAssemblyNames(DomainAssembly).Should().NotContain(name => name.StartsWith(forbidden));
    }

    [Theory]
    [InlineData("MiniInvoice.Infrastructure")]
    [InlineData("MiniInvoice.Api")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("MongoDB.Driver")]
    public void Application_does_not_depend_on_infrastructure(string forbidden)
    {
        ReferencedAssemblyNames(ApplicationAssembly).Should().NotContain(name => name.StartsWith(forbidden));
    }

    private static IEnumerable<string> ReferencedAssemblyNames(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty);
}

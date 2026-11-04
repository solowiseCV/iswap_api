using ISwaps.Application;
using ISwaps.Domain;

namespace ISwaps.Application.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void Domain_does_not_reference_infrastructure_or_frameworks()
    {
        var references = typeof(DomainAssemblyMarker).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference =>
            reference.Name is "ISwaps.Infrastructure"
                or "Microsoft.AspNetCore"
                or "Microsoft.EntityFrameworkCore");
    }

    [Fact]
    public void Application_does_not_reference_infrastructure()
    {
        var references = typeof(DependencyInjection).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference => reference.Name == "ISwaps.Infrastructure");
    }
}

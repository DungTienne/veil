using System.Reflection;
using Xunit;

namespace Veil.Core.Tests;

public sealed class AssemblySmokeTests
{
    [Fact]
    public void Load_CoreAssembly_ReturnsAssemblyNamedVeilCore()
    {
        // Core has no public types yet, so load it by name instead of via typeof().
        var assembly = Assembly.Load("Veil.Core");

        Assert.Equal("Veil.Core", assembly.GetName().Name);
    }
}

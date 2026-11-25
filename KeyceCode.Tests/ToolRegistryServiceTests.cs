using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class ToolRegistryServiceTests
{
    [Fact]
    public void RegistryContainsTheV1CompilerAndRuntimeProviders()
    {
        var registry = new ToolRegistryService();
        var ids = registry.Providers.Select(provider => provider.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains("dotnet", ids);
        Assert.Contains("python", ids);
        Assert.Contains("node", ids);
        Assert.Contains("gcc", ids);
        Assert.Contains("gpp", ids);
        Assert.Contains("rustc", ids);
        Assert.Contains("java", ids);
        Assert.Contains("git", ids);
    }

    [Fact]
    public void InspectReturnsTheActualDotnetInstallation()
    {
        var result = new ToolRegistryService().Inspect("dotnet");

        Assert.NotNull(result);
        Assert.True(result.Value.Status.IsAvailable, result.Value.Status.Message);
        Assert.False(string.IsNullOrWhiteSpace(result.Value.Status.ResolvedPath));
        Assert.Equal("dotnet", result.Value.Provider.Executable);
    }

    [Fact]
    public void InspectExplainsAnUnknownProviderWithoutGuessing()
    {
        var result = new ToolRegistryService().Inspect("provider-that-does-not-exist");

        Assert.Null(result);
    }

    [Fact]
    public void InspectAllReturnsOneStatusPerRegisteredProvider()
    {
        var registry = new ToolRegistryService();
        var results = registry.InspectAll();

        Assert.Equal(registry.Providers.Count, results.Count);
        Assert.All(results, result => Assert.False(string.IsNullOrWhiteSpace(result.Provider.Purpose)));
    }
}

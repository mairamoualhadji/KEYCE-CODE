using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class TestServiceTests
{
    [Fact]
    public void ResolveTestProject_FindsProjectInDirectory()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var project = new TestService().ResolveTestProject(Path.Combine(root, "KeyceCode.Tests"));
        Assert.EndsWith("KeyceCode.Tests.csproj", project, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolveTestProject_PrefersSolutionInDirectory()
    {
        var directory = Directory.CreateTempSubdirectory("KeyceCodeTestSolution");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Sample.slnx"),
                "<Solution><Project Path=\"Nested\\Sample.csproj\" /></Solution>");
            Directory.CreateDirectory(Path.Combine(directory.FullName, "Nested"));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Nested", "Sample.csproj"), "<Project />");

            var project = new TestService().ResolveTestProject(directory.FullName);

            Assert.EndsWith("Sample.slnx", project, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void ParseDiagnosticsFromOutput_ReturnsClickableLocations()
    {
        var diagnostics = TestService.ParseDiagnosticsFromOutput(
            "Tests/Example.cs(12,7): error CS1002: ; expected\r\nTests/Example.cs(20,3): warning CS0168: unused variable\r\n");

        Assert.Equal(2, diagnostics.Count);
        Assert.Equal("Tests/Example.cs", diagnostics[0].File);
        Assert.Equal(12, diagnostics[0].Line);
        Assert.Equal(7, diagnostics[0].Column);
        Assert.True(diagnostics[0].IsError);
        Assert.False(diagnostics[1].IsError);
    }

    [Fact]
    public async Task RunAsync_CancellationStopsTheTestProcess()
    {
        var project = new TestService().ResolveTestProject(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "KeyceCode.Tests"));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(25));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new TestService().RunAsync(project, cancellation.Token));
    }
}

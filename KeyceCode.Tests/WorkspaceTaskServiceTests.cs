using KeyceCode.Models;
using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class WorkspaceTaskServiceTests
{
    [Fact]
    public void SaveAndLoadPreservesVariablesAndDependencies()
    {
        var workspace = CreateWorkspace();
        var expected = new WorkspaceTask("build", "dotnet build", DependsOn: ["prepare"], Environment: new Dictionary<string, string> { ["MODE"] = "Release" });
        var service = new WorkspaceTaskService();

        service.Save(workspace, [new WorkspaceTask("prepare", "dotnet --version"), expected]);
        var actual = service.Load(workspace).Single(task => task.Name == "build");

        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Command, actual.Command);
        Assert.Equal(expected.DependsOn, actual.DependsOn);
        Assert.Equal(expected.Environment, actual.Environment);
    }

    [Fact]
    public async Task RunExecutesDependenciesBeforeTheRequestedTask()
    {
        var workspace = CreateWorkspace();
        var service = new WorkspaceTaskService();
        service.Save(workspace, [
            new WorkspaceTask("prepare", "dotnet --version"),
            new WorkspaceTask("build", "dotnet --version", DependsOn: ["prepare"])
        ]);

        var result = await service.RunAsync(workspace, "build");

        Assert.True(result.Success, result.Output);
        Assert.Equal(["prepare", "build"], result.ExecutedTasks);
    }

    [Fact]
    public async Task CircularDependenciesAreRejected()
    {
        var workspace = CreateWorkspace();
        var service = new WorkspaceTaskService();
        service.Save(workspace, [new WorkspaceTask("a", "dotnet --version", DependsOn: ["b"]), new WorkspaceTask("b", "dotnet --version", DependsOn: ["a"])]);

        await Assert.ThrowsAsync<InvalidDataException>(() => service.RunAsync(workspace, "a"));
    }

    [Fact]
    public async Task VariablesAreExpandedInTheCommand()
    {
        var workspace = CreateWorkspace();
        var service = new WorkspaceTaskService();
        service.Save(workspace, [new WorkspaceTask("version", "dotnet --version", Environment: new Dictionary<string, string> { ["TOOL"] = "dotnet" })]);

        var result = await service.RunAsync(workspace, "version");

        Assert.True(result.Success, result.Output);
        Assert.Contains("dotnet", result.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CancellationStopsAnInProgressTask()
    {
        var workspace = CreateWorkspace();
        var service = new WorkspaceTaskService();
        service.Save(workspace, [new WorkspaceTask("sleep", "powershell -NoProfile -Command \"Start-Sleep -Seconds 5\"")]);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync(workspace, "sleep", cancellation.Token));
    }

    private static string CreateWorkspace()
    {
        var path = Path.Combine(Path.GetTempPath(), "KeyceCodeTaskTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}

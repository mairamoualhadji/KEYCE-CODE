using KeyceCode.Models;
using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class WorkspaceProfileServiceTests
{
    [Fact]
    public void MissingConfigurationReturnsSafeDotnetDefaults()
    {
        var workspace = CreateWorkspace();
        var profiles = new WorkspaceProfileService().Load(workspace);

        var profile = Assert.Single(profiles);
        Assert.Equal("C# (.NET)", profile.Name);
        Assert.Equal("dotnet build", profile.BuildCommand);
    }

    [Fact]
    public void SaveAndLoadRoundTripPreservesAllWorkspaceCommands()
    {
        var workspace = CreateWorkspace();
        var expected = new WorkspaceExecutionProfile(
            "Tests rapides", "dotnet build --no-restore", "dotnet run", "dotnet test --no-restore", "dotnet run --configuration Debug", "src");
        var service = new WorkspaceProfileService();

        var path = service.Save(workspace, [expected]);
        var actual = Assert.Single(service.Load(workspace));

        Assert.True(File.Exists(path));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void DuplicateNamesAreRejectedBeforeWriting()
    {
        var workspace = CreateWorkspace();
        var service = new WorkspaceProfileService();
        var profiles = new[] { WorkspaceProfileService.CreateDefault(), WorkspaceProfileService.CreateDefault() };

        Assert.Throws<InvalidDataException>(() => service.Save(workspace, profiles));
        Assert.False(File.Exists(service.GetConfigurationPath(workspace)));
    }

    [Fact]
    public void InvalidJsonProducesAnActionableError()
    {
        var workspace = CreateWorkspace();
        var service = new WorkspaceProfileService();
        var path = service.GetConfigurationPath(workspace);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "not-json");

        var error = Assert.Throws<InvalidDataException>(() => service.Load(workspace));
        Assert.Contains("Profils KEYCE CODE invalides", error.Message);
    }

    [Fact]
    public void ActiveProfileIsValidatedAndPersistedSeparately()
    {
        var workspace = CreateWorkspace();
        var service = new WorkspaceProfileService();
        service.Save(workspace, [
            WorkspaceProfileService.CreateDefault(),
            new WorkspaceExecutionProfile("Python", "python -m compileall .", "python main.py", "pytest", "python -m pdb main.py")]);

        Assert.Equal("Python", service.SetActive(workspace, "Python"));
        Assert.Equal("Python", service.GetActiveName(workspace));
        Assert.Equal("Python", service.LoadActive(workspace).Name);
        Assert.Throws<KeyNotFoundException>(() => service.SetActive(workspace, "Absent"));
    }

    [Fact]
    public void LoadActiveFallsBackWhenSelectionIsMissingOrStale()
    {
        var workspace = CreateWorkspace();
        var service = new WorkspaceProfileService();
        service.Save(workspace, [
            new WorkspaceExecutionProfile("Premier", "build", "run", "test", "debug"),
            new WorkspaceExecutionProfile("Second", "build2", "run2", "test2", "debug2")]);

        Assert.Equal("Premier", service.LoadActive(workspace).Name);
        File.WriteAllText(Path.Combine(workspace, ".keyce", WorkspaceProfileService.ActiveProfileFileName), "Ancien profil");
        Assert.Equal("Premier", service.LoadActive(workspace).Name);
    }

    [Fact]
    public async Task ActiveProfileTestCommandCanRunInWorkspace()
    {
        var workspace = CreateWorkspace();
        var profile = new WorkspaceExecutionProfile("Probe", "build", "run", "dotnet --version", "debug");

        var result = await new WorkspaceTaskService().RunProfileTestAsync(workspace, profile);

        Assert.True(result.Success, result.Output);
        Assert.Contains("dotnet", result.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["Probe"], result.ExecutedTasks);
    }

    [Fact]
    public void SuggestProfiles_DetectsPythonAndCppFilesInWorkspace()
    {
        var workspace = CreateWorkspace();
        File.WriteAllText(Path.Combine(workspace, "main.py"), "print(1)");
        File.WriteAllText(Path.Combine(workspace, "app.cpp"), "int main() { return 0; }");

        var suggested = new WorkspaceProfileService().SuggestProfiles(workspace);

        Assert.Contains(suggested, profile => profile.Name == "Python");
        Assert.Contains(suggested, profile => profile.Name == "C++ (G++)");
    }

    private static string CreateWorkspace()
    {
        var path = Path.Combine(Path.GetTempPath(), "KeyceCodeProfileTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}

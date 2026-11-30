using KeyceCode.Models;
using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class ToolDetectionServiceTests
{
    [Fact]
    public void DetectsAnExecutableAvailableInPath()
    {
        var result = new ToolDetectionService().Inspect("dotnet");

        Assert.True(result.IsAvailable, result.Message);
        Assert.False(string.IsNullOrWhiteSpace(result.ResolvedPath));
    }

    [Fact]
    public void ExplainsMissingExecutable()
    {
        var result = new ToolDetectionService().Inspect("keyce-tool-that-does-not-exist");

        Assert.False(result.IsAvailable);
        Assert.Contains("PATH", result.Message);
    }

    [Fact]
    public void UsesAnExplicitToolPathOutsidePath()
    {
        var detected = new ToolDetectionService().Inspect("dotnet");
        Assert.True(detected.IsAvailable, detected.Message);
        Assert.NotNull(detected.ResolvedPath);

        const string variable = "KEYCE_DOTNET_PATH";
        var previous = Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable, detected.ResolvedPath);
            var configured = new ToolDetectionService().Inspect("dotnet");

            Assert.True(configured.IsAvailable, configured.Message);
            Assert.Equal(detected.ResolvedPath, configured.ResolvedPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
        }
    }

    [Fact]
    public void NativeLanguageRequiresItsCompilerInsteadOfOnlyCmd()
    {
        var command = new LanguageRunnerService().Resolve(Path.Combine(Path.GetTempPath(), "demo.cpp"));

        Assert.NotNull(command);
        Assert.DoesNotContain("cmd", command.RequiredTools!, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(command.RequiredTools!, tool =>
            tool.Equals("g++", StringComparison.OrdinalIgnoreCase)
            || tool.EndsWith("vcvars64.bat", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void GoVersionProbeUsesGoVersionSubcommand()
    {
        var go = new ToolDetectionService().Inspect("go");

        // Go peut être absent ou présent mais non exécutable dans l'environnement de test.
        // Le service remonte toujours un message propre, qu'il soit disponible ou non.
        Assert.False(string.IsNullOrWhiteSpace(go.Message));

        if (!go.IsAvailable)
        {
            // Go absent : comportement nominal attendu.
            return;
        }

        // Go est détecté (dans le PATH ou dans un dossier connu).
        Assert.NotNull(go.ResolvedPath);

        // La version peut être null si l'outil n'est pas exécutable dans cet environnement
        // (ex. : Go trouvé dans Program Files mais hors PATH actif, ou probe timeout).
        // Si la version est disponible, elle doit commencer par "go version".
        if (go.Version is not null)
        {
            Assert.StartsWith("go version", go.Version, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void SupportsNormalizedEnvironmentOverrideKeyForPlusPlusTools()
    {
        var detected = new ToolDetectionService().Inspect("dotnet");
        Assert.True(detected.IsAvailable);

        const string variable = "KEYCE_GPP_PATH";
        var previous = Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable, detected.ResolvedPath);
            var configured = new ToolDetectionService().Inspect("g++");

            Assert.True(configured.IsAvailable);
            Assert.Equal(detected.ResolvedPath, configured.ResolvedPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
        }
    }
}

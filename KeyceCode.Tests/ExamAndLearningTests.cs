using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class ExamAndLearningTests
{
    [Theory]
    [InlineData("CS1002", "point-virgule")]
    [InlineData("PYTHON", "traceback")]
    [InlineData("GO", ":=")]
    [InlineData("RUST", "rustc")]
    [InlineData("GCC", "#include")]
    [InlineData("JS", "accolades")]
    [InlineData("UNKNOWN_CODE", "isolez")]
    public void LearningHintService_ReturnsTargetedPedagogicalHint(string code, string expectedFragment)
    {
        var service = new LearningHintService();
        var hint = service.GetHint(code);
        Assert.Contains(expectedFragment, hint, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExamPolicyService_BlocksAllRestrictedFeaturesWhenExamModeIsActive()
    {
        var service = new ExamPolicyService(Path.Combine(Path.GetTempPath(), $"exam_test_{Guid.NewGuid():N}.log"));

        Assert.False(service.IsFeatureBlocked("IA", examModeActive: false));
        Assert.False(service.IsFeatureBlocked("TERMINAL", examModeActive: false));

        Assert.True(service.IsFeatureBlocked("IA", examModeActive: true));
        Assert.True(service.IsFeatureBlocked("TERMINAL", examModeActive: true));
        Assert.True(service.IsFeatureBlocked("EXTENSIONS", examModeActive: true));
        Assert.True(service.IsFeatureBlocked("CLIPBOARD", examModeActive: true));
    }

    [Fact]
    public void ExamPolicyService_RespectsCustomPolicyAndRecordsAuditLog()
    {
        var logPath = Path.Combine(Path.GetTempPath(), $"exam_audit_{Guid.NewGuid():N}.log");
        try
        {
            var service = new ExamPolicyService(logPath)
            {
                Policy = new ExamPolicy(DisableAi: true, DisableTerminal: false, DisableExtensions: true, DisableClipboard: true)
            };

            Assert.True(service.IsFeatureBlocked("IA", examModeActive: true));
            Assert.False(service.IsFeatureBlocked("TERMINAL", examModeActive: true));

            service.RecordEvent("EXAM_START", "Session test");
            service.RecordEvent("BLOCKED", "Tentative IA");

            var entries = service.ReadAuditLog();
            Assert.Equal(2, entries.Count);
            Assert.Contains("EXAM_START", entries[0]);
            Assert.Contains("BLOCKED", entries[1]);
        }
        finally
        {
            if (File.Exists(logPath)) File.Delete(logPath);
        }
    }

    [Fact]
    public void CommandRegistry_HidesAiAndExtensionCommandsInExamMode()
    {
        var registry = new CommandRegistryService();
        registry.Register("Projet", "Compiler", () => { }, hiddenInExamMode: false);
        registry.Register("IA", "Ouvrir l’assistant", () => { }, hiddenInExamMode: true);
        registry.Register("Extensions", "Installer", () => { }, hiddenInExamMode: true);

        var normal = registry.GetPaletteEntries(examMode: false);
        var exam = registry.GetPaletteEntries(examMode: true);

        Assert.Equal(3, normal.Count);
        Assert.Single(exam);
        Assert.Contains("Compiler", exam[0].Label);
    }
}

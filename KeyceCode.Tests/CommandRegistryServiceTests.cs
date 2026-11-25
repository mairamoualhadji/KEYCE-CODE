using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class CommandRegistryServiceTests
{
    [Fact]
    public void Register_BuildsFormattedPaletteEntriesAndFiltersExamMode()
    {
        var registry = new CommandRegistryService();
        var executed = false;

        registry.Register("Fichier", "Ouvrir…", () => executed = true, "Ctrl+O");
        registry.Register("IA", "Configurer Gemini/Groq…", () => { }, hiddenInExamMode: true);

        var normalEntries = registry.GetPaletteEntries(examMode: false);
        var examEntries = registry.GetPaletteEntries(examMode: true);

        Assert.Equal(2, normalEntries.Count);
        Assert.Equal("Fichier : Ouvrir (Ctrl+O)", normalEntries[0].Label);
        var singleExamEntry = Assert.Single(examEntries);
        Assert.Equal("Fichier : Ouvrir (Ctrl+O)", singleExamEntry.Label);

        normalEntries[0].Action();
        Assert.True(executed);
    }
}

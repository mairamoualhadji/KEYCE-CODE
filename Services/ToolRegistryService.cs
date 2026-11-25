using KeyceCode.Models;

namespace KeyceCode.Services;

/// <summary>
/// Registre unique des outils externes utilisés par KEYCE CODE.
/// Le registre décrit les fournisseurs attendus ; leur présence et leur version
/// sont toujours vérifiées par ToolDetectionService au moment de l'utilisation.
/// </summary>
public sealed class ToolRegistryService
{
    private readonly ToolDetectionService detector;

    public ToolRegistryService(ToolDetectionService? detector = null)
    {
        this.detector = detector ?? new ToolDetectionService();
    }

    public IReadOnlyList<ToolProvider> Providers { get; } =
    [
        new("dotnet", ".NET SDK", "dotnet", "Compiler et exécuter les projets C#"),
        new("python", "Python", "python", "Exécuter les scripts Python"),
        new("node", "Node.js", "node", "Exécuter JavaScript et TypeScript"),
        new("php", "PHP", "php", "Exécuter les scripts PHP"),
        new("java", "Java", "java", "Exécuter les programmes Java"),
        new("javac", "Java compiler", "javac", "Compiler les programmes Java"),
        new("go", "Go", "go", "Compiler et exécuter les programmes Go"),
        new("rustc", "Rust", "rustc", "Compiler les programmes Rust"),
        new("gcc", "GCC", "gcc", "Compiler les programmes C"),
        new("gpp", "G++", "g++", "Compiler les programmes C++"),
        new("ruby", "Ruby", "ruby", "Exécuter les scripts Ruby"),
        new("lua", "Lua", "lua", "Exécuter les scripts Lua"),
        new("perl", "Perl", "perl", "Exécuter les scripts Perl"),
        new("powershell", "PowerShell", "powershell", "Exécuter les scripts PowerShell"),
        new("bash", "Git Bash", "bash", "Exécuter les scripts Shell (.sh)"),
        new("git", "Git", "git", "Gérer les dépôts Git")
    ];

    public IReadOnlyList<(ToolProvider Provider, ToolStatus Status)> InspectAll()
        => Providers.Select(provider => (provider, detector.Inspect(provider.Executable))).ToArray();

    public (ToolProvider Provider, ToolStatus Status)? Inspect(string id)
    {
        var provider = Providers.FirstOrDefault(candidate =>
            candidate.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        return provider is null ? null : (provider, detector.Inspect(provider.Executable));
    }
}

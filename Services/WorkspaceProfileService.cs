using System.Text.Json;
using System.Text.Json.Serialization;
using KeyceCode.Models;

namespace KeyceCode.Services;

/// <summary>
/// Charge et sauvegarde les profils Build/Run/Test/Debug d'un workspace.
/// Les profils sont des données de configuration et ne sont jamais exécutés
/// implicitement par ce service.
/// </summary>
public sealed class WorkspaceProfileService
{
    public const string ConfigurationDirectoryName = ".keyce";
    public const string ConfigurationFileName = "profiles.json";
    public const string ActiveProfileFileName = "active-profile.txt";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string GetConfigurationPath(string workspacePath)
    {
        var root = ValidateWorkspace(workspacePath);
        return Path.Combine(root, ConfigurationDirectoryName, ConfigurationFileName);
    }

    public IReadOnlyList<WorkspaceExecutionProfile> Load(string workspacePath)
    {
        var path = GetConfigurationPath(workspacePath);
        if (!File.Exists(path)) return [CreateDefault()];

        try
        {
            var json = File.ReadAllText(path);
            var profiles = JsonSerializer.Deserialize<List<WorkspaceExecutionProfile>>(json, JsonOptions);
            return profiles is { Count: > 0 } ? Validate(profiles) : [CreateDefault()];
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Profils KEYCE CODE invalides : {path}", ex);
        }
    }

    public string Save(string workspacePath, IEnumerable<WorkspaceExecutionProfile> profiles)
    {
        var root = ValidateWorkspace(workspacePath);
        var validated = Validate(profiles).ToArray();
        if (validated.Length == 0) throw new ArgumentException("Au moins un profil est requis.", nameof(profiles));

        var directory = Path.Combine(root, ConfigurationDirectoryName);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, ConfigurationFileName);
        var temporaryPath = path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(validated, JsonOptions));
        File.Move(temporaryPath, path, overwrite: true);
        return path;
    }

    public WorkspaceExecutionProfile LoadActive(string workspacePath)
    {
        var profiles = Load(workspacePath);
        var activeName = GetActiveName(workspacePath);
        return profiles.FirstOrDefault(profile =>
                   string.Equals(profile.Name, activeName, StringComparison.OrdinalIgnoreCase))
               ?? profiles[0];
    }

    public string SetActive(string workspacePath, string profileName)
    {
        if (string.IsNullOrWhiteSpace(profileName))
            throw new ArgumentException("Le nom du profil actif est obligatoire.", nameof(profileName));

        var profiles = Load(workspacePath);
        var profile = profiles.FirstOrDefault(item =>
            string.Equals(item.Name, profileName.Trim(), StringComparison.OrdinalIgnoreCase));
        if (profile is null)
            throw new KeyNotFoundException($"Profil workspace introuvable : {profileName.Trim()}");

        var root = ValidateWorkspace(workspacePath);
        var directory = Path.Combine(root, ConfigurationDirectoryName);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, ActiveProfileFileName);
        var temporaryPath = path + ".tmp";
        File.WriteAllText(temporaryPath, profile.Name);
        File.Move(temporaryPath, path, overwrite: true);
        return profile.Name;
    }

    public string? GetActiveName(string workspacePath)
    {
        var root = ValidateWorkspace(workspacePath);
        var path = Path.Combine(root, ConfigurationDirectoryName, ActiveProfileFileName);
        return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
    }

    public static WorkspaceExecutionProfile CreateDefault()
        => new("C# (.NET)", "dotnet build", "dotnet run", "dotnet test", "dotnet run");

    /// <summary>Retourne les modèles de profils disponibles pour les principaux langages V1.</summary>
    public static IReadOnlyList<WorkspaceExecutionProfile> GetBuiltInPresets() =>
    [
        CreateDefault(),
        new("Python", "python -m compileall .", "python main.py", "python -m unittest", "python -m pdb main.py"),
        new("C (GCC)", "gcc main.c -o app.exe", "cmd /c gcc main.c -o app.exe && app.exe", "ctest --output-on-failure", "gdb app.exe"),
        new("C++ (G++)", "g++ main.cpp -o app.exe", "cmd /c g++ main.cpp -o app.exe && app.exe", "ctest --output-on-failure", "gdb app.exe"),
        new("Node.js", "node --check index.js", "node index.js", "npm test", "node --inspect index.js"),
        new("TypeScript", "tsc --noEmit", "node --experimental-strip-types index.ts", "npm test", "node --inspect --experimental-strip-types index.ts"),
        new("Java", "javac *.java", "java Main", "mvn test", "java Main"),
        new("Go", "go build ./...", "go run .", "go test ./...", "go run ."),
        new("Rust (Cargo)", "cargo build", "cargo run", "cargo test", "cargo run"),
        new("PHP", "php -l index.php", "php index.php", "phpunit", "php index.php")
    ];

    /// <summary>Suggère des profils pertinents selon les fichiers présents dans le workspace.</summary>
    public IReadOnlyList<WorkspaceExecutionProfile> SuggestProfiles(string workspacePath)
    {
        var root = ValidateWorkspace(workspacePath);
        var entries = Directory.EnumerateFiles(root, "*", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .Where(name => name is not null)
            .Cast<string>()
            .ToArray();

        bool HasExt(params string[] extensions) => entries.Any(file =>
            extensions.Any(ext => file.EndsWith(ext, StringComparison.OrdinalIgnoreCase)));

        var suggestions = new List<WorkspaceExecutionProfile>();
        if (HasExt(".csproj", ".sln", ".slnx")) suggestions.Add(CreateDefault());
        if (HasExt(".py") || entries.Any(f => f.Equals("pyproject.toml", StringComparison.OrdinalIgnoreCase)))
            suggestions.Add(GetBuiltInPresets().First(p => p.Name == "Python"));
        if (HasExt(".c"))
            suggestions.Add(GetBuiltInPresets().First(p => p.Name == "C (GCC)"));
        if (HasExt(".cpp", ".cc", ".cxx"))
            suggestions.Add(GetBuiltInPresets().First(p => p.Name == "C++ (G++)"));
        if (entries.Any(f => f.Equals("package.json", StringComparison.OrdinalIgnoreCase)) || HasExt(".js", ".mjs"))
            suggestions.Add(GetBuiltInPresets().First(p => p.Name == "Node.js"));
        if (HasExt(".ts", ".tsx"))
            suggestions.Add(GetBuiltInPresets().First(p => p.Name == "TypeScript"));
        if (HasExt(".java"))
            suggestions.Add(GetBuiltInPresets().First(p => p.Name == "Java"));
        if (entries.Any(f => f.Equals("go.mod", StringComparison.OrdinalIgnoreCase)) || HasExt(".go"))
            suggestions.Add(GetBuiltInPresets().First(p => p.Name == "Go"));
        if (entries.Any(f => f.Equals("Cargo.toml", StringComparison.OrdinalIgnoreCase)) || HasExt(".rs"))
            suggestions.Add(GetBuiltInPresets().First(p => p.Name == "Rust (Cargo)"));
        if (HasExt(".php"))
            suggestions.Add(GetBuiltInPresets().First(p => p.Name == "PHP"));

        return suggestions.Count > 0 ? suggestions : [CreateDefault()];
    }

    private static IReadOnlyList<WorkspaceExecutionProfile> Validate(IEnumerable<WorkspaceExecutionProfile> profiles)
    {
        var result = profiles.ToArray();
        if (result.Any(profile => string.IsNullOrWhiteSpace(profile.Name)
            || string.IsNullOrWhiteSpace(profile.BuildCommand)
            || string.IsNullOrWhiteSpace(profile.RunCommand)
            || string.IsNullOrWhiteSpace(profile.TestCommand)
            || string.IsNullOrWhiteSpace(profile.DebugCommand)))
            throw new InvalidDataException("Chaque profil doit définir un nom et les commandes Build, Run, Test et Debug.");

        if (result.Select(profile => profile.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != result.Length)
            throw new InvalidDataException("Les noms de profils doivent être uniques dans un workspace.");

        return result;
    }

    private static string ValidateWorkspace(string workspacePath)
    {
        if (string.IsNullOrWhiteSpace(workspacePath))
            throw new ArgumentException("Le workspace est obligatoire.", nameof(workspacePath));

        var root = Path.GetFullPath(workspacePath.Trim());
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Workspace introuvable : {root}");
        return root;
    }
}

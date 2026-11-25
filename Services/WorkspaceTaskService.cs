using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using KeyceCode.Models;

namespace KeyceCode.Services;

/// <summary>Persiste et exécute les tâches déclarées par un workspace.</summary>
public sealed partial class WorkspaceTaskService
{
    public const string ConfigurationDirectoryName = ".keyce";
    public const string ConfigurationFileName = "tasks.json";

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

    public IReadOnlyList<WorkspaceTask> Load(string workspacePath)
    {
        var path = GetConfigurationPath(workspacePath);
        if (!File.Exists(path)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<WorkspaceTask>>(File.ReadAllText(path), JsonOptions) ?? [];
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Tâches KEYCE CODE invalides : {path}", ex);
        }
    }

    public string Save(string workspacePath, IEnumerable<WorkspaceTask> tasks)
    {
        var root = ValidateWorkspace(workspacePath);
        var values = Validate(tasks).ToArray();
        var directory = Path.Combine(root, ConfigurationDirectoryName);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, ConfigurationFileName);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(values, JsonOptions));
        File.Move(temporary, path, true);
        return path;
    }

    public async Task<WorkspaceTaskResult> RunAsync(
        string workspacePath,
        string taskName,
        CancellationToken cancellationToken = default)
    {
        var root = ValidateWorkspace(workspacePath);
        var tasks = Validate(Load(root)).ToDictionary(task => task.Name, StringComparer.OrdinalIgnoreCase);
        var executed = new List<string>();
        var output = new System.Text.StringBuilder();
        var diagnostics = new List<BuildDiagnostic>();
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var exitCode = await RunOneAsync(taskName, tasks, root, executed, output, diagnostics, visiting, cancellationToken);
        return new WorkspaceTaskResult(taskName, exitCode, output.ToString(), diagnostics, executed);
    }

    public async Task<WorkspaceTaskResult> RunProfileTestAsync(
        string workspacePath,
        WorkspaceExecutionProfile profile,
        CancellationToken cancellationToken = default)
        => await RunProfileCommandAsync(workspacePath, profile, "Test", profile.TestCommand, cancellationToken);

    public async Task<WorkspaceTaskResult> RunProfileCommandAsync(
        string workspacePath,
        WorkspaceExecutionProfile profile,
        string stage,
        string command,
        CancellationToken cancellationToken = default)
    {
        var root = ValidateWorkspace(workspacePath);
        var (executable, arguments) = SplitCommand(command);
        var result = await ProcessRunner.RunAsync(executable, arguments, root, cancellationToken);
        var diagnostics = BuildDiagnosticParser.Parse(result.Output).ToList();
        var output = $"> [{stage}] {command}{Environment.NewLine}{result.Output}{Environment.NewLine}(code de sortie : {result.ExitCode}){Environment.NewLine}";
        return new WorkspaceTaskResult(profile.Name, result.ExitCode, output, diagnostics, [profile.Name]);
    }

    private static async Task<int> RunOneAsync(
        string name,
        IReadOnlyDictionary<string, WorkspaceTask> tasks,
        string root,
        List<string> executed,
        System.Text.StringBuilder output,
        List<BuildDiagnostic> diagnostics,
        HashSet<string> visiting,
        CancellationToken cancellationToken)
    {
        if (!tasks.TryGetValue(name, out var task)) throw new InvalidDataException($"Tâche inconnue : {name}");
        if (!visiting.Add(name)) throw new InvalidDataException($"Dépendance circulaire détectée autour de « {name} ».");

        foreach (var dependency in task.DependsOn ?? [])
        {
            var dependencyCode = await RunOneAsync(dependency, tasks, root, executed, output, diagnostics, visiting, cancellationToken);
            if (dependencyCode != 0) { visiting.Remove(name); return dependencyCode; }
        }

        var command = Expand(task.Command, task.Environment);
        var (executable, arguments) = SplitCommand(command);
        var workingDirectory = string.IsNullOrWhiteSpace(task.WorkingDirectory)
            ? root
            : Path.GetFullPath(Expand(task.WorkingDirectory, task.Environment), root);
        if (!Directory.Exists(workingDirectory)) throw new DirectoryNotFoundException($"Dossier de tâche introuvable : {workingDirectory}");

        var result = await ProcessRunner.RunAsync(executable, arguments, workingDirectory, cancellationToken);
        output.AppendLine($"> {command}");
        output.Append(result.Output);
        output.AppendLine($"(code de sortie : {result.ExitCode})");
        diagnostics.AddRange(BuildDiagnosticParser.Parse(result.Output));
        executed.Add(name);
        visiting.Remove(name);
        return result.ExitCode;
    }

    private static IReadOnlyList<WorkspaceTask> Validate(IEnumerable<WorkspaceTask> tasks)
    {
        var values = tasks.ToArray();
        if (values.Any(task => string.IsNullOrWhiteSpace(task.Name) || string.IsNullOrWhiteSpace(task.Command)))
            throw new InvalidDataException("Chaque tâche doit définir un nom et une commande.");
        if (values.Select(task => task.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != values.Length)
            throw new InvalidDataException("Les noms de tâches doivent être uniques.");
        return values;
    }

    private static string Expand(string value, IReadOnlyDictionary<string, string>? variables)
        => VariableRegex().Replace(value, match => variables is not null && variables.TryGetValue(match.Groups[1].Value, out var local)
            ? local
            : Environment.GetEnvironmentVariable(match.Groups[1].Value) ?? match.Value);

    private static (string Executable, string Arguments) SplitCommand(string command)
    {
        var trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            var end = trimmed.IndexOf('"', 1);
            if (end > 0) return (trimmed[1..end], trimmed[(end + 1)..].Trim());
        }
        var separator = trimmed.IndexOfAny([' ', '\t']);
        return separator < 0 ? (trimmed, string.Empty) : (trimmed[..separator], trimmed[(separator + 1)..].Trim());
    }

    private static string ValidateWorkspace(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Le workspace est obligatoire.", nameof(path));
        var root = Path.GetFullPath(path.Trim());
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Workspace introuvable : {root}");
        return root;
    }

    [GeneratedRegex(@"\$\(([^)]+)\)")]
    private static partial Regex VariableRegex();
}

namespace KeyceCode.Models;

/// <summary>Commande nommée d'un workspace, avec variables et dépendances explicites.</summary>
public sealed record WorkspaceTask(
    string Name,
    string Command,
    string? WorkingDirectory = null,
    IReadOnlyList<string>? DependsOn = null,
    IReadOnlyDictionary<string, string>? Environment = null);

public sealed record WorkspaceTaskResult(
    string TaskName,
    int ExitCode,
    string Output,
    IReadOnlyList<BuildDiagnostic> Diagnostics,
    IReadOnlyList<string> ExecutedTasks)
{
    public bool Success => ExitCode == 0;
}

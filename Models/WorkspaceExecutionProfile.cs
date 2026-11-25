namespace KeyceCode.Models;

/// <summary>Commandes de cycle de vie configurées pour un workspace.</summary>
public sealed record WorkspaceExecutionProfile(
    string Name,
    string BuildCommand,
    string RunCommand,
    string TestCommand,
    string DebugCommand,
    string? WorkingDirectory = null);

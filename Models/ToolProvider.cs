namespace KeyceCode.Models;

/// <summary>Décrit un outil externe que KEYCE CODE peut détecter.</summary>
public sealed record ToolProvider(
    string Id,
    string DisplayName,
    string Executable,
    string Purpose);

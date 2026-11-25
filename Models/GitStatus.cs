namespace KeyceCode.Models;

public sealed record GitFileStatus(string IndexStatus, string WorkTreeStatus, string Path)
{
    public string Display => $"{IndexStatus}{WorkTreeStatus} {Path}";

    public bool IsConflict =>
        IndexStatus is "U" or "A" && WorkTreeStatus is "U" or "A" ||
        IndexStatus is "U" or "D" && WorkTreeStatus is "U" or "D" ||
        IndexStatus == "U" || WorkTreeStatus == "U";
}

public sealed record GitStatusSnapshot(string Branch, IReadOnlyList<GitFileStatus> Files);
public sealed record GitConflict(string Path, string IndexStatus, string WorkTreeStatus)
{
    public string Message => $"Conflit à résoudre : {Path}";
}

public enum GitConflictResolution
{
    Ours,
    Theirs,
    MarkResolved
}
public sealed record GitBranch(string Name, bool IsCurrent);
public sealed record GitCommit(string Hash, string Author, DateTimeOffset Date, string Subject);

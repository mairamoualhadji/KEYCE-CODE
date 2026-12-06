using System.Diagnostics;
using KeyceCode.Models;

namespace KeyceCode.Services;

public sealed class GitService
{
    private readonly string workingDirectory;
    private readonly Func<string?>? credentialStore;

    public GitService(string workingDirectory, Func<string?>? credentialStore = null)
    {
        this.workingDirectory = ResolveRepositoryDirectory(workingDirectory);
        this.credentialStore = credentialStore;
    }

    public string WorkingDirectory => workingDirectory;

    private static string ResolveRepositoryDirectory(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (HasGitMetadata(fullPath)) return fullPath;

        // Workspace containers can hold the actual checkout one level below
        // (for example Keyce_code/KeyceCode-interface). Use it only when the
        // choice is unambiguous; do not guess between multiple repositories.
        try
        {
            var nestedRepositories = Directory.EnumerateDirectories(fullPath)
                .Where(directory => !Path.GetFileName(directory).StartsWith(".", StringComparison.Ordinal))
                .Where(HasGitMetadata)
                .Take(2)
                .ToArray();
            if (nestedRepositories.Length == 1) return Path.GetFullPath(nestedRepositories[0]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        return fullPath;
    }

    private static bool HasGitMetadata(string directory) =>
        Directory.Exists(Path.Combine(directory, ".git")) || File.Exists(Path.Combine(directory, ".git"));

    public async Task<GitStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var branch = (await RunAsync(["branch", "--show-current"], cancellationToken)).StdOut.Trim();
        var result = await RunAsync(["status", "--porcelain=v1"], cancellationToken);
        if (result.ExitCode != 0) throw new InvalidOperationException(result.StdErr.Trim());
        var files = result.StdOut.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries).Select(ParseStatusLine).ToList();
        return new GitStatusSnapshot(string.IsNullOrWhiteSpace(branch) ? "(sans branche)" : branch, files);
    }

    /// <summary>
    /// Retourne les fichiers qui empêchent actuellement un merge/rebase de se
    /// terminer. La commande Git reste la source de vérité, y compris pour les
    /// conflits supprimés/modifiés et ajoutés/ajoutés.
    /// </summary>
    public async Task<IReadOnlyList<GitConflict>> GetConflictsAsync(CancellationToken cancellationToken = default)
    {
        var status = await GetStatusAsync(cancellationToken);
        return status.Files
            .Where(file => file.IsConflict)
            .Select(file => new GitConflict(file.Path, file.IndexStatus, file.WorkTreeStatus))
            .ToArray();
    }

    /// <summary>
    /// Applique une résolution explicite à un chemin en conflit. Les choix
    /// ours/theirs remplacent le fichier avec la version Git correspondante,
    /// puis l'indexation finalise la résolution.
    /// </summary>
    public Task ResolveConflictAsync(string path, GitConflictResolution resolution, CancellationToken ct = default)
    {
        ValidateRepositoryPath(path);
        var normalized = path.Trim();
        return resolution switch
        {
            GitConflictResolution.Ours => RunCheckedAsync(["checkout", "--ours", "--", normalized], ct)
                .ContinueWith(_ => RunCheckedAsync(["add", "--", normalized], ct), ct, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default).Unwrap(),
            GitConflictResolution.Theirs => RunCheckedAsync(["checkout", "--theirs", "--", normalized], ct)
                .ContinueWith(_ => RunCheckedAsync(["add", "--", normalized], ct), ct, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default).Unwrap(),
            GitConflictResolution.MarkResolved => RunCheckedAsync(["add", "--", normalized], ct),
            _ => throw new ArgumentOutOfRangeException(nameof(resolution))
        };
    }

    public Task StageAsync(IEnumerable<string> paths, CancellationToken ct = default) => RunCheckedAsync(["add", "--", .. paths], ct);
    public Task UnstageAsync(IEnumerable<string> paths, CancellationToken ct = default) => RunCheckedAsync(["restore", "--staged", "--", .. paths], ct);

    public async Task<string> GetDiffAsync(string? path = null, bool staged = false, CancellationToken ct = default)
    {
        List<string> args = staged ? ["diff", "--cached", "--no-ext-diff"] : ["diff", "--no-ext-diff"];
        if (!string.IsNullOrWhiteSpace(path)) args.AddRange(["--", path]);
        var result = await RunAsync(args, ct);
        if (result.ExitCode != 0) throw new InvalidOperationException(result.StdErr.Trim());
        return result.StdOut;
    }

    public async Task<IReadOnlyList<GitCommit>> GetHistoryAsync(int limit = 100, CancellationToken ct = default)
    {
        if (limit is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(limit));
        var format = "%H%x1f%an%x1f%aI%x1f%s%x1e";
        var result = await RunAsync(["log", $"-n{limit}", $"--format={format}"], ct);
        if (result.ExitCode != 0) throw new InvalidOperationException(result.StdErr.Trim());

        var commits = new List<GitCommit>();
        foreach (var record in result.StdOut.Split('\x1e', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = record.Trim('\r', '\n').Split('\x1f');
            if (fields.Length < 4 || !DateTimeOffset.TryParse(fields[2], out var date)) continue;
            commits.Add(new GitCommit(fields[0], fields[1], date, fields[3]));
        }
        return commits;
    }

    public Task CommitAsync(string message, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(message)) throw new ArgumentException("Le message du commit est vide.", nameof(message));
        return RunCheckedAsync(["commit", "-m", message], ct);
    }
    public Task PullAsync(CancellationToken ct = default) => RunCheckedAsync(["pull", "--ff-only"], ct);
    public Task PushAsync(CancellationToken ct = default) => RunCheckedAsync(["push"], ct);
    public Task FetchAsync(string? remote = null, CancellationToken ct = default) =>
        RunCheckedAsync(string.IsNullOrWhiteSpace(remote) ? ["fetch", "--prune"] : ["fetch", "--prune", remote.Trim()], ct);

    public Task StashPushAsync(string? message = null, CancellationToken ct = default)
    {
        var args = new List<string> { "stash", "push", "--include-untracked" };
        if (!string.IsNullOrWhiteSpace(message)) args.AddRange(["-m", message.Trim()]);
        return RunCheckedAsync(args, ct);
    }

    public Task StashPopAsync(CancellationToken ct = default) => RunCheckedAsync(["stash", "pop"], ct);

    public Task MergeAsync(string branch, CancellationToken ct = default)
    {
        ValidateBranchName(branch);
        return RunCheckedAsync(["merge", "--no-edit", branch.Trim()], ct);
    }

    public Task RebaseAsync(string branch, CancellationToken ct = default)
    {
        ValidateBranchName(branch);
        return RunCheckedAsync(["rebase", branch.Trim()], ct);
    }

    public async Task<IReadOnlyList<GitBranch>> GetBranchesAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(["branch", "--format=%(HEAD)|%(refname:short)"], cancellationToken);
        if (result.ExitCode != 0) throw new InvalidOperationException(result.StdErr.Trim());
        return result.StdOut.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('|', 2))
            .Where(parts => parts.Length == 2)
            .Select(parts => new GitBranch(parts[1].Trim(), parts[0] == "*"))
            .ToArray();
    }

    public Task CreateBranchAsync(string name, CancellationToken ct = default)
    {
        ValidateBranchName(name);
        return RunCheckedAsync(["switch", "-c", name.Trim()], ct);
    }

    public Task CheckoutAsync(string name, CancellationToken ct = default)
    {
        ValidateBranchName(name);
        return RunCheckedAsync(["switch", name.Trim()], ct);
    }

    private async Task RunCheckedAsync(IReadOnlyList<string> args, CancellationToken ct)
    {
        var result = await RunAsync(args, ct);
        if (result.ExitCode != 0) throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.StdErr) ? result.StdOut : result.StdErr);
    }

    private async Task<ProcessResult> RunAsync(IReadOnlyList<string> args, CancellationToken ct)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "git", WorkingDirectory = workingDirectory, UseShellExecute = false,
                RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
            }
        };
        process.StartInfo.Environment["PATH"] = ToolDetectionService.BuildEffectivePath();
        var store = credentialStore?.Invoke();
        if (!string.IsNullOrWhiteSpace(store))
            process.StartInfo.Environment["GCM_CREDENTIAL_STORE"] = store;
        foreach (var arg in args) process.StartInfo.ArgumentList.Add(arg);
        if (!process.Start()) throw new InvalidOperationException("Impossible de démarrer Git.");
        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        return new ProcessResult(process.ExitCode, await stdout, await stderr);
    }

    private static GitFileStatus ParseStatusLine(string line) => line.Length < 4
        ? new("?", "?", line.Trim())
        : new(line[0].ToString(), line[1].ToString(), line[3..].Trim('"'));

    private static void ValidateBranchName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !string.Equals(name, name.Trim(), StringComparison.Ordinal) ||
            name.StartsWith('-') || name.StartsWith('/') || name.EndsWith('/') || name.EndsWith('.') ||
            name.Contains("..", StringComparison.Ordinal) || name.Contains("//", StringComparison.Ordinal) ||
            name.Contains("@{", StringComparison.Ordinal) || name == "@" ||
            name.Any(character => char.IsControl(character) || char.IsWhiteSpace(character) ||
                character is '~' or '^' or ':' or '?' or '*' or '[' or '\\'))
            throw new ArgumentException("Nom de branche Git invalide.", nameof(name));
    }

    private void ValidateRepositoryPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains('\0') ||
            path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(part => part == ".."))
            throw new ArgumentException("Chemin Git invalide.", nameof(path));
    }

    private sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);
}

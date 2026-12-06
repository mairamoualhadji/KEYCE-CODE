using System.ComponentModel;
using System.Diagnostics;
using KeyceCode.Models;

namespace KeyceCode.Services;

/// <summary>
/// Connexion GitHub facultative via Git Credential Manager (GCM).
/// KEYCE CODE ne reçoit ni ne stocke le mot de passe ou le jeton GitHub.
/// </summary>
public sealed class GitHubAccountService
{
    private string? _credentialStore;

    /// <summary>Magasin GCM choisi, null signifiant le magasin Windows par défaut.</summary>
    public string? CredentialStore => _credentialStore;

    public async Task<IReadOnlyList<GitHubAccount>> ListAccountsAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(["credential-manager", "github", "list"], redirectOutput: true, cancellationToken, _credentialStore);
        if (result.ExitCode != 0 && _credentialStore is null && IsWindowsCredentialAccessDenied(result))
        {
            var fallback = await RunAsync(["credential-manager", "github", "list"], redirectOutput: true, cancellationToken, "dpapi");
            if (fallback.ExitCode == 0)
            {
                _credentialStore = "dpapi";
                result = fallback;
            }
        }
        if (result.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error);
        return ParseAccounts(result.Output);
    }

    /// <summary>Lance l’interface officielle GCM pour ajouter un compte GitHub.</summary>
    public async Task LoginAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(["credential-manager", "github", "login"], redirectOutput: false, cancellationToken, _credentialStore);
        if (result.ExitCode != 0)
            throw new InvalidOperationException("La connexion GitHub a été annulée ou a échoué.");
    }

    public async Task LogoutAsync(string login, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(login) || login.Any(char.IsWhiteSpace) || login.Contains('"'))
            throw new ArgumentException("Compte GitHub invalide.", nameof(login));
        var result = await RunAsync(["credential-manager", "github", "logout", login.Trim()], redirectOutput: true, cancellationToken, _credentialStore);
        if (result.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error);
    }

    /// <summary>Révoque tous les comptes GitHub connectés dans Git Credential Manager.</summary>
    public async Task<int> RevokeAllAsync(CancellationToken cancellationToken = default)
    {
        var accounts = await ListAccountsAsync(cancellationToken);
        foreach (var account in accounts)
            await LogoutAsync(account.Login, cancellationToken);
        return accounts.Count;
    }

    /// <summary>Indique si Git Credential Manager répond sans lever d'exception.</summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await RunAsync(["credential-manager", "--version"], redirectOutput: true, cancellationToken);
            return result.ExitCode == 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    internal static IReadOnlyList<GitHubAccount> ParseAccounts(string output) =>
        output.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Where(line => !LooksSensitive(line))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(login => new GitHubAccount(login))
            .ToArray();

    private static bool LooksSensitive(string value) =>
        value.Contains("token", StringComparison.OrdinalIgnoreCase)
        || value.Contains("password", StringComparison.OrdinalIgnoreCase)
        || value.Contains("oauth", StringComparison.OrdinalIgnoreCase)
        || value.Contains("ghp_", StringComparison.OrdinalIgnoreCase)
        || value.Contains("github_pat_", StringComparison.OrdinalIgnoreCase);

    private static bool IsWindowsCredentialAccessDenied(CommandResult result) =>
        result.Error.Contains("0x5", StringComparison.OrdinalIgnoreCase)
        || result.Output.Contains("0x5", StringComparison.OrdinalIgnoreCase)
        || result.Error.Contains("access is denied", StringComparison.OrdinalIgnoreCase)
        || result.Error.Contains("accès refusé", StringComparison.OrdinalIgnoreCase);

    private static async Task<CommandResult> RunAsync(
        IReadOnlyList<string> arguments,
        bool redirectOutput,
        CancellationToken cancellationToken,
        string? credentialStore = null)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "git",
                UseShellExecute = false,
                CreateNoWindow = redirectOutput,
                RedirectStandardOutput = redirectOutput,
                RedirectStandardError = redirectOutput
            }
        };
        process.StartInfo.Environment["PATH"] = ToolDetectionService.BuildEffectivePath();
        if (!string.IsNullOrWhiteSpace(credentialStore))
            process.StartInfo.Environment["GCM_CREDENTIAL_STORE"] = credentialStore;
        if (!redirectOutput && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GCM_GITHUB_AUTHMODES")))
            process.StartInfo.Environment["GCM_GITHUB_AUTHMODES"] = "browser,device";
        foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);
        try
        {
            if (!process.Start()) throw new InvalidOperationException("Impossible de démarrer Git Credential Manager.");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException("Git Credential Manager est introuvable. Installez Git pour Windows puis réessayez.", ex);
        }

        if (!redirectOutput)
        {
            try
            {
                await process.WaitForExitAsync(cancellationToken);
                return new CommandResult(process.ExitCode, string.Empty, string.Empty);
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                throw;
            }
        }

        try
        {
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            return new CommandResult(process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
        catch (NotSupportedException) { }
    }

    private sealed record CommandResult(int ExitCode, string Output, string Error);
}

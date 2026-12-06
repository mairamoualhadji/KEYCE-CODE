using System.Diagnostics;
using KeyceCode.Models;

namespace KeyceCode.Services;

public sealed class ToolDetectionService
{
    public ToolStatus Inspect(string executable)
    {
        var path = ResolveOnPath(executable);
        if (path is null)
            return new ToolStatus(executable, false, null, null,
                $"Outil « {executable} » introuvable dans le PATH.");

        var version = ProbeVersion(executable, path);

        return new ToolStatus(executable, true, path, version,
            version is null ? $"Outil « {executable} » disponible." : $"{executable} : {version}");
    }

    /// <summary>
    /// Construit un PATH complet combinant les dossiers fournis, le PATH du processus,
    /// et (sous Windows) les PATH utilisateur et machine afin que les outils installés
    /// récemment soient immédiatement exécutables par les processus enfants.
    /// </summary>
    public static string BuildEffectivePath(IEnumerable<string>? extraDirectories = null)
    {
        var ordered = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddEntry(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            var expanded = Environment.ExpandEnvironmentVariables(raw.Trim().Trim('"'));
            if (string.IsNullOrWhiteSpace(expanded)) return;
            if (seen.Add(expanded)) ordered.Add(expanded);
        }

        if (extraDirectories is not null)
        {
            foreach (var directory in extraDirectories) AddEntry(directory);
        }

        foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            AddEntry(entry);

        if (OperatingSystem.IsWindows())
        {
            foreach (var target in new[] { EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
            {
                try
                {
                    var registryPath = Environment.GetEnvironmentVariable("PATH", target) ?? string.Empty;
                    foreach (var entry in registryPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                        AddEntry(entry);
                }
                catch
                {
                    // Lecture du registre indisponible dans certains environnements restreints.
                }
            }
        }

        return string.Join(Path.PathSeparator, ordered);
    }

    private static string? ProbeVersion(string executable, string path)
    {
        var extension = Path.GetExtension(path);
        if (extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase))
            return null;

        var toolName = Path.GetFileNameWithoutExtension(executable).ToLowerInvariant();
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = path,
                WorkingDirectory = Environment.CurrentDirectory,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            if (toolName is "powershell" or "pwsh")
            {
                startInfo.ArgumentList.Add("-NoLogo");
                startInfo.ArgumentList.Add("-NoProfile");
                startInfo.ArgumentList.Add("-NonInteractive");
                startInfo.ArgumentList.Add("-Command");
                startInfo.ArgumentList.Add("$PSVersionTable.PSVersion.ToString()");
            }
            else
            {
                var arguments = toolName switch
                {
                    "go" => "version",
                    "lua" => "-v",
                    _ => "--version"
                };
                startInfo.ArgumentList.Add(arguments);
            }

            using var process = Process.Start(startInfo);
            if (process is null) return null;

            try { process.StandardInput.Close(); } catch { }

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(4000))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return null;
            }

            if (process.ExitCode != 0) return null;

            Task.WaitAll([stdoutTask, stderrTask], millisecondsTimeout: 1000);
            var output = stdoutTask.IsCompletedSuccessfully ? stdoutTask.Result : string.Empty;
            if (string.IsNullOrWhiteSpace(output) && stderrTask.IsCompletedSuccessfully && process.ExitCode == 0)
                output = stderrTask.Result;

            return output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        }
        catch
        {
            // La présence dans le PATH reste une information utile même si l’outil
            // ne supporte pas l'option de version.
            return null;
        }
    }

    private static string? ResolveOnPath(string executable)
    {
        if (Path.IsPathRooted(executable) && File.Exists(executable)) return executable;

        foreach (var environmentKey in GetEnvironmentOverrideKeys(executable))
        {
            var configuredPath = Environment.GetEnvironmentVariable(environmentKey);
            if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath)) return configuredPath;
        }

        var extensions = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT")
            .Split(';', StringSplitOptions.RemoveEmptyEntries);

        foreach (var directory in BuildEffectivePath().Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Directory.Exists(directory)) continue;
            var candidate = Path.Combine(directory, executable);
            if (File.Exists(candidate)) return candidate;
            foreach (var extension in extensions)
            {
                candidate = Path.Combine(directory, executable + extension);
                if (File.Exists(candidate)) return candidate;
            }
        }

        return GetKnownLocations(executable).FirstOrDefault(File.Exists);
    }

    private static IEnumerable<string> GetEnvironmentOverrideKeys(string executable)
    {
        var alphaNumeric = new string(executable.Where(char.IsLetterOrDigit).ToArray());
        var normalized = executable.Replace("+", "P", StringComparison.Ordinal);
        normalized = new string(normalized.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

        if (!string.IsNullOrEmpty(normalized))
            yield return $"KEYCE_{normalized}_PATH";
        if (!string.IsNullOrEmpty(alphaNumeric))
            yield return $"KEYCE_{alphaNumeric}_PATH";
    }

    private static IEnumerable<string> GetKnownLocations(string executable)
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        switch (executable.ToLowerInvariant())
        {
            case "go":
                yield return Path.Combine(programFiles, "Go", "bin", "go.exe");
                yield return Path.Combine(root, "Go", "bin", "go.exe");
                yield return Path.Combine(userProfile, "go", "bin", "go.exe");
                break;

            case "rustc":
                yield return Path.Combine(userProfile, ".cargo", "bin", "rustc.exe");
                break;

            case "java":
            case "javac":
                var exeName = executable.ToLowerInvariant() + ".exe";
                var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
                if (!string.IsNullOrWhiteSpace(javaHome))
                    yield return Path.Combine(javaHome.Trim('"'), "bin", exeName);
                foreach (var vendorDir in new[]
                {
                    Path.Combine(programFiles, "Eclipse Adoptium"),
                    Path.Combine(programFiles, "Java"),
                    Path.Combine(programFiles, "Microsoft"),
                    Path.Combine(programFiles, "BellSoft"),
                    Path.Combine(programFiles, "Zulu")
                })
                {
                    if (!Directory.Exists(vendorDir)) continue;
                    foreach (var jdkDir in Directory.EnumerateDirectories(vendorDir, "jdk*").OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase))
                        yield return Path.Combine(jdkDir, "bin", exeName);
                }
                break;

            case "gcc":
            case "g++":
                var nativeName = executable.ToLowerInvariant() + ".exe";
                yield return Path.Combine(root, "msys64", "mingw64", "bin", nativeName);
                yield return Path.Combine(root, "msys64", "ucrt64", "bin", nativeName);
                yield return Path.Combine(root, "msys64", "clang64", "bin", nativeName);
                yield return Path.Combine(root, "mingw64", "bin", nativeName);
                break;

            case "php":
                yield return Path.Combine(root, "xampp", "php", "php.exe");
                yield return Path.Combine(root, "php", "php.exe");
                yield return Path.Combine(programFiles, "PHP", "php.exe");
                break;

            case "node":
                yield return Path.Combine(programFiles, "nodejs", "node.exe");
                yield return Path.Combine(programFilesX86, "nodejs", "node.exe");
                break;

            case "python":
                yield return Path.Combine(localAppData, "Programs", "Python", "Python314", "python.exe");
                yield return Path.Combine(localAppData, "Programs", "Python", "Python313", "python.exe");
                yield return Path.Combine(localAppData, "Programs", "Python", "Python312", "python.exe");
                yield return Path.Combine(localAppData, "Programs", "Python", "Launcher", "py.exe");
                break;

            case "perl":
                yield return Path.Combine(root, "Strawberry", "perl", "bin", "perl.exe");
                yield return Path.Combine(localAppData, "Strawberry", "perl", "bin", "perl.exe");
                yield return Path.Combine(programFiles, "Strawberry", "perl", "bin", "perl.exe");
                yield return Path.Combine(programFiles, "Git", "usr", "bin", "perl.exe");
                yield return Path.Combine(programFilesX86, "Git", "usr", "bin", "perl.exe");
                yield return Path.Combine(localAppData, "Programs", "Git", "usr", "bin", "perl.exe");
                break;

            case "ruby":
                yield return Path.Combine(root, "Ruby33-x64", "bin", "ruby.exe");
                if (Directory.Exists(root))
                {
                    foreach (var rubyDir in Directory.EnumerateDirectories(root, "Ruby*").OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase))
                        yield return Path.Combine(rubyDir, "bin", "ruby.exe");
                }
                break;

            case "lua":
                yield return Path.Combine(localAppData, "Programs", "Lua", "bin", "lua.exe");
                yield return Path.Combine(programFiles, "Lua", "bin", "lua.exe");
                break;

            case "bash":
                yield return Path.Combine(programFiles, "Git", "bin", "bash.exe");
                yield return Path.Combine(programFilesX86, "Git", "bin", "bash.exe");
                yield return Path.Combine(localAppData, "Programs", "Git", "bin", "bash.exe");
                break;
        }
    }
}

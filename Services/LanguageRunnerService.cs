using KeyceCode.Models;

namespace KeyceCode.Services;

public sealed class LanguageRunnerService
{
    private readonly ToolDetectionService toolDetectionService = new();
    private static readonly Lazy<string?> VisualStudioVcVars = new(FindVisualStudioVcVars);
    private static readonly Lazy<string?> GitBash = new(FindGitBash);
    private static readonly Lazy<string?> Lua = new(() => FindTool("lua.exe", "Lua"));
    private static readonly Lazy<string?> Ruby = new(() => FindTool("ruby.exe", "Ruby"));
    private static readonly Lazy<string?> Perl = new(() =>
        FindTool("perl.exe", "Strawberry")
        ?? new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "usr", "bin", "perl.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Git", "usr", "bin", "perl.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Git", "usr", "bin", "perl.exe")
        }.FirstOrDefault(File.Exists));
    private static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".py"] = "Python", [".js"] = "JavaScript", [".mjs"] = "JavaScript", [".php"] = "PHP",
        [".rb"] = "Ruby", [".pl"] = "Perl", [".lua"] = "Lua", [".go"] = "Go", [".java"] = "Java",
        [".ps1"] = "PowerShell", [".bat"] = "Batch", [".cmd"] = "Batch", [".sh"] = "Shell",
        [".c"] = "C", [".cpp"] = "C++", [".cc"] = "C++", [".cxx"] = "C++", [".rs"] = "Rust",
        [".ts"] = "TypeScript", [".tsx"] = "TypeScript"
    };

    public IReadOnlyCollection<string> SupportedExtensions => Names.Keys.ToArray();

    /// <summary>
    /// Résout une commande de vérification ou de compilation seule (sans exécuter le binaire produit)
    /// pour les langages pris en charge hors C#/.NET.
    /// </summary>
    public LanguageCommand? ResolveCompile(string filePath)
    {
        var fullPath = Path.GetFullPath(filePath);
        var extension = Path.GetExtension(fullPath);
        if (!Names.TryGetValue(extension, out var language)) return null;
        var quoted = Quote(fullPath);

        if (extension.Equals(".c", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cpp", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cc", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cxx", StringComparison.OrdinalIgnoreCase))
        {
            var isC = extension.Equals(".c", StringComparison.OrdinalIgnoreCase);
            var outputPath = CreateTemporaryExecutablePath(fullPath);
            var output = Quote(outputPath);
            var vcvars = VisualStudioVcVars.Value;
            if (vcvars is not null)
            {
                var objectPath = Quote(Path.ChangeExtension(outputPath, ".obj"));
                var flags = isC ? string.Empty : "/EHsc ";
                return new LanguageCommand(language, "cmd",
                    $"/d /c call {Quote(vcvars)} && cl /nologo {flags}{quoted} /Fe:{output} /Fo:{objectPath}",
                    [vcvars]);
            }

            var compiler = isC ? "gcc" : "g++";
            return new LanguageCommand(language, compiler, $"{quoted} -o {output}", [compiler]);
        }

        if (extension.Equals(".rs", StringComparison.OrdinalIgnoreCase))
        {
            var outputPath = CreateTemporaryExecutablePath(fullPath);
            return new LanguageCommand(language, "rustc", $"{quoted} -o {Quote(outputPath)}", ["rustc"]);
        }

        if (extension.Equals(".java", StringComparison.OrdinalIgnoreCase))
        {
            var classPath = Quote(Path.GetDirectoryName(fullPath)!);
            return new LanguageCommand(language, "javac", $"-d {classPath} {quoted}", ["javac"]);
        }

        if (extension.Equals(".go", StringComparison.OrdinalIgnoreCase))
        {
            var outputPath = CreateTemporaryExecutablePath(fullPath);
            return new LanguageCommand(language, "go", $"build -o {Quote(outputPath)} {quoted}", ["go"]);
        }

        return extension.ToLowerInvariant() switch
        {
            ".py" => new LanguageCommand(language, "python", $"-m py_compile {quoted}", ["python"]),
            ".php" => new LanguageCommand(language, "php", $"-l {quoted}", ["php"]),
            ".js" or ".mjs" => new LanguageCommand(language, "node", $"--check {quoted}", ["node"]),
            _ => null
        };
    }

    public LanguageCommand? Resolve(string filePath)
    {
        var fullPath = Path.GetFullPath(filePath);
        var extension = Path.GetExtension(fullPath);
        if (!Names.TryGetValue(extension, out var language)) return null;
        var quoted = Quote(fullPath);

        if (extension.Equals(".c", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cpp", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cc", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cxx", StringComparison.OrdinalIgnoreCase))
        {
            var native = CompileAndRunNative(fullPath, extension.Equals(".c", StringComparison.OrdinalIgnoreCase));
            return new LanguageCommand(language, native.Executable, native.Arguments, native.RequiredTools);
        }

        if (extension.Equals(".rs", StringComparison.OrdinalIgnoreCase))
        {
            var native = CompileAndRunRust(fullPath);
            return new LanguageCommand(language, native.Executable, native.Arguments, ["rustc"]);
        }

        var (executable, arguments) = extension.ToLowerInvariant() switch
        {
            ".py" => ("python", quoted),
            ".js" or ".mjs" => ("node", quoted),
            ".php" => ("php", quoted),
            ".rb" => (Ruby.Value ?? "ruby", quoted),
            ".pl" => (Perl.Value ?? "perl", quoted),
            ".lua" => (Lua.Value ?? "lua", quoted),
            ".go" => ("go", "run " + quoted),
            ".java" => CompileAndRunJava(fullPath),
            ".ps1" => ("powershell", $"-NoProfile -ExecutionPolicy Bypass -File {quoted}"),
            ".bat" or ".cmd" => ("cmd", $"/c {quoted}"),
            ".sh" => (GitBash.Value ?? "bash", quoted),
            ".ts" or ".tsx" => ("node", $"--experimental-strip-types {quoted}"),
            _ => throw new InvalidOperationException("Extension non prise en charge.")
        };
        var requiredTools = extension.ToLowerInvariant() switch
        {
            ".java" => new[] { "javac", "java" },
            _ => new[] { executable }
        };
        return new LanguageCommand(language, executable, arguments, requiredTools);
    }

    public IReadOnlyList<ToolStatus> CheckTools(LanguageCommand command) =>
        (command.RequiredTools is { Count: > 0 } ? command.RequiredTools : [command.Executable])
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(toolDetectionService.Inspect)
        .ToArray();

    private static (string Executable, string Arguments, IReadOnlyList<string> RequiredTools) CompileAndRunNative(string sourcePath, bool isC)
    {
        var outputPath = CreateTemporaryExecutablePath(sourcePath);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        var source = Quote(sourcePath);
        var output = Quote(outputPath);
        var vcvars = VisualStudioVcVars.Value;
        if (vcvars is not null)
        {
            var objectPath = Quote(Path.ChangeExtension(outputPath, ".obj"));
            var flags = isC ? string.Empty : "/EHsc ";
            return ("cmd", $"/d /c call {Quote(vcvars)} && cl /nologo {flags}{source} /Fe:{output} /Fo:{objectPath} && {output}", [vcvars]);
        }

        var compiler = isC ? "gcc" : "g++";
        return ("cmd", $"/d /c {compiler} {source} -o {output} && {output}", [compiler]);
    }

    private static (string Executable, string Arguments) CompileAndRunRust(string sourcePath)
    {
        var outputPath = CreateTemporaryExecutablePath(sourcePath);
        return ("cmd", $"/d /c rustc {Quote(sourcePath)} -o {Quote(outputPath)} && {Quote(outputPath)}");
    }

    private static string CreateTemporaryExecutablePath(string sourcePath)
    {
        var directory = Path.Combine(Path.GetTempPath(), "KeyceCodeNative", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, Path.GetFileNameWithoutExtension(sourcePath) + ".exe");
    }

    private static string? FindVisualStudioVcVars()
    {
        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft Visual Studio"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio")
        };

        foreach (var root in roots.Where(Directory.Exists))
        {
            try
            {
                var path = Directory.EnumerateFiles(root, "vcvars64.bat", new EnumerationOptions
                    {
                        RecurseSubdirectories = true,
                        IgnoreInaccessible = true,
                        ReturnSpecialDirectories = false
                    })
                    .FirstOrDefault(candidate => candidate.Contains("Microsoft Visual Studio", StringComparison.OrdinalIgnoreCase));
                if (path is not null) return path;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        return null;
    }

    private static string? FindGitBash()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "bin", "bash.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Git", "bin", "bash.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Git", "bin", "bash.exe")
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    private static string? FindTool(string executable, string directoryHint)
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", directoryHint, executable),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", directoryHint, "bin", executable),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), directoryHint, executable),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), directoryHint, "bin", executable),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), directoryHint, executable),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), directoryHint, "bin", executable),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), directoryHint, executable),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), directoryHint, "bin", executable),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), directoryHint, "perl", "bin", executable),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), directoryHint, "perl", "bin", executable),
            Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\", "Ruby33-x64", "bin", executable),
            Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\", "Strawberry", "perl", "bin", executable)
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    private static (string Executable, string Arguments) CompileAndRunJava(string sourcePath)
    {
        var directory = Path.GetDirectoryName(sourcePath)!;
        var className = Path.GetFileNameWithoutExtension(sourcePath);
        var source = Quote(sourcePath);
        var classPath = Quote(directory);
        return ("cmd", $"/d /c javac -d {classPath} {source} && java -cp {classPath} {className}");
    }

    private static string Quote(string value) => $"\"{value.Replace("\"", "\\\"")}\"";
}

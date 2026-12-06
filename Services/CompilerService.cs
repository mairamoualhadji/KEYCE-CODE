using System.ComponentModel;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using KeyceCode.Models;

namespace KeyceCode.Services;

/// <summary>
/// Compile et exécute des projets C# via le SDK .NET (commande "dotnet").
/// - Dossier ou .csproj : dotnet build / dotnet run --project
/// - Fichier .cs seul   : dotnet build / dotnet run fichier.cs (nécessite le SDK .NET 10)
/// Les événements sont levés depuis un thread secondaire : le ViewModel doit repasser sur le thread UI.
/// </summary>
public sealed partial class CompilerService
{
    private volatile bool _busy;
    private ProcessSession? _current;

    /// <summary>Texte produit par dotnet / par le programme (stdout et stderr).</summary>
    public event Action<string, OutputKind>? OutputReceived;

    public bool IsBusy => _busy;

    public string? ResolveRunnableProject(string path)
    {
        if (Directory.Exists(path))
        {
            var directory = Path.GetFullPath(path);
            var solution = Directory.EnumerateFiles(directory, "*.slnx", SearchOption.TopDirectoryOnly).FirstOrDefault()
                ?? Directory.EnumerateFiles(directory, "*.sln", SearchOption.TopDirectoryOnly).FirstOrDefault();
            if (solution is not null) return FindProjectNearSolution(solution);

            return SelectStartupProject(Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories)
                .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                    && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                , solutionName: null);
        }

        var target = Resolve(path);
        if (target.File.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) ||
            target.File.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
            return FindProjectNearSolution(target.File);
        return target.File.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && IsExecutableProject(target.File) && !IsTestProject(target.File)
            ? target.File
            : null;
    }

    /// <summary>Compile le projet (dotnet build) et renvoie les erreurs/avertissements trouvés.</summary>
    public Task<ExecutionResult> BuildAsync(string path, CancellationToken ct = default)
    {
        var target = Resolve(path);
        return ExecuteAsync(
            $"build {target.Argument} --nologo --verbosity minimal -tl:off --disable-build-servers -p:UseSharedCompilation=false",
            target.WorkingDirectory, ct);
    }

    /// <summary>Lance le programme (dotnet run). Compile d'abord si nécessaire.</summary>
    public Task<ExecutionResult> RunAsync(string path, CancellationToken ct = default)
    {
        var target = Resolve(path);

        if (Directory.Exists(path) || target.File.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) ||
            target.File.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
        {
            var project = ResolveRunnableProject(path);
            if (project is null)
                throw new InvalidOperationException("Aucune application de démarrage n’a été trouvée dans la solution. Les projets de test doivent être lancés avec la commande de tests.");
            target = new Target(project, Path.GetDirectoryName(project)!, false);
        }
        else if (!target.IsSingleFile && target.File.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) &&
                 (!IsExecutableProject(target.File) || IsTestProject(target.File)))
        {
            throw new InvalidOperationException("Ce projet est une bibliothèque et ne peut pas être exécuté directement. Ouvrez la solution contenant son application de démarrage.");
        }

        string args = target.IsSingleFile
            ? $"run {target.Argument}"
            : $"run --project {target.Argument} --no-launch-profile --verbosity quiet";

        return ExecuteAsync(args, target.WorkingDirectory, ct);
    }

    /// <summary>Envoie une ligne au programme en cours (Console.ReadLine, etc.).</summary>
    public void SendInput(string text) => _current?.Write(text + Environment.NewLine);

    /// <summary>Arrête le programme ou la compilation en cours.</summary>
    public void Stop() => _current?.Kill();

    // ------------------------------------------------------------------

    private async Task<ExecutionResult> ExecuteAsync(string args, string workingDirectory, CancellationToken ct)
    {
        if (_busy) throw new InvalidOperationException("Une opération est déjà en cours.");
        _busy = true;

        var captured = new StringBuilder();
        using var session = new ProcessSession("dotnet", args, workingDirectory);
        session.OutputReceived += (text, kind) =>
        {
            lock (captured)
            {
                if (captured.Length < 1_000_000) captured.Append(text);
            }
            OutputReceived?.Invoke(text, kind);
        };
        _current = session;

        try
        {
            int exitCode = await session.RunAsync(ct);
            string all;
            lock (captured) all = captured.ToString();
            return new ExecutionResult(exitCode, session.WasKilled, ParseDiagnostics(all));
        }
        catch (Win32Exception)
        {
            OutputReceived?.Invoke(
                "Impossible de lancer « dotnet ». Vérifiez que le SDK .NET est installé et présent dans le PATH.\n",
                OutputKind.Error);
            return new ExecutionResult(-1, false, Array.Empty<BuildDiagnostic>());
        }
        finally
        {
            _current = null;
            _busy = false;
        }
    }

    private static Target Resolve(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Aucun projet ou fichier sélectionné.");

        path = path.Trim().Trim('"');

        if (Directory.Exists(path))
        {
            string? solution =
                Directory.EnumerateFiles(path, "*.slnx", SearchOption.TopDirectoryOnly).FirstOrDefault()
                ?? Directory.EnumerateFiles(path, "*.sln", SearchOption.TopDirectoryOnly).FirstOrDefault();
            if (solution is not null)
                return new Target(solution, path, false);

            var projects = Directory.EnumerateFiles(path, "*.csproj", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                    && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            string? project = projects.FirstOrDefault(f => Path.GetDirectoryName(f) == path)
                ?? projects.FirstOrDefault(IsExecutableProject)
                ?? projects.FirstOrDefault();

            if (project is null)
                throw new FileNotFoundException("Aucun fichier .csproj trouvé dans ce dossier.");

            return new Target(project, Path.GetDirectoryName(project)!, false);
        }

        if (!File.Exists(path))
            throw new FileNotFoundException("Fichier introuvable : " + path);

        bool single = path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
        return new Target(path, Path.GetDirectoryName(path)!, single);
    }

    private static string? FindProjectNearSolution(string solutionPath)
    {
        var directory = Path.GetDirectoryName(solutionPath);
        if (directory is null) return null;

        var projects = Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories)
            .Where(file =>
                !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var solutionName = Path.GetFileNameWithoutExtension(solutionPath);
        return SelectStartupProject(projects, solutionName);
    }

    private static string? SelectStartupProject(IEnumerable<string> projects, string? solutionName)
    {
        return projects
            .Where(IsExecutableProject)
            .Where(project => !IsTestProject(project))
            .OrderByDescending(project => StartupProjectPriority(project, solutionName))
            .FirstOrDefault();
    }

    private static int StartupProjectPriority(string projectPath, string? solutionName)
    {
        var name = Path.GetFileNameWithoutExtension(projectPath);
        var score = 0;
        if (!string.IsNullOrWhiteSpace(solutionName) && string.Equals(name, solutionName, StringComparison.OrdinalIgnoreCase)) score += 1_000;

        try
        {
            var document = XDocument.Load(projectPath);
            var sdk = document.Root?.Attribute("Sdk")?.Value ?? string.Empty;
            if (sdk.Contains(".Web", StringComparison.OrdinalIgnoreCase) || sdk.Contains("BlazorWebAssembly", StringComparison.OrdinalIgnoreCase)) score += 500;
            var outputType = document.Descendants()
                .FirstOrDefault(element => element.Name.LocalName.Equals("OutputType", StringComparison.OrdinalIgnoreCase))?.Value.Trim();
            if (string.Equals(outputType, "WinExe", StringComparison.OrdinalIgnoreCase)) score += 300;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException) { }

        if (name.EndsWith(".Desktop", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".App", StringComparison.OrdinalIgnoreCase)) score += 200;
        else if (name.EndsWith(".Web", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".Server", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".Console", StringComparison.OrdinalIgnoreCase)) score += 150;
        return score;
    }

    private static bool IsTestProject(string projectPath)
    {
        var name = Path.GetFileNameWithoutExtension(projectPath);
        if (name.Split('.', StringSplitOptions.RemoveEmptyEntries).Any(part =>
                part.Equals("Test", StringComparison.OrdinalIgnoreCase) || part.Equals("Tests", StringComparison.OrdinalIgnoreCase)))
            return true;

        try
        {
            var document = XDocument.Load(projectPath);
            if (document.Descendants().Any(element => element.Name.LocalName.Equals("IsTestProject", StringComparison.OrdinalIgnoreCase) &&
                    bool.TryParse(element.Value.Trim(), out var value) && value)) return true;
            return document.Descendants().Any(element => element.Name.LocalName.Equals("PackageReference", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(element.Attribute("Include")?.Value, "Microsoft.NET.Test.Sdk", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            return false;
        }
    }

    private static bool IsExecutableProject(string projectPath)
    {
        try
        {
            var document = XDocument.Load(projectPath);
            var projectElement = document.Root;
            var sdk = projectElement?.Attribute("Sdk")?.Value ?? string.Empty;
            if (sdk.Contains(".Web", StringComparison.OrdinalIgnoreCase) ||
                sdk.Contains("BlazorWebAssembly", StringComparison.OrdinalIgnoreCase))
                return true;

            var outputType = document
                .Descendants()
                .FirstOrDefault(element => element.Name.LocalName.Equals("OutputType", StringComparison.OrdinalIgnoreCase))
                ?.Value.Trim();
            return string.Equals(outputType, "Exe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(outputType, "WinExe", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            return false;
        }
    }

    private static List<BuildDiagnostic> ParseDiagnostics(string text)
    {
        var list = new List<BuildDiagnostic>();
        var seen = new HashSet<string>();

        foreach (Match m in DiagnosticRegex().Matches(text))
        {
            var d = new BuildDiagnostic(
                m.Groups["file"].Value.Trim(),
                int.Parse(m.Groups["line"].Value),
                int.Parse(m.Groups["col"].Value),
                m.Groups["sev"].Value.ToLowerInvariant(),
                m.Groups["code"].Value,
                m.Groups["msg"].Value.Trim());

            // MSBuild affiche chaque erreur deux fois (en direct + résumé) : on dédoublonne.
            if (seen.Add($"{d.File}|{d.Line}|{d.Column}|{d.Code}"))
                list.Add(d);
        }

        return list;
    }

    // Ex. : C:\proj\Program.cs(12,5): error CS1002: ; expected [C:\proj\proj.csproj]
    [GeneratedRegex(
        @"^(?<file>.+?)\((?<line>\d+),(?<col>\d+)\):\s*(?<sev>error|warning)\s+(?<code>\w+):\s*(?<msg>.*?)(?:\s+\[[^\]]+\])?\s*$",
        RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex DiagnosticRegex();

    private sealed record Target(string File, string WorkingDirectory, bool IsSingleFile)
    {
        public string Argument => $"\"{File}\"";
    }
}

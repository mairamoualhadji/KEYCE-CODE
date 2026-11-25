using System.Text.RegularExpressions;
using KeyceCode.Models;

namespace KeyceCode.Services;

/// <summary>
/// Extrait des diagnostics structurés (fichier, ligne, colonne, gravité, message)
/// depuis les sorties des compilateurs et interpréteurs (C#, C/C++, Java, Go, Rust, Python).
/// </summary>
public static partial class BuildDiagnosticParser
{
    public static IReadOnlyList<BuildDiagnostic> Parse(string? output, string? defaultFilePath = null)
    {
        if (string.IsNullOrWhiteSpace(output)) return [];

        var diagnostics = new List<BuildDiagnostic>();
        var lines = output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) continue;

            if (TryParseMsBuild(line, out var msbuild))
            {
                diagnostics.Add(msbuild);
                continue;
            }

            if (TryParseGccOrJavac(line, out var compilerDiag))
            {
                diagnostics.Add(compilerDiag);
                continue;
            }

            if (TryParseRust(lines, i, out var rustDiag))
            {
                diagnostics.Add(rustDiag);
                continue;
            }

            if (TryParsePython(lines, i, out var pythonDiag))
            {
                diagnostics.Add(pythonDiag);
                continue;
            }

            if (TryParseGo(line, defaultFilePath, out var goDiag))
            {
                diagnostics.Add(goDiag);
            }
        }

        return diagnostics
            .Distinct()
            .ToArray();
    }

    private static bool TryParseMsBuild(string line, out BuildDiagnostic diagnostic)
    {
        var match = MsBuildRegex().Match(line);
        if (match.Success
            && int.TryParse(match.Groups["line"].Value, out var lineNumber)
            && int.TryParse(match.Groups["col"].Value, out var column))
        {
            diagnostic = new BuildDiagnostic(
                match.Groups["file"].Value.Trim(),
                lineNumber,
                column,
                match.Groups["sev"].Value.ToLowerInvariant(),
                match.Groups["code"].Value,
                match.Groups["msg"].Value.Trim());
            return true;
        }

        diagnostic = null!;
        return false;
    }

    private static bool TryParseGccOrJavac(string line, out BuildDiagnostic diagnostic)
    {
        var match = GccJavacRegex().Match(line);
        if (match.Success && int.TryParse(match.Groups["line"].Value, out var lineNumber))
        {
            var column = match.Groups["col"].Success && int.TryParse(match.Groups["col"].Value, out var parsedCol)
                ? parsedCol
                : 1;
            var rawSeverity = match.Groups["sev"].Value.ToLowerInvariant();
            var severity = rawSeverity.Contains("warn", StringComparison.Ordinal) ? "warning" : "error";
            diagnostic = new BuildDiagnostic(
                match.Groups["file"].Value.Trim(),
                lineNumber,
                column,
                severity,
                rawSeverity.ToUpperInvariant(),
                match.Groups["msg"].Value.Trim());
            return true;
        }

        diagnostic = null!;
        return false;
    }

    private static bool TryParseRust(string[] lines, int index, out BuildDiagnostic diagnostic)
    {
        var match = RustLocationRegex().Match(lines[index]);
        if (match.Success
            && int.TryParse(match.Groups["line"].Value, out var lineNumber)
            && int.TryParse(match.Groups["col"].Value, out var column))
        {
            var header = index > 0 ? lines[index - 1].Trim() : string.Empty;
            var headerMatch = RustHeaderRegex().Match(header);
            var severity = headerMatch.Success && headerMatch.Groups["sev"].Value.Equals("warning", StringComparison.OrdinalIgnoreCase)
                ? "warning"
                : "error";
            var code = headerMatch.Success && headerMatch.Groups["code"].Success && !string.IsNullOrWhiteSpace(headerMatch.Groups["code"].Value)
                ? headerMatch.Groups["code"].Value
                : "RUST";
            var message = headerMatch.Success
                ? headerMatch.Groups["msg"].Value.Trim()
                : (string.IsNullOrWhiteSpace(header) ? "Erreur de compilation Rust" : header);

            diagnostic = new BuildDiagnostic(
                match.Groups["file"].Value.Trim(),
                lineNumber,
                column,
                severity,
                code,
                message);
            return true;
        }

        diagnostic = null!;
        return false;
    }

    private static bool TryParsePython(string[] lines, int index, out BuildDiagnostic diagnostic)
    {
        var match = PythonTracebackRegex().Match(lines[index]);
        if (match.Success && int.TryParse(match.Groups["line"].Value, out var lineNumber))
        {
            var message = "Erreur Python";
            for (var lookahead = index + 1; lookahead < Math.Min(lines.Length, index + 4); lookahead++)
            {
                var candidate = lines[lookahead].Trim();
                if (string.IsNullOrWhiteSpace(candidate) || candidate.StartsWith("File ", StringComparison.Ordinal)) continue;
                if (candidate.Contains("Error", StringComparison.Ordinal) || candidate.Contains("Exception", StringComparison.Ordinal))
                {
                    message = candidate;
                    break;
                }
            }

            diagnostic = new BuildDiagnostic(
                match.Groups["file"].Value.Trim(),
                lineNumber,
                1,
                "error",
                "PYTHON",
                message);
            return true;
        }

        diagnostic = null!;
        return false;
    }

    private static bool TryParseGo(string line, string? defaultFilePath, out BuildDiagnostic diagnostic)
    {
        var match = GoErrorRegex().Match(line);
        if (match.Success
            && int.TryParse(match.Groups["line"].Value, out var lineNumber)
            && int.TryParse(match.Groups["col"].Value, out var column))
        {
            var file = match.Groups["file"].Value.Trim();
            if (file.StartsWith("./", StringComparison.Ordinal) || file.StartsWith(".\\", StringComparison.Ordinal))
            {
                if (!string.IsNullOrWhiteSpace(defaultFilePath))
                {
                    var directory = Path.GetDirectoryName(defaultFilePath);
                    if (!string.IsNullOrWhiteSpace(directory))
                        file = Path.Combine(directory, file[2..]);
                }
            }

            diagnostic = new BuildDiagnostic(
                file,
                lineNumber,
                column,
                "error",
                "GO",
                match.Groups["msg"].Value.Trim());
            return true;
        }

        diagnostic = null!;
        return false;
    }

    [GeneratedRegex(@"^(?<file>.+?)\((?<line>\d+),(?<col>\d+)\):\s*(?<sev>error|warning)\s+(?<code>\w+):\s*(?<msg>.*?)$", RegexOptions.IgnoreCase)]
    private static partial Regex MsBuildRegex();

    [GeneratedRegex(@"^(?<file>(?:[A-Za-z]:)?[^:\r\n]+?):(?<line>\d+)(?::(?<col>\d+))?:\s*(?<sev>fatal error|error|warning):\s*(?<msg>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex GccJavacRegex();

    [GeneratedRegex(@"^\s*-->\s*(?<file>.+?):(?<line>\d+):(?<col>\d+)\s*$")]
    private static partial Regex RustLocationRegex();

    [GeneratedRegex(@"^(?<sev>error|warning)(?:\[(?<code>[^\]]+)\])?:\s*(?<msg>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex RustHeaderRegex();

    [GeneratedRegex(@"^\s*File\s+""(?<file>[^""]+)"",\s+line\s+(?<line>\d+)")]
    private static partial Regex PythonTracebackRegex();

    [GeneratedRegex(@"^(?<file>(?:[A-Za-z]:)?[^:\r\n]+\.go):(?<line>\d+):(?<col>\d+):\s*(?<msg>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex GoErrorRegex();
}

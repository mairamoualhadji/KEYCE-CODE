using KeyceCode.Models;

namespace KeyceCode.Services;

/// <summary>
/// Traduit une position de diagnostic (ligne/colonne, base 1) en plage de texte.
/// La logique est indépendante de l'interface afin que soulignement et navigation
/// utilisent les mêmes limites sûres.
/// </summary>
public sealed class DiagnosticLocationService
{
    public DiagnosticTextRange GetRange(string? source, Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        source ??= string.Empty;

        var start = GetOffset(source, diagnostic.Line, diagnostic.Column);
        var end = diagnostic.EndLine >= diagnostic.Line
            ? GetOffset(source, diagnostic.EndLine, diagnostic.EndColumn)
            : start;

        if (end <= start && start < source.Length) end = start + 1;
        return new DiagnosticTextRange(start, Math.Max(0, end - start));
    }

    public int GetOffset(string? source, int line, int column)
    {
        source ??= string.Empty;
        if (source.Length == 0) return 0;

        var lineStart = FindLineStart(source, Math.Max(1, line));
        var lineEnd = FindLineEnd(source, lineStart);
        var requested = lineStart + Math.Max(0, column - 1);
        return Math.Clamp(requested, lineStart, lineEnd);
    }

    private static int FindLineStart(string source, int requestedLine)
    {
        if (requestedLine <= 1) return 0;
        var currentLine = 1;
        for (var index = 0; index < source.Length; index++)
        {
            if (source[index] != '\n') continue;
            currentLine++;
            if (currentLine == requestedLine) return index + 1;
        }

        return source.Length;
    }

    private static int FindLineEnd(string source, int lineStart)
    {
        var end = lineStart;
        while (end < source.Length && source[end] is not '\r' and not '\n') end++;
        return end;
    }
}

public readonly record struct DiagnosticTextRange(int Start, int Length);

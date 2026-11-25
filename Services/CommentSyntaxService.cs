namespace KeyceCode.Services;

/// <summary>Décrit la syntaxe de commentaire utilisée par un mode de langage.</summary>
public readonly record struct CommentSyntax(string Prefix, string Suffix = "");

public static class CommentSyntaxService
{
    public static CommentSyntax ForExtension(string? extension)
    {
        var normalized = extension?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(normalized) && !normalized.StartsWith(".", StringComparison.Ordinal))
            normalized = "." + normalized;

        return normalized switch
        {
            ".html" or ".htm" or ".xml" or ".xaml" => new("<!--", "-->"),
            ".sql" => new("--"),
            ".py" or ".ps1" or ".rb" or ".sh" or ".bash" => new("#"),
            ".css" => new("/*", "*/"),
            _ => new("//")
        };
    }
}

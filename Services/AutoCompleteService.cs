using System.Text.RegularExpressions;
using KeyceCode.Models;

namespace KeyceCode.Services;

public sealed class AutoCompleteService
{
    private static readonly string[] Keywords =
    [
        "abstract", "async", "await", "bool", "break", "case", "catch", "class", "const",
        "continue", "decimal", "default", "delegate", "else", "enum", "event", "explicit",
        "extern", "false", "finally", "fixed", "for", "foreach", "if", "implicit", "in",
        "interface", "internal", "is", "lock", "namespace", "new", "null", "object", "operator",
        "out", "override", "params", "private", "protected", "public", "readonly", "ref", "return",
        "sealed", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
        "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile",
        "while", "var", "record", "init", "required", "get", "set", "value", "with", "yield"
    ];

    private static readonly string[] CommonMembers =
    [
        "Console", "WriteLine", "Write", "ReadLine", "Length", "ToString", "Equals", "GetHashCode",
        "String", "Math", "DateTime", "Task", "List", "Dictionary", "Count", "Add", "Remove", "Contains"
    ];

    private static readonly CompletionSuggestion[] Snippets =
    [
        new("cw — Console.WriteLine", "Console.WriteLine();", "Snippet"),
        new("for — boucle for", "for (int i = 0; i < length; i++)\n{\n    \n}", "Snippet"),
        new("if — condition", "if (condition)\n{\n    \n}", "Snippet"),
        new("class — classe C#", "class ClassName\n{\n    \n}", "Snippet")
    ];

    private static readonly IReadOnlyDictionary<string, CompletionSuggestion[]> LanguageSnippets =
        new Dictionary<string, CompletionSuggestion[]>(StringComparer.OrdinalIgnoreCase)
        {
            [".py"] = [
                new("def — fonction Python", "def function_name():\n    pass", "Snippet"),
                new("if — condition Python", "if condition:\n    pass", "Snippet")],
            [".js"] = [
                new("function — fonction JavaScript", "function functionName() {\n    \n}", "Snippet"),
                new("console.log — journalisation", "console.log();", "Snippet")],
            [".jsx"] = [
                new("function — composant React", "function Component() {\n    return (<div></div>);\n}", "Snippet"),
                new("useState — état React", "const [value, setValue] = useState(initialValue);", "Snippet")],
            [".ts"] = [
                new("function — fonction TypeScript", "function functionName(): void {\n    \n}", "Snippet"),
                new("interface — contrat TypeScript", "interface Name {\n    \n}", "Snippet")],
            [".tsx"] = [
                new("function — composant React TSX", "function Component(): JSX.Element {\n    return (<div></div>);\n}", "Snippet"),
                new("interface — props React", "interface Props {\n    \n}", "Snippet")],
            [".php"] = [new("function — fonction PHP", "function functionName(): void\n{\n    \n}", "Snippet")],
            [".java"] = [new("class — classe Java", "public class ClassName {\n    \n}", "Snippet")],
            [".go"] = [new("func — fonction Go", "func functionName() {\n    \n}", "Snippet")],
            [".rs"] = [new("fn — fonction Rust", "fn function_name() {\n    \n}", "Snippet")],
            [".sql"] = [new("SELECT — requête SQL", "SELECT *\nFROM table_name\nWHERE condition;", "Snippet")],
            [".html"] = [new("html — structure HTML", "<!DOCTYPE html>\n<html>\n    \n</html>", "Snippet")],
            [".htm"] = [new("html — structure HTML", "<!DOCTYPE html>\n<html>\n    \n</html>", "Snippet")],
            [".css"] = [new("rule — règle CSS", "selector {\n    property: value;\n}", "Snippet")],
            [".scss"] = [new("rule — règle SCSS", "selector {\n    $color: #000;\n    color: $color;\n}", "Snippet")],
            [".less"] = [new("rule — règle LESS", "@color: #000;\nselector {\n    color: @color;\n}", "Snippet")],
            [".md"] = [new("heading — titre Markdown", "# Titre\n\nTexte à écrire", "Snippet")],
            [".json"] = [new("object — objet JSON", "{\n    \"property\": \"value\"\n}", "Snippet")],
            [".yaml"] = [new("mapping — bloc YAML", "name: value\nitems:\n  - first", "Snippet")],
            [".yml"] = [new("mapping — bloc YAML", "name: value\nitems:\n  - first", "Snippet")],
            [".ps1"] = [new("param — paramètre PowerShell", "param(\n    [string]$Name\n)", "Snippet")],
            [".psm1"] = [new("function — fonction PowerShell", "function Get-Value {\n    param([string]$Name)\n    return $Name\n}", "Snippet")],
            [".sh"] = [new("script — script Bash", "#!/usr/bin/env bash\nset -euo pipefail\n", "Snippet")],
            [".bash"] = [new("script — script Bash", "#!/usr/bin/env bash\nset -euo pipefail\n", "Snippet")],
            [".bat"] = [new("script — script Batch", "@echo off\nsetlocal\n", "Snippet")],
            [".cmd"] = [new("script — script Batch", "@echo off\nsetlocal\n", "Snippet")]
        };

    private static readonly IReadOnlyDictionary<string, string[]> LanguageKeywords =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [".py"] = ["and", "as", "assert", "async", "await", "def", "elif", "except", "finally", "for", "from", "if", "import", "in", "is", "lambda", "None", "not", "or", "pass", "raise", "return", "True", "False", "try", "while", "with", "yield"],
            [".js"] = ["async", "await", "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "else", "export", "extends", "finally", "for", "from", "function", "if", "import", "in", "instanceof", "let", "new", "null", "return", "switch", "this", "throw", "try", "typeof", "undefined", "var", "while", "yield"],
            [".jsx"] = ["async", "await", "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "else", "export", "extends", "finally", "for", "from", "function", "if", "import", "in", "instanceof", "let", "new", "null", "return", "switch", "this", "throw", "try", "typeof", "undefined", "var", "while", "yield"],
            [".ts"] = ["abstract", "as", "async", "await", "class", "const", "declare", "enum", "export", "extends", "function", "implements", "import", "interface", "keyof", "let", "namespace", "never", "new", "private", "public", "readonly", "return", "type", "unknown", "var", "void", "while"],
            [".tsx"] = ["abstract", "as", "async", "await", "class", "const", "declare", "enum", "export", "extends", "function", "implements", "import", "interface", "keyof", "let", "namespace", "never", "new", "private", "public", "readonly", "return", "type", "unknown", "var", "void", "while"],
            [".php"] = ["abstract", "array", "as", "break", "callable", "class", "const", "continue", "echo", "else", "elseif", "extends", "final", "fn", "foreach", "function", "if", "implements", "include", "interface", "namespace", "new", "null", "private", "protected", "public", "require", "return", "static", "throw", "trait", "try", "use", "while"],
            [".java"] = ["abstract", "assert", "boolean", "break", "byte", "case", "catch", "char", "class", "const", "continue", "default", "do", "double", "else", "enum", "extends", "final", "finally", "float", "for", "if", "implements", "import", "instanceof", "int", "interface", "long", "new", "package", "private", "protected", "public", "return", "static", "super", "switch", "this", "throw", "throws", "try", "void", "while"],
            [".go"] = ["break", "case", "chan", "const", "continue", "default", "defer", "else", "fallthrough", "for", "func", "go", "goto", "if", "import", "interface", "map", "package", "range", "return", "select", "struct", "switch", "type", "var"],
            [".rs"] = ["as", "async", "await", "break", "const", "continue", "crate", "dyn", "else", "enum", "extern", "fn", "for", "if", "impl", "in", "let", "loop", "match", "mod", "move", "mut", "pub", "ref", "return", "self", "Self", "static", "struct", "trait", "type", "unsafe", "use", "where", "while"],
            [".sql"] = ["ADD", "ALTER", "AND", "AS", "ASC", "BEGIN", "CASE", "COMMIT", "CREATE", "DELETE", "DESC", "DROP", "ELSE", "END", "FROM", "GROUP", "HAVING", "INSERT", "INTO", "JOIN", "NOT", "NULL", "ON", "OR", "ORDER", "SELECT", "SET", "TABLE", "THEN", "UNION", "UPDATE", "VALUES", "WHEN", "WHERE"]
        };

    public IReadOnlyList<string> GetSuggestions(string source, int offset, string? extension = null)
        => GetCompletionItems(source, offset, extension).Select(item => item.DisplayText).ToArray();

    public IReadOnlyList<CompletionSuggestion> GetCompletionItems(string source, int offset, string? extension = null)
    {
        source ??= string.Empty;
        offset = Math.Clamp(offset, 0, source.Length);
        var start = offset;
        while (start > 0 && (char.IsLetterOrDigit(source[start - 1]) || source[start - 1] == '_')) start--;
        var prefix = source[start..offset];
        var identifiers = Regex.Matches(source, @"\b[A-Za-z_][A-Za-z0-9_]*\b")
            .Select(match => match.Value);

        var languageKeywords = LanguageKeywords.TryGetValue(NormalizeExtension(extension), out var selected)
            ? selected
            : Keywords;
        var snippets = LanguageSnippets.TryGetValue(NormalizeExtension(extension), out var selectedSnippets)
            ? selectedSnippets
            : Snippets;
        var words = languageKeywords.Concat(CommonMembers).Concat(identifiers)
            .Select(value => new CompletionSuggestion(value, value, "Suggestion"));
        return words.Concat(snippets)
            .Where(item => item.DisplayText.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .GroupBy(item => item.DisplayText, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(item => item.DisplayText.Equals(prefix, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(item => item.Kind == "Snippet" ? 0 : 1)
            .ThenBy(item => item.DisplayText)
            .Take(80)
            .ToArray();
    }

    private static string NormalizeExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension)) return ".cs";
        var value = extension.Trim().ToLowerInvariant();
        return value.StartsWith(".", StringComparison.Ordinal) ? value : "." + value;
    }
}

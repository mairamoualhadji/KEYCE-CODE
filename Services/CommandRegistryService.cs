namespace KeyceCode.Services;

/// <summary>
/// Registre central des commandes applicatives partagé entre les menus,
/// les raccourcis et la palette de commandes (Ctrl+Maj+P).
/// </summary>
public sealed class CommandRegistryService
{
    private readonly List<RegisteredCommand> commands = [];

    public IReadOnlyList<RegisteredCommand> Commands => commands;

    public void Clear() => commands.Clear();

    public void Register(
        string category,
        string label,
        Action action,
        string? shortcutText = null,
        bool hiddenInExamMode = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(action);

        var cleanLabel = label.TrimEnd('…').Trim();
        var display = string.IsNullOrWhiteSpace(shortcutText)
            ? $"{category} : {cleanLabel}"
            : $"{category} : {cleanLabel} ({shortcutText})";

        var existingIndex = commands.FindIndex(item =>
            string.Equals(item.Category, category, StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.Label, cleanLabel, StringComparison.OrdinalIgnoreCase));

        var entry = new RegisteredCommand(category, cleanLabel, display, action, shortcutText, hiddenInExamMode);
        if (existingIndex >= 0) commands[existingIndex] = entry;
        else commands.Add(entry);
    }

    public IReadOnlyList<(string Label, Action Action)> GetPaletteEntries(bool examMode)
        => commands
            .Where(command => !examMode || !command.HiddenInExamMode)
            .Select(command => (command.PaletteLabel, command.Action))
            .ToArray();
}

public sealed record RegisteredCommand(
    string Category,
    string Label,
    string PaletteLabel,
    Action Action,
    string? ShortcutText = null,
    bool HiddenInExamMode = false);

namespace KeyceCode.Services;

/// <summary>Politique configurable et journal d'audit pour le mode examen.</summary>
public sealed record ExamPolicy(
    bool DisableAi = true,
    bool DisableTerminal = true,
    bool DisableExtensions = true,
    bool DisableClipboard = true);

public sealed class ExamPolicyService
{
    private readonly string auditLogPath;
    private readonly object gate = new();

    public ExamPolicyService(string? auditLogPath = null)
    {
        this.auditLogPath = auditLogPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KeyceCode",
            "exam-audit.log");
    }

    public ExamPolicy Policy { get; set; } = new();

    public bool IsFeatureBlocked(string feature, bool examModeActive)
    {
        if (!examModeActive) return false;
        return feature.ToUpperInvariant() switch
        {
            "IA" or "AI" => Policy.DisableAi,
            "TERMINAL" => Policy.DisableTerminal,
            "EXTENSIONS" => Policy.DisableExtensions,
            "CLIPBOARD" or "PRESSE-PAPIERS" => Policy.DisableClipboard,
            _ => false
        };
    }

    public void RecordEvent(string eventName, string details)
    {
        try
        {
            var dir = Path.GetDirectoryName(auditLogPath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            var line = $"{DateTimeOffset.UtcNow:O} | {eventName} | {details}{Environment.NewLine}";
            lock (gate)
                File.AppendAllText(auditLogPath, line);
        }
        catch
        {
            // Ne pas bloquer l'interface si le journal est en lecture seule
        }
    }

    public IReadOnlyList<string> ReadAuditLog()
    {
        try
        {
            if (!File.Exists(auditLogPath)) return [];
            lock (gate)
                return File.ReadAllLines(auditLogPath);
        }
        catch
        {
            return [];
        }
    }
}

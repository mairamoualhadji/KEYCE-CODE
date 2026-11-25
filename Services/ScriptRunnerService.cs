using System.ComponentModel;
using KeyceCode.Models;

namespace KeyceCode.Services;

public sealed class ScriptRunnerService
{
    private readonly ToolDetectionService toolDetection = new();
    private ProcessSession? session;
    private volatile bool busy;

    public event Action<string, OutputKind>? OutputReceived;
    public bool IsRunning => busy;

    public async Task<int> RunAsync(LanguageCommand command, string workingDirectory, CancellationToken cancellationToken = default)
    {
        if (busy) throw new InvalidOperationException("Un programme est déjà en cours.");
        busy = true;

        var (resolvedExecutable, environmentOverrides) = PrepareExecution(command);
        using var current = new ProcessSession(resolvedExecutable, command.Arguments, workingDirectory, environmentOverrides);
        current.OutputReceived += (text, kind) => OutputReceived?.Invoke(text, kind);
        session = current;
        try { return await current.RunAsync(cancellationToken); }
        catch (Win32Exception) { throw new InvalidOperationException($"Impossible de lancer « {command.Executable} ». Vérifiez que l’outil est installé et présent dans le PATH."); }
        finally { session = null; busy = false; }
    }

    public void SendInput(string text) => session?.Write(text + Environment.NewLine);
    public void Stop() => session?.Kill();

    private (string Executable, IReadOnlyDictionary<string, string> EnvironmentOverrides) PrepareExecution(LanguageCommand command)
    {
        var toolDirectories = new List<string>();
        var executable = command.Executable;

        if (!executable.Equals("cmd", StringComparison.OrdinalIgnoreCase) && !Path.IsPathRooted(executable))
        {
            var inspectedExecutable = toolDetection.Inspect(executable);
            if (inspectedExecutable.IsAvailable && !string.IsNullOrWhiteSpace(inspectedExecutable.ResolvedPath))
            {
                executable = inspectedExecutable.ResolvedPath;
                if (Path.GetDirectoryName(executable) is { } dir) toolDirectories.Add(dir);
            }
        }

        if (command.RequiredTools is { Count: > 0 })
        {
            foreach (var tool in command.RequiredTools)
            {
                var status = toolDetection.Inspect(tool);
                if (status.IsAvailable && !string.IsNullOrWhiteSpace(status.ResolvedPath)
                    && Path.GetDirectoryName(status.ResolvedPath) is { } directory)
                {
                    toolDirectories.Add(directory);
                }
            }
        }

        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["PATH"] = ToolDetectionService.BuildEffectivePath(toolDirectories)
        };
        if (command.Language.Equals("Python", StringComparison.OrdinalIgnoreCase))
            overrides["PYTHONUNBUFFERED"] = "1";

        return (executable, overrides);
    }
}

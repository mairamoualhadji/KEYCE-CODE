using KeyceCode.Models;

namespace KeyceCode.Services;

internal interface IShellSession : IDisposable
{
    event Action<string, OutputKind>? OutputReceived;

    bool IsRunning { get; }

    Task<int> ExecuteAsync(string command, CancellationToken cancellationToken = default);

    void Write(string text);

    void Kill();
}

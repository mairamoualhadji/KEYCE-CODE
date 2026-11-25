using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using KeyceCode.Models;

namespace KeyceCode.Services;

/// <summary>
/// Session de terminal basée sur Windows Pseudo Console (ConPTY).
/// Elle fournit un vrai flux console bidirectionnel pour les programmes
/// interactifs et garde le moteur redirigé comme repli dans TerminalService.
/// </summary>
internal sealed class ConPtyShellSession : IShellSession
{
    private const string ExitMarker = "__KEYCE_CODE_EXIT_";
    private readonly SafeFileHandle inputWrite;
    private readonly SafeFileHandle outputRead;
    private readonly FileStream inputStream;
    private readonly StreamReader outputReader;
    private readonly Process process;
    private readonly IntPtr pseudoConsole;
    private readonly SemaphoreSlim commandGate = new(1, 1);
    private readonly StringBuilder pendingOutput = new();
    private readonly string completionSuffix;
    private TaskCompletionSource<int>? commandCompletion;
    private bool disposed;

    public static bool IsSupported => ConPtyNative.IsSupported;

    public event Action<string, OutputKind>? OutputReceived;

    public bool IsRunning => !disposed && !process.HasExited;

    public ConPtyShellSession(string executable, string arguments, string workingDirectory, bool powerShell)
    {
        if (!IsSupported) throw new PlatformNotSupportedException("ConPTY nécessite Windows 10 1809 ou une version ultérieure.");
        if (!Directory.Exists(workingDirectory)) throw new DirectoryNotFoundException(workingDirectory);

        IntPtr inputRead = IntPtr.Zero;
        IntPtr outputWrite = IntPtr.Zero;
        IntPtr inputWriteHandle = IntPtr.Zero;
        IntPtr outputReadHandle = IntPtr.Zero;
        IntPtr attributeList = IntPtr.Zero;
        ConPtyNative.ProcessInformation processInformation = default;
        try
        {
            if (!ConPtyNative.CreatePipe(out inputRead, out inputWriteHandle, IntPtr.Zero, 0))
                throw ConPtyNative.LastWin32Error("CreatePipe (entrée ConPTY)");
            if (!ConPtyNative.CreatePipe(out outputReadHandle, out outputWrite, IntPtr.Zero, 0))
                throw ConPtyNative.LastWin32Error("CreatePipe (sortie ConPTY)");

            if (!ConPtyNative.SetHandleInformation(inputWriteHandle, ConPtyNative.HandleFlagInherit, 0) ||
                !ConPtyNative.SetHandleInformation(outputReadHandle, ConPtyNative.HandleFlagInherit, 0))
                throw ConPtyNative.LastWin32Error("SetHandleInformation ConPTY");

            var result = ConPtyNative.CreatePseudoConsole(new ConPtyNative.Coord(120, 40), inputRead, outputWrite, 0, out pseudoConsole);
            if (result != 0) throw new Win32Exception(result, "CreatePseudoConsole");

            ConPtyNative.CloseHandle(inputRead);
            inputRead = IntPtr.Zero;
            ConPtyNative.CloseHandle(outputWrite);
            outputWrite = IntPtr.Zero;

            inputWrite = new SafeFileHandle(inputWriteHandle, ownsHandle: true);
            inputWriteHandle = IntPtr.Zero;
            outputRead = new SafeFileHandle(outputReadHandle, ownsHandle: true);
            outputReadHandle = IntPtr.Zero;

            var size = IntPtr.Zero;
            ConPtyNative.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            if (size == IntPtr.Zero) throw ConPtyNative.LastWin32Error("InitializeProcThreadAttributeList");
            attributeList = Marshal.AllocHGlobal(size);
            if (!ConPtyNative.InitializeProcThreadAttributeList(attributeList, 1, 0, ref size))
                throw ConPtyNative.LastWin32Error("InitializeProcThreadAttributeList");

            if (!ConPtyNative.UpdateProcThreadAttribute(
                    attributeList,
                    0,
                    (UIntPtr)ConPtyNative.ProcThreadAttributePseudoConsole,
                    pseudoConsole,
                    (IntPtr)IntPtr.Size,
                    IntPtr.Zero,
                    IntPtr.Zero))
                throw ConPtyNative.LastWin32Error("UpdateProcThreadAttribute ConPTY");

            var commandLine = new StringBuilder($"\"{executable}\" {arguments}");
            var startup = new ConPtyNative.StartupInfoEx
            {
                StartupInfo = new ConPtyNative.StartupInfo
                {
                    cb = Marshal.SizeOf<ConPtyNative.StartupInfoEx>()
                },
                lpAttributeList = attributeList
            };

            if (!ConPtyNative.CreateProcess(
                    null,
                    commandLine,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    ConPtyNative.ExtendedStartupInfoPresent | ConPtyNative.CreateUnicodeEnvironment,
                    IntPtr.Zero,
                    workingDirectory,
                    ref startup,
                    out processInformation))
                throw ConPtyNative.LastWin32Error("CreateProcess ConPTY");

            process = Process.GetProcessById(checked((int)processInformation.dwProcessId));
            ConPtyNative.CloseHandle(processInformation.hThread);
            ConPtyNative.CloseHandle(processInformation.hProcess);

            completionSuffix = powerShell
                ? $"; Write-Output (\"{ExitMarker}{{0}}_\" + $(if ($?) {{ 0 }} else {{ 1 }}))"
                : $" & echo {ExitMarker}{{0}}!errorlevel!";
            inputStream = new FileStream(inputWrite, FileAccess.Write, 4096, isAsync: true);
            outputReader = new StreamReader(new FileStream(outputRead, FileAccess.Read, 4096, isAsync: true), GetConsoleEncoding(), detectEncodingFromByteOrderMarks: false);
            _ = PumpOutputAsync();
        }
        catch
        {
            if (processInformation.hThread != IntPtr.Zero) ConPtyNative.CloseHandle(processInformation.hThread);
            if (processInformation.hProcess != IntPtr.Zero) ConPtyNative.CloseHandle(processInformation.hProcess);
            if (attributeList != IntPtr.Zero)
            {
                try { ConPtyNative.DeleteProcThreadAttributeList(attributeList); } catch { }
                Marshal.FreeHGlobal(attributeList);
            }
            if (inputRead != IntPtr.Zero) ConPtyNative.CloseHandle(inputRead);
            if (outputWrite != IntPtr.Zero) ConPtyNative.CloseHandle(outputWrite);
            if (inputWriteHandle != IntPtr.Zero) ConPtyNative.CloseHandle(inputWriteHandle);
            if (outputReadHandle != IntPtr.Zero) ConPtyNative.CloseHandle(outputReadHandle);
            if (pseudoConsole != IntPtr.Zero) ConPtyNative.ClosePseudoConsole(pseudoConsole);
            throw;
        }
        finally
        {
            if (attributeList != IntPtr.Zero)
            {
                try { ConPtyNative.DeleteProcThreadAttributeList(attributeList); } catch { }
                Marshal.FreeHGlobal(attributeList);
            }
        }
    }

    public async Task<int> ExecuteAsync(string command, CancellationToken cancellationToken = default)
    {
        await commandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!IsRunning) return -1;
            pendingOutput.Clear();
            commandCompletion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var marker = ExitMarker + Guid.NewGuid().ToString("N") + "_";
            var commandLine = command + string.Format(completionSuffix, marker);
            await WriteAsync(commandLine + Environment.NewLine, cancellationToken).ConfigureAwait(false);
            using var registration = cancellationToken.Register(() => commandCompletion.TrySetCanceled(cancellationToken));
            return await commandCompletion.Task.ConfigureAwait(false);
        }
        finally
        {
            commandCompletion = null;
            commandGate.Release();
        }
    }

    public void Write(string text)
    {
        try
        {
            if (!IsRunning) return;
            inputStream.Write(Encoding.UTF8.GetBytes(text));
            inputStream.Flush();
        }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }

    public void Kill()
    {
        try
        {
            if (IsRunning) process.Kill(entireProcessTree: true);
        }
        catch { }
        commandCompletion?.TrySetResult(-1);
    }

    private async Task WriteAsync(string text, CancellationToken cancellationToken)
    {
        await inputStream.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken).ConfigureAwait(false);
        await inputStream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task PumpOutputAsync()
    {
        var buffer = new char[2048];
        try
        {
            int read;
            while ((read = await outputReader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                ProcessOutput(new string(buffer, 0, read));
        }
        catch (ObjectDisposedException) { }
        catch (IOException) { }
    }

    private void ProcessOutput(string chunk)
    {
        pendingOutput.Append(chunk);
        while (true)
        {
            var markerStart = pendingOutput.ToString().IndexOf(ExitMarker, StringComparison.Ordinal);
            if (markerStart < 0)
            {
                if (pendingOutput.Length > ExitMarker.Length)
                {
                    var safeLength = pendingOutput.Length - ExitMarker.Length;
                    var safe = pendingOutput.ToString(0, safeLength);
                    pendingOutput.Remove(0, safeLength);
                    OutputReceived?.Invoke(safe, OutputKind.StdOut);
                }
                return;
            }

            if (markerStart > 0)
            {
                OutputReceived?.Invoke(pendingOutput.ToString(0, markerStart), OutputKind.StdOut);
                pendingOutput.Remove(0, markerStart);
            }

            var newline = FindNewline(pendingOutput);
            if (newline < 0) return;
            var markerLine = StripAnsi(pendingOutput.ToString(0, newline)).Trim();
            pendingOutput.Remove(0, newline + 1);
            var lastSeparator = markerLine.LastIndexOf('_');
            var codeText = lastSeparator >= 0 ? markerLine[(lastSeparator + 1)..].Trim() : string.Empty;
            if (int.TryParse(codeText, out var code)) commandCompletion?.TrySetResult(code);
        }
    }

    private static int FindNewline(StringBuilder value)
    {
        for (var index = 0; index < value.Length; index++)
            if (value[index] is '\r' or '\n') return index;
        return -1;
    }

    private static string StripAnsi(string value) =>
        System.Text.RegularExpressions.Regex.Replace(value, "\\x1B(?:\\[[0-?]*[ -/]*[@-~]|\\][^\\x07]*(?:\\x07|\\x1B\\\\))", string.Empty);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Kill();
        try { inputStream.Dispose(); } catch { }
        try { outputReader.Dispose(); } catch { }
        try { ConPtyNative.ClosePseudoConsole(pseudoConsole); } catch { }
        process.Dispose();
        commandGate.Dispose();
        inputWrite.Dispose();
        outputRead.Dispose();
    }

    private static Encoding GetConsoleEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try { return Encoding.GetEncoding(CultureInfo.InstalledUICulture.TextInfo.OEMCodePage); }
        catch { return new UTF8Encoding(false); }
    }
}

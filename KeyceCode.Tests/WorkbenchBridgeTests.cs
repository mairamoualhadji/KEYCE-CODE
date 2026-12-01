using System.Text.Json;
using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class WorkbenchBridgeTests
{
    private static (WorkbenchBridge Bridge, List<string> Messages) CreateBridge()
    {
        var messages = new List<string>();
        var bridge = new WorkbenchBridge(
            json => messages.Add(json),
            _ => null);
        return (bridge, messages);
    }

    [Fact]
    public async Task HandlesCodeSymbolsFormatAndRename()
    {
        var (bridge, messages) = CreateBridge();
        using (bridge)
        {
            const string source = "class Demo { void Run() { int x = 1; int y = x + 2; } }";

            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "1",
                method = "code/symbols",
                @params = new { source }
            }));

            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "2",
                method = "code/format",
                @params = new { source, extension = ".cs" }
            }));

            var offset = source.IndexOf("x =", StringComparison.Ordinal);
            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "3",
                method = "code/rename",
                @params = new { source, offset, newName = "compteur" }
            }));

            Assert.Equal(3, messages.Count);
            Assert.All(messages, m => Assert.Contains("\"ok\":true", m));
            Assert.Contains("Run", messages[0]);
            Assert.Contains("compteur", messages[2]);
        }
    }

    [Fact]
    public async Task HandlesLiveAnalyzeAndLearningHints()
    {
        var (bridge, messages) = CreateBridge();
        using (bridge)
        {
            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "10",
                method = "code/liveAnalyze",
                @params = new { source = "class Bad { void M() { int a = ; } }", extension = ".cs" }
            }));

            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "11",
                method = "learning/getHint",
                @params = new { code = "CS1002" }
            }));

            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "12",
                method = "tools/list",
                @params = new { }
            }));

            Assert.Equal(3, messages.Count);
            Assert.All(messages, m => Assert.Contains("\"ok\":true", m));
            Assert.Contains("CS", messages[0]);
        }
    }

    [Fact]
    public async Task ReturnsStructuredErrorForUnknownMethod()
    {
        var (bridge, messages) = CreateBridge();
        using (bridge)
        {
            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "err1",
                method = "unknown/method",
                @params = new { }
            }));

            Assert.Single(messages);
            Assert.Contains("\"ok\":false", messages[0]);
            Assert.Contains("unknown/method", messages[0]);
        }
    }

    [Fact]
    public async Task HandlesTheStringWrappedEnvelopeProducedByWebView2()
    {
        var (bridge, messages) = CreateBridge();
        using (bridge)
        {
            var browserMessage = JsonSerializer.Serialize(new
            {
                id = "webview-envelope",
                method = "tools/list",
                @params = new { }
            });

            // This is the exact JSON shape obtained from WebMessageAsJson when
            // JavaScript uses postMessage(JSON.stringify(message)).
            var webMessageAsJson = JsonSerializer.Serialize(browserMessage);
            await bridge.HandleRawMessageAsync(webMessageAsJson);

            Assert.Single(messages);
            Assert.Contains("\"id\":\"webview-envelope\"", messages[0]);
            Assert.Contains("\"ok\":true", messages[0]);
        }
    }

    [Fact]
    public async Task ExposesCompletionTerminalAndDebugStatusForTheWorkbench()
    {
        var (bridge, messages) = CreateBridge();
        using (bridge)
        {
            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "complete",
                method = "code/complete",
                @params = new { source = "Console.", offset = 8, extension = ".cs" }
            }));
            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "terminal",
                method = "terminal/status",
                @params = new { }
            }));
            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "debug",
                method = "debug/status",
                @params = new { }
            }));

            Assert.Equal(3, messages.Count);
            Assert.All(messages, message => Assert.Contains("\"ok\":true", message));
            Assert.Contains("isRunning", messages[1]);
            Assert.Contains("isRunning", messages[2]);
        }
    }

    [Fact(Timeout = 15000)]
    public async Task RunsJavaScriptThroughTheLanguageRunnerBridge()
    {
        var (bridge, messages) = CreateBridge();
        using (bridge)
        {
            var script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "samples", "javascript", "test.js"));
            Assert.True(File.Exists(script), "Le script JavaScript d'intégration doit être présent.");

            await bridge.HandleRawMessageAsync(JsonSerializer.Serialize(new
            {
                id = "javascript-run",
                method = "run/file",
                @params = new { path = script }
            }));

            Assert.Contains(messages, message => message.Contains("SUCCES : Le script JavaScript", StringComparison.Ordinal));
            Assert.Contains(messages, message => message.Contains("\"language\":\"JavaScript\"", StringComparison.Ordinal)
                && message.Contains("\"success\":true", StringComparison.Ordinal));
        }
    }
}

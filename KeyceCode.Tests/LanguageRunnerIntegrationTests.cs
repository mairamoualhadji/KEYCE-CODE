using System.Text;
using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

[Collection("Process integration")]
public sealed class LanguageRunnerIntegrationTests
{
    private readonly LanguageRunnerService languageRunner = new();
    private readonly ToolDetectionService tools = new();

    [Fact]
    public async Task PythonScriptRunsThroughTheLanguageRunner()
    {
        await AssertScriptRuns("python", ".py", "print('KEYCE_PYTHON_OK')", "KEYCE_PYTHON_OK");
    }

    [Fact]
    public async Task JavaScriptRunsThroughTheLanguageRunner()
    {
        await AssertScriptRuns("node", ".js", "console.log('KEYCE_NODE_OK')", "KEYCE_NODE_OK");
    }

    [Fact]
    public async Task TypeScriptRunsThroughNode()
    {
        await AssertScriptRuns("node", ".ts", "const value: string = 'KEYCE_TS_OK'; console.log(value)", "KEYCE_TS_OK");
    }

    [Fact]
    public async Task PhpScriptRunsThroughTheLanguageRunner()
    {
        await AssertScriptRuns("php", ".php", "<?php echo 'KEYCE_PHP_OK';", "KEYCE_PHP_OK");
    }

    [Fact]
    public async Task PerlScriptRunsThroughTheLanguageRunner()
    {
        if (!tools.Inspect("perl").IsAvailable)
            return;
        await AssertScriptRuns("perl", ".pl", "print 'KEYCE_PERL_OK';", "KEYCE_PERL_OK");
    }

    [Fact]
    public async Task PowerShellScriptRunsThroughTheLanguageRunner()
    {
        await AssertScriptRuns("powershell", ".ps1", "Write-Output KEYCE_POWERSHELL_OK", "KEYCE_POWERSHELL_OK");
    }

    [Fact]
    public async Task BatchScriptRunsThroughTheLanguageRunner()
    {
        await AssertScriptRuns("cmd", ".bat", "@echo KEYCE_BATCH_OK", "KEYCE_BATCH_OK");
    }

    [Fact]
    public async Task ShellScriptRunsWithGitBashFallbackWhenInstalledOutsidePath()
    {
        var probe = languageRunner.Resolve(Path.Combine(Path.GetTempPath(), "Demo.sh"));
        if (probe is null || !Path.IsPathRooted(probe.Executable)) return;

        await AssertScriptRuns(probe.Executable, ".sh", "printf KEYCE_SHELL_OK", "KEYCE_SHELL_OK");
    }

    [Fact]
    public async Task LuaScriptRunsWithInstalledRuntimeFallback()
    {
        var probe = languageRunner.Resolve(Path.Combine(Path.GetTempPath(), "Demo.lua"));
        if (probe is null || !Path.IsPathRooted(probe.Executable)) return;

        await AssertScriptRuns(probe.Executable, ".lua", "io.write('KEYCE_LUA_OK')", "KEYCE_LUA_OK");
    }

    [Fact]
    public async Task RubyScriptRunsWithInstalledRuntimeFallback()
    {
        var probe = languageRunner.Resolve(Path.Combine(Path.GetTempPath(), "Demo.rb"));
        if (probe is null || !Path.IsPathRooted(probe.Executable)) return;

        await AssertScriptRuns(probe.Executable, ".rb", "print 'KEYCE_RUBY_OK'", "KEYCE_RUBY_OK");
    }

    [Fact]
    public async Task GoProgramRunsThroughTheLanguageRunner()
    {
        await AssertScriptRuns("go", ".go", "package main\nimport \"fmt\"\nfunc main(){fmt.Print(\"KEYCE_GO_OK\")}", "KEYCE_GO_OK");
    }

    [Fact]
    public async Task RustProgramCompilesAndRunsThroughTheLanguageRunner()
    {
        await AssertScriptRuns("rustc", ".rs", "fn main(){println!(\"KEYCE_RUST_OK\")}", "KEYCE_RUST_OK");
    }

    [Fact]
    public async Task JavaProgramCompilesAndRunsThroughTheLanguageRunner()
    {
        await AssertScriptRuns("javac", ".java", "class Demo{public static void main(String[] args){System.out.print(\"KEYCE_JAVA_OK\");}}", "KEYCE_JAVA_OK");
    }

    [Fact]
    public async Task CppProgramCompilesAndRunsThroughTheLanguageRunner()
    {
        await AssertScriptRuns("g++", ".cpp", "#include <iostream>\nint main(){std::cout << \"KEYCE_CPP_OK\";}", "KEYCE_CPP_OK");
    }

    [Fact]
    public async Task CProgramCompilesAndRunsThroughTheLanguageRunner()
    {
        await AssertScriptRuns("gcc", ".c", "#include <stdio.h>\nint main(){puts(\"KEYCE_C_OK\");}", "KEYCE_C_OK");
    }

    [Fact]
    public async Task PythonInteractiveInputWorksThroughScriptRunner()
    {
        var python = tools.Inspect("python");
        Assert.True(python.IsAvailable, python.Message);

        var directory = Path.Combine(Path.GetTempPath(), "KeyceCodeLanguageTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var filePath = Path.Combine(directory, "Interactive.py");
        try
        {
            await File.WriteAllTextAsync(filePath, "name = input('Name:')\nprint('HELLO_' + name)\n");
            var command = languageRunner.Resolve(filePath);
            Assert.NotNull(command);

            var output = new StringBuilder();
            var promptSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var runner = new ScriptRunnerService();
            runner.OutputReceived += (text, _) =>
            {
                output.Append(text);
                if (output.ToString().Contains("Name:", StringComparison.Ordinal))
                    promptSeen.TrySetResult();
            };

            var runTask = runner.RunAsync(command!, directory);
            await Task.WhenAny(promptSeen.Task, Task.Delay(5000));
            runner.SendInput("KEYCE");
            var exitCode = await runTask;

            Assert.Equal(0, exitCode);
            Assert.Contains("HELLO_KEYCE", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }

    private async Task AssertScriptRuns(string requiredTool, string extension, string source, string expectedOutput)
    {
        var tool = tools.Inspect(requiredTool);
        Assert.True(tool.IsAvailable, tool.Message);

        var directory = Path.Combine(Path.GetTempPath(), "KeyceCodeLanguageTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var filePath = Path.Combine(directory, "Demo" + extension);
        try
        {
            await File.WriteAllTextAsync(filePath, source);
            var command = languageRunner.Resolve(filePath);
            Assert.NotNull(command);
            Assert.All(languageRunner.CheckTools(command!), status => Assert.True(status.IsAvailable, status.Message));

            var output = new StringBuilder();
            var runner = new ScriptRunnerService();
            runner.OutputReceived += (text, _) => output.Append(text);
            var exitCode = await runner.RunAsync(command!, directory);

            Assert.True(exitCode == 0, $"Commande : {command.Executable} {command.Arguments}\nCode de sortie {exitCode}. Sortie : {output}");
            Assert.Contains(expectedOutput, output.ToString(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }
}

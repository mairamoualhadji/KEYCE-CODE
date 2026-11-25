using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class LanguageRunnerServiceTests
{
    [Theory]
    [InlineData("demo.py", "Python", "python")]
    [InlineData("demo.js", "JavaScript", "node")]
    [InlineData("demo.go", "Go", "go")]
    [InlineData("demo.java", "Java", "cmd")]
    [InlineData("demo.cpp", "C++", "cmd")]
    [InlineData("demo.rs", "Rust", "cmd")]
    [InlineData("demo.ts", "TypeScript", "node")]
    [InlineData("demo.ps1", "PowerShell", "powershell")]
    [InlineData("demo.bat", "Batch", "cmd")]
    public void Resolve_ReturnsCommandForKnownLanguage(string fileName, string language, string executable)
    {
        var command = new LanguageRunnerService().Resolve(Path.Combine(Path.GetTempPath(), fileName));
        Assert.NotNull(command);
        Assert.Equal(language, command.Language);
        Assert.Equal(executable, command.Executable);
    }

    [Fact]
    public void Resolve_JavaCompilesThenRunsTheClass()
    {
        var path = Path.Combine(Path.GetTempPath(), "Demo.java");
        var command = new LanguageRunnerService().Resolve(path);

        Assert.NotNull(command);
        Assert.Equal("cmd", command.Executable);
        Assert.Contains("javac", command.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("java -cp", command.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new[] { "javac", "java" }, command.RequiredTools);
    }

    [Fact]
    public void Resolve_NativeCompilationsUseDifferentTemporaryOutputs()
    {
        var service = new LanguageRunnerService();
        var first = service.Resolve(Path.Combine(Path.GetTempPath(), "Demo.c"));
        var second = service.Resolve(Path.Combine(Path.GetTempPath(), "Demo.c"));

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first!.Arguments, second!.Arguments);
    }

    [Fact]
    public void Resolve_ShellUsesGitBashWhenInstalledOutsidePath()
    {
        var command = new LanguageRunnerService().Resolve(Path.Combine(Path.GetTempPath(), "demo.sh"));

        Assert.NotNull(command);
        if (File.Exists(@"C:\Program Files\Git\bin\bash.exe"))
            Assert.Equal(@"C:\Program Files\Git\bin\bash.exe", command!.Executable);
        else
            Assert.Equal("bash", command!.Executable);
    }

    [Theory]
    [InlineData("demo.lua", "Lua", "lua")]
    [InlineData("demo.rb", "Ruby", "ruby")]
    [InlineData("demo.pl", "Perl", "perl")]
    public void Resolve_ScriptingProfilesKeepTheirLanguageAndTool(string fileName, string language, string fallbackTool)
    {
        var command = new LanguageRunnerService().Resolve(Path.Combine(Path.GetTempPath(), fileName));

        Assert.NotNull(command);
        Assert.Equal(language, command!.Language);
        Assert.Equal(fallbackTool, Path.GetFileNameWithoutExtension(command.Executable));
    }

    [Fact]
    public void Resolve_ReturnsNullForUnknownExtension()
        => Assert.Null(new LanguageRunnerService().Resolve("demo.unknown"));

    [Theory]
    [InlineData("main.c", "C")]
    [InlineData("main.cpp", "C++")]
    [InlineData("main.rs", "Rust")]
    [InlineData("Demo.java", "Java")]
    [InlineData("main.go", "Go")]
    [InlineData("app.py", "Python")]
    [InlineData("index.php", "PHP")]
    [InlineData("app.js", "JavaScript")]
    public void ResolveCompile_ReturnsCommandForCompilableOrCheckableLanguages(string fileName, string expectedLanguage)
    {
        var command = new LanguageRunnerService().ResolveCompile(Path.Combine(Path.GetTempPath(), fileName));

        Assert.NotNull(command);
        Assert.Equal(expectedLanguage, command!.Language);
        Assert.NotEmpty(command.RequiredTools ?? []);
    }
}

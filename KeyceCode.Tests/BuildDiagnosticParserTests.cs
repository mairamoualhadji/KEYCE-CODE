using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class BuildDiagnosticParserTests
{
    [Fact]
    public void Parse_ExtractsGccAndGppErrorsWithLineAndColumn()
    {
        var output = @"C:\temp\main.cpp:12:5: error: 'cout' was not declared in this scope
C:\temp\main.c:4:9: warning: unused variable 'x' [-Wunused-variable]";

        var diagnostics = BuildDiagnosticParser.Parse(output);

        Assert.Equal(2, diagnostics.Count);
        Assert.Equal(@"C:\temp\main.cpp", diagnostics[0].File);
        Assert.Equal(12, diagnostics[0].Line);
        Assert.Equal(5, diagnostics[0].Column);
        Assert.Equal("error", diagnostics[0].Severity);
        Assert.Contains("cout", diagnostics[0].Message);

        Assert.Equal("warning", diagnostics[1].Severity);
        Assert.Equal(4, diagnostics[1].Line);
    }

    [Fact]
    public void Parse_ExtractsJavaRustPythonAndGoDiagnostics()
    {
        var output = @"Demo.java:7: error: ';' expected
error[E0425]: cannot find value `x` in this scope
 --> src/main.rs:9:13
  File ""C:\proj\app.py"", line 15, in <module>
    print(missing)
NameError: name 'missing' is not defined
./main.go:6:2: undefined: fmt";

        var diagnostics = BuildDiagnosticParser.Parse(output, @"C:\proj\main.go");

        Assert.Equal(4, diagnostics.Count);
        Assert.Contains(diagnostics, d => d.File == "Demo.java" && d.Line == 7 && d.Severity == "error");
        Assert.Contains(diagnostics, d => d.File == "src/main.rs" && d.Line == 9 && d.Column == 13 && d.Code == "E0425");
        Assert.Contains(diagnostics, d => d.File == @"C:\proj\app.py" && d.Line == 15 && d.Message.Contains("NameError"));
        Assert.Contains(diagnostics, d => d.File == @"C:\proj\main.go" && d.Line == 6 && d.Column == 2);
    }
}

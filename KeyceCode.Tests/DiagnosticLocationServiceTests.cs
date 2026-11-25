using KeyceCode.Models;
using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class DiagnosticLocationServiceTests
{
    private readonly DiagnosticLocationService service = new();

    [Fact]
    public void GetRange_MapsOneBasedColumnsOnCrLfLines()
    {
        var range = service.GetRange("first\r\nsecond\r\nthird", new Diagnostic
        {
            Line = 2, Column = 2, EndLine = 2, EndColumn = 5
        });

        Assert.Equal(8, range.Start);
        Assert.Equal(3, range.Length);
    }

    [Fact]
    public void GetRange_MapsMultiLineDiagnostic()
    {
        var range = service.GetRange("abc\ndef\nghi", new Diagnostic
        {
            Line = 1, Column = 2, EndLine = 2, EndColumn = 3
        });

        Assert.Equal(1, range.Start);
        Assert.Equal(5, range.Length);
    }

    [Fact]
    public void GetRange_ClampsInvalidCoordinatesAndStillHighlightsCharacter()
    {
        var range = service.GetRange("abc", new Diagnostic
        {
            Line = 1, Column = 99, EndLine = 1, EndColumn = 0
        });

        Assert.Equal(3, range.Start);
        Assert.Equal(0, range.Length);

        var highlight = service.GetRange("abc", new Diagnostic
        {
            Line = 1, Column = 2, EndLine = 1, EndColumn = 2
        });
        Assert.Equal(1, highlight.Start);
        Assert.Equal(1, highlight.Length);
    }

    [Fact]
    public void GetOffset_ClampsMissingLineToDocumentEnd()
    {
        Assert.Equal(3, service.GetOffset("abc", 99, 1));
    }
}

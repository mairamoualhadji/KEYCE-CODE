using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class CommentSyntaxServiceTests
{
    [Theory]
    [InlineData(".cs", "//", "")]
    [InlineData("py", "#", "")]
    [InlineData(".sql", "--", "")]
    [InlineData(".html", "<!--", "-->")]
    [InlineData(".xml", "<!--", "-->")]
    [InlineData(".css", "/*", "*/")]
    public void ResolvesCommentDelimiters(string extension, string prefix, string suffix)
    {
        var syntax = CommentSyntaxService.ForExtension(extension);

        Assert.Equal(prefix, syntax.Prefix);
        Assert.Equal(suffix, syntax.Suffix);
    }

    [Fact]
    public void UnknownExtensionUsesCStyleLineComments()
    {
        Assert.Equal("//", CommentSyntaxService.ForExtension(".unknown").Prefix);
    }
}

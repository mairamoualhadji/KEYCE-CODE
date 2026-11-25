using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class AutoCompleteServiceTests
{
    [Fact]
    public void GetSuggestions_ReturnsKeywordsAndIdentifiersMatchingPrefix()
    {
        var service = new AutoCompleteService();
        var suggestions = service.GetSuggestions("string customerName; con", 26);

        Assert.Contains("continue", suggestions);
        Assert.Contains("Console", service.GetSuggestions("Con", 3));
    }

    [Fact]
    public void GetCompletionItems_ProvidesSnippetWithSeparateInsertText()
    {
        var item = Assert.Single(new AutoCompleteService().GetCompletionItems("cw", 2), item => item.Kind == "Snippet");

        Assert.Equal("cw — Console.WriteLine", item.DisplayText);
        Assert.Equal("Console.WriteLine();", item.InsertText);
    }

    [Theory]
    [InlineData(".py", "def")]
    [InlineData(".js", "function")]
    [InlineData(".ts", "interface")]
    [InlineData(".php", "echo")]
    [InlineData(".java", "boolean")]
    [InlineData(".go", "func")]
    [InlineData(".rs", "match")]
    [InlineData(".sql", "SELECT")]
    public void GetSuggestions_UsesTheOpenedLanguageKeywords(string extension, string keyword)
    {
        Assert.Contains(keyword, new AutoCompleteService().GetSuggestions(keyword[..1], 1, extension));
    }

    [Theory]
    [InlineData(".py", "def — fonction Python", "def function_name()")]
    [InlineData(".js", "function — fonction JavaScript", "function functionName()")]
    [InlineData(".sql", "SELECT — requête SQL", "SELECT *")]
    [InlineData(".jsx", "function — composant React", "function Component()")]
    [InlineData(".tsx", "function — composant React TSX", "function Component()")]
    [InlineData(".html", "html — structure HTML", "<!DOCTYPE html>")]
    [InlineData(".scss", "rule — règle SCSS", "selector {")]
    [InlineData(".md", "heading — titre Markdown", "# Titre")]
    [InlineData(".ps1", "param — paramètre PowerShell", "param(")]
    [InlineData(".sh", "script — script Bash", "#!/usr/bin/env bash")]
    public void GetCompletionItems_UsesLanguageSpecificSnippets(string extension, string displayText, string insertText)
    {
        var item = Assert.Single(new AutoCompleteService().GetCompletionItems(displayText[..1], 1, extension), item => item.DisplayText == displayText);

        Assert.StartsWith(insertText, item.InsertText, StringComparison.Ordinal);
    }
}

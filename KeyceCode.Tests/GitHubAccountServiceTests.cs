using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class GitHubAccountServiceTests
{
    [Fact]
    public void ParseAccounts_RemovesBlankLinesAndDuplicates()
    {
        var accounts = GitHubAccountService.ParseAccounts("gracejbl\r\n\r\ngracejbl\nother-user\n");

        Assert.Equal(["gracejbl", "other-user"], accounts.Select(account => account.Login));
    }

    [Fact]
    public void ParseAccounts_DoesNotExposeCredentialFields()
    {
        var accounts = GitHubAccountService.ParseAccounts("gracejbl");

        Assert.Single(accounts);
        Assert.DoesNotContain("token", accounts[0].Login, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseAccounts_FiltersSensitiveCredentialLines()
    {
        var accounts = GitHubAccountService.ParseAccounts(
            "gracejbl\nghp_secret_value\ngithub_pat_secret\npassword=hidden\nother-user");

        Assert.Equal(["gracejbl", "other-user"], accounts.Select(account => account.Login));
    }

    [Fact]
    public void ParseAccounts_EmptyCredentialManagerOutputMeansNoAccount()
    {
        Assert.Empty(GitHubAccountService.ParseAccounts(string.Empty));
    }

    [Theory]
    [InlineData("")]
    [InlineData("user name")]
    [InlineData("user\"name")]
    public async Task LogoutAsync_RejectsInvalidAccountNamesWithoutLaunchingGit(string login)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => new GitHubAccountService().LogoutAsync(login));
    }
}

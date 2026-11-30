using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class WindowsCredentialStoreTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad name")]
    [InlineData("bad/name")]
    public void Target_RejectsInvalidSecretNames(string name)
    {
        Assert.Throws<ArgumentException>(() => WindowsCredentialStore.Target(name));
    }

    [Fact]
    public void SetGetDelete_RoundTripsAndRevokesSecret()
    {
        var store = new WindowsCredentialStore();
        var key = $"test_secret_{Guid.NewGuid():N}";
        try
        {
            Assert.Null(store.Get(key));

            store.Set(key, "valeur-confidentielle-123");
            Assert.Equal("valeur-confidentielle-123", store.Get(key));

            // Révocation via valeur vide
            store.Set(key, "");
            Assert.Null(store.Get(key));

            // Suppression idempotente
            store.Delete(key);
            Assert.Null(store.Get(key));
        }
        finally
        {
            store.Delete(key);
        }
    }
}

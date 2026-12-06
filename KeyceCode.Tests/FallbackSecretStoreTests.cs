using System.ComponentModel;
using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class FallbackSecretStoreTests
{
    [Fact]
    public void Set_WritesEncryptedFallbackEvenWhenCredentialManagerAcceptsWrite()
    {
        var primary = new FakeSecretStore();
        var fallback = new FakeSecretStore();
        var store = new FallbackSecretStore(primary, fallback);

        store.Set("GeminiApiKey1", "test-key");

        Assert.Equal("test-key", primary.Get("GeminiApiKey1"));
        Assert.Equal("test-key", fallback.Get("GeminiApiKey1"));
        Assert.Equal("test-key", store.Get("GeminiApiKey1"));
    }

    [Fact]
    public void Get_UsesFallbackWhenCredentialManagerReadIsDenied()
    {
        var primary = new FakeSecretStore { ReadFailure = true };
        var fallback = new FakeSecretStore { ["GroqApiKey1"] = "test-key" };

        var value = new FallbackSecretStore(primary, fallback).Get("GroqApiKey1");

        Assert.Equal("test-key", value);
    }

    [Fact]
    public void Set_StillSucceedsWhenCredentialManagerWriteIsDenied()
    {
        var primary = new FakeSecretStore { WriteFailure = true };
        var fallback = new FakeSecretStore();

        new FallbackSecretStore(primary, fallback).Set("GroqApiKey2", "test-key");

        Assert.Equal("test-key", fallback.Get("GroqApiKey2"));
    }

    private sealed class FakeSecretStore : Dictionary<string, string>, ISecretStore
    {
        public bool ReadFailure { get; init; }
        public bool WriteFailure { get; init; }

        public string? Get(string name)
        {
            if (ReadFailure) throw new Win32Exception(5);
            return TryGetValue(name, out var value) ? value : null;
        }

        public void Set(string name, string value)
        {
            if (WriteFailure) throw new Win32Exception(5);
            this[name] = value;
        }

        public void Delete(string name) => Remove(name);
    }
}

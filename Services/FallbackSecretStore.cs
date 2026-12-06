using System.ComponentModel;

namespace KeyceCode.Services;

/// <summary>Prefers Windows Credential Manager and falls back to current-user DPAPI storage.</summary>
public sealed class FallbackSecretStore(ISecretStore primary, ISecretStore fallback) : ISecretStore
{
    public string? Get(string name)
    {
        // DPAPI is written on every save. Prefer it so a stale/unreadable
        // Credential Manager entry can never hide the most recently saved key.
        try
        {
            var fallbackValue = fallback.Get(name);
            if (!string.IsNullOrWhiteSpace(fallbackValue)) return fallbackValue;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException) { }

        try
        {
            return primary.Get(name);
        }
        catch (Win32Exception) { }
        return null;
    }

    public void Set(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Delete(name);
            return;
        }

        // Persist the DPAPI copy even when Windows Credential Manager appears
        // writable: on some Windows profiles it accepts writes but rejects
        // later reads. Keep both stores in sync whenever possible.
        Exception? fallbackFailure = null;
        try { fallback.Set(name, value); }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException)
        {
            fallbackFailure = ex;
        }

        try
        {
            primary.Set(name, value);
        }
        catch (Win32Exception ex)
        {
            if (fallbackFailure is not null)
                throw new InvalidOperationException("Impossible d’enregistrer la clé dans Credential Manager ou dans le stockage chiffré DPAPI.", new AggregateException(fallbackFailure, ex));
        }
    }

    public void Delete(string name)
    {
        try { primary.Delete(name); }
        catch (Win32Exception) { }
        fallback.Delete(name);
    }
}

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace KeyceCode.Services;

/// <summary>Stores secrets encrypted for the current Windows user when Credential Manager is unavailable.</summary>
public sealed class DpapiSecretStore : ISecretStore
{
    private const int CryptProtectUiForbidden = 0x1;
    private static readonly string SecretDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KEYCE CODE", "Secrets");

    public string? Get(string name)
    {
        var path = GetPath(name);
        if (!File.Exists(path)) return null;

        var protectedBytes = File.ReadAllBytes(path);
        try
        {
            var clearBytes = Transform(protectedBytes, protect: false);
            try { return Encoding.UTF8.GetString(clearBytes); }
            finally { CryptographicOperations.ZeroMemory(clearBytes); }
        }
        finally { CryptographicOperations.ZeroMemory(protectedBytes); }
    }

    public void Set(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) { Delete(name); return; }
        Directory.CreateDirectory(SecretDirectory);
        var path = GetPath(name);
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var clearBytes = Encoding.UTF8.GetBytes(value);
        byte[]? protectedBytes = null;
        try
        {
            protectedBytes = Transform(clearBytes, protect: true);
            File.WriteAllBytes(temporaryPath, protectedBytes);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clearBytes);
            if (protectedBytes is not null) CryptographicOperations.ZeroMemory(protectedBytes);
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    public void Delete(string name)
    {
        var path = GetPath(name);
        if (File.Exists(path)) File.Delete(path);
    }

    private static string GetPath(string name)
    {
        _ = WindowsCredentialStore.Target(name); // Reuse the secret-name validation rules.
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
        return Path.Combine(SecretDirectory, hash + ".secret");
    }

    private static byte[] Transform(byte[] data, bool protect)
    {
        var inputPointer = Marshal.AllocHGlobal(data.Length);
        Marshal.Copy(data, 0, inputPointer, data.Length);
        try
        {
            var input = new DataBlob { Size = data.Length, Data = inputPointer };
            DataBlob output = default;
            var succeeded = protect
                ? CryptProtectData(ref input, "KEYCE CODE secret", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, ref output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, ref output);
            if (!succeeded) throw new Win32Exception(Marshal.GetLastWin32Error(), "Chiffrement DPAPI du secret impossible.");

            try
            {
                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, result.Length);
                return result;
            }
            finally
            {
                if (output.Data != IntPtr.Zero)
                {
                    var encryptedMemory = new byte[output.Size];
                    Marshal.Copy(output.Data, encryptedMemory, 0, encryptedMemory.Length);
                    CryptographicOperations.ZeroMemory(encryptedMemory);
                    LocalFree(output.Data);
                }
            }
        }
        finally { Marshal.FreeHGlobal(inputPointer); }
    }

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlob input, string description, IntPtr optionalEntropy,
        IntPtr reserved, IntPtr prompt, int flags, ref DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref DataBlob input, IntPtr description, IntPtr optionalEntropy,
        IntPtr reserved, IntPtr prompt, int flags, ref DataBlob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }
}

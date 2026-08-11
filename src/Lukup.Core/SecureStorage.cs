using System.Security.Cryptography;
using System.Text;

namespace Lukup.Core;

/// <summary>
/// Encrypts API keys with Windows DPAPI, scoped to the current user, and stores
/// them in %AppData%\Lukup\keys\{provider}.bin. DPAPI ties the ciphertext
/// to the Windows user account — it will not decrypt on another machine or user,
/// which is the correct behavior for this use case (no key sync needed).
/// </summary>
public static class SecureStorage
{
    private static string KeysDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Lukup", "keys");

    public static void SetKey(string providerName, string apiKey)
    {
        Directory.CreateDirectory(KeysDir);
        var plainBytes = Encoding.UTF8.GetBytes(apiKey);
        var encrypted = ProtectedData.Protect(plainBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(Path.Combine(KeysDir, $"{providerName}.bin"), encrypted);
    }

    public static string? GetKey(string providerName)
    {
        var path = Path.Combine(KeysDir, $"{providerName}.bin");
        if (!File.Exists(path)) return null;

        var encrypted = File.ReadAllBytes(path);
        var plainBytes = ProtectedData.Unprotect(encrypted, optionalEntropy: null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(plainBytes);
    }

    public static void DeleteKey(string providerName)
    {
        var path = Path.Combine(KeysDir, $"{providerName}.bin");
        if (File.Exists(path)) File.Delete(path);
    }
}

using Microsoft.Win32;

namespace Lukup.App;

/// <summary>
/// Registers Lukup to launch at sign-in via HKCU\...\CurrentVersion\Run.
///
/// The per-user Run key is used rather than the Startup folder or a scheduled
/// task: it needs no admin rights, no shortcut file to go stale, and Windows'
/// own Startup Apps settings page can disable it — so the user always has a way
/// out that doesn't involve this app.
/// </summary>
public static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Lukup";

    /// <summary>
    /// True when the running process is a real Lukup executable rather than the
    /// dotnet host.
    ///
    /// Under `dotnet run`, ProcessPath is dotnet.exe — registering that at
    /// startup would either launch the SDK with no arguments or resolve to
    /// nothing at all. Startup registration is therefore only meaningful for a
    /// published build, and the UI disables it otherwise instead of silently
    /// writing a broken entry.
    /// </summary>
    public static bool IsSupported
    {
        get
        {
            var path = Environment.ProcessPath;
            if (string.IsNullOrEmpty(path)) return false;
            var name = Path.GetFileNameWithoutExtension(path);
            return !string.Equals(name, "dotnet", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static bool IsEnabled()
    {
        if (!IsSupported) return false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string existing
                   && existing.Contains("Lukup", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Returns false if the registry write failed, so the caller can report it rather than assume success.</summary>
    public static bool SetEnabled(bool enabled)
    {
        if (!IsSupported) return false;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return false;

            if (enabled)
            {
                var path = Environment.ProcessPath!;
                // Quoted: the path routinely contains spaces (Program Files, or
                // a OneDrive-backed Desktop), and an unquoted Run value is split
                // on the first space.
                key.SetValue(ValueName, $"\"{path}\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}

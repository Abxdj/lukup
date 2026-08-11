using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Lukup.App;

/// <summary>
/// Applies dark mode to a window's title bar.
///
/// Windows does not theme the non-client area (title bar, caption buttons,
/// border) to match an app's own colours — a dark WPF window keeps a light title
/// bar unless it asks. This is the difference between the settings window
/// looking themed and looking half-finished.
/// </summary>
public static class WindowChrome
{
    // 20 on Windows 10 20H1 and later; 19 on earlier builds that support it at
    // all. Both are tried because the call silently fails on the wrong one.
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_PRE_20H1 = 19;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>
    /// Call from SourceInitialized or later — the window handle must exist.
    /// Applying it before the window is shown avoids a visible light-to-dark
    /// flash on open.
    /// </summary>
    public static void ApplyTitleBarTheme(Window window, bool dark)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int value = dark ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_PRE_20H1, ref value, sizeof(int));
    }
}

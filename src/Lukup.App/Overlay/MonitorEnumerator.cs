using System.Collections.Generic;
using System.Runtime.InteropServices;
using Rectangle = System.Drawing.Rectangle;

namespace Lukup.App.Overlay;

/// <summary>
/// One physical display: its bounds in true physical pixels (virtual-screen
/// coordinate space) and its DPI scale factor (1.0 = 100%, 1.5 = 150%).
/// </summary>
public sealed record MonitorInfo(Rectangle PhysicalBounds, double Scale);

/// <summary>
/// Monitor/virtual-screen geometry in PHYSICAL pixels.
///
/// Deliberately does NOT use System.Windows.Forms.SystemInformation.VirtualScreen,
/// which was the original source of the mixed-DPI capture bug — its values are
/// expressed in the primary monitor's scaled coordinate space, so on a setup
/// where monitor A is at 100% and monitor B at 150%, the reported bounds don't
/// match the actual pixel grid and the capture comes out misaligned.
///
/// GetSystemMetrics and EnumDisplayMonitors return true physical pixels
/// PROVIDED the process is PerMonitorV2 DPI-aware — see app.manifest. Without
/// that manifest these calls are silently virtualized too, so the manifest and
/// this class are a matched pair; don't remove one without the other.
/// </summary>
public static class MonitorEnumerator
{
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip,
        MonitorEnumProc lpfnEnum, IntPtr dwData);

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT lprcMonitor, IntPtr dwData);

    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    private const int MDT_EFFECTIVE_DPI = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    /// <summary>Full virtual desktop bounds across all monitors, in physical pixels.</summary>
    public static Rectangle GetVirtualScreenBounds()
    {
        return new Rectangle(
            GetSystemMetrics(SM_XVIRTUALSCREEN),
            GetSystemMetrics(SM_YVIRTUALSCREEN),
            GetSystemMetrics(SM_CXVIRTUALSCREEN),
            GetSystemMetrics(SM_CYVIRTUALSCREEN));
    }

    /// <summary>Every attached monitor, with physical bounds and its own DPI scale.</summary>
    public static List<MonitorInfo> GetMonitors()
    {
        var monitors = new List<MonitorInfo>();

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data) =>
        {
            double scale = 1.0;
            try
            {
                if (GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0)
                    scale = dpiX / 96.0;
            }
            catch (DllNotFoundException)
            {
                // Shcore.dll missing on very old Windows — fall back to 100%.
            }

            monitors.Add(new MonitorInfo(
                new Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top),
                scale));

            return true; // continue enumeration
        }, IntPtr.Zero);

        return monitors;
    }
}

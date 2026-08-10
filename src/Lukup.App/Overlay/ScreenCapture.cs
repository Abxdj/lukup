using System.Drawing;
using System.Drawing.Imaging;
using Rectangle = System.Drawing.Rectangle;

namespace Lukup.App.Overlay;

/// <summary>
/// Captures the full virtual screen (all monitors) into a single bitmap of
/// TRUE PHYSICAL PIXELS, once, at freeze time. That bitmap is cached and reused
/// for the whole selection session — never re-captured mid-session, or the crop
/// can end up working off stale/inconsistent pixels.
///
/// Correctness here depends on the process being PerMonitorV2 DPI-aware
/// (app.manifest). Without it, CopyFromScreen reads from a virtualized
/// coordinate space and mixed-DPI setups come out stretched/misaligned.
/// </summary>
public static class ScreenCapture
{
    /// <summary>
    /// Captures every monitor. Returns the composite bitmap plus the physical
    /// virtual-screen bounds it corresponds to — callers need the bounds to map
    /// screen coordinates into bitmap coordinates, because the virtual screen
    /// origin can be negative (e.g. a monitor positioned left of the primary).
    /// </summary>
    public static (Bitmap Composite, Rectangle VirtualBounds) CaptureVirtualScreen()
    {
        var bounds = MonitorEnumerator.GetVirtualScreenBounds();

        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
        }

        return (bitmap, bounds);
    }

    /// <summary>
    /// Extracts one monitor's slice from the composite, for that monitor's
    /// overlay window to display 1:1.
    /// </summary>
    public static Bitmap ExtractMonitorSlice(Bitmap composite, Rectangle virtualBounds, MonitorInfo monitor)
    {
        var sliceInBitmapCoords = new Rectangle(
            monitor.PhysicalBounds.X - virtualBounds.X,
            monitor.PhysicalBounds.Y - virtualBounds.Y,
            monitor.PhysicalBounds.Width,
            monitor.PhysicalBounds.Height);

        return CropToBounds(composite, sliceInBitmapCoords);
    }

    /// <summary>
    /// Crops to the given bounds, expressed in composite-bitmap coordinates.
    /// Clamped to the source so an edge-drag selection can't throw.
    /// </summary>
    public static Bitmap CropToBounds(Bitmap source, Rectangle boundsInBitmapCoords)
    {
        var clamped = Rectangle.Intersect(boundsInBitmapCoords, new Rectangle(0, 0, source.Width, source.Height));
        if (clamped.Width <= 0 || clamped.Height <= 0)
            throw new ArgumentException("Selection bounds do not overlap the captured screen.");

        return source.Clone(clamped, source.PixelFormat);
    }
}

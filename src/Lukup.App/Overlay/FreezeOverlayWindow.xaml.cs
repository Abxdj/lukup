using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Media.Imaging;

// UseWindowsForms puts System.Drawing in scope via implicit usings, so several
// type names exist in two namespaces at once. Alias the ones we use explicitly.
// System.IO is NOT in the implicit-usings set when UseWindowsForms is enabled,
// hence the explicit using above.
using Bitmap = System.Drawing.Bitmap;
using Rectangle = System.Drawing.Rectangle;      // GDI rect (int), NOT Shapes.Rectangle
using Point = System.Windows.Point;              // WPF point (double), NOT Drawing.Point

using Lukup.Core;

namespace Lukup.App.Overlay;

/// <summary>
/// Fullscreen freeze + lasso selection overlay for ONE monitor.
///
/// Why one window per monitor instead of a single spanning window: a WPF window
/// has a single DPI context at a time. On a mixed-DPI setup, one window spanning
/// a 100% and a 150% monitor renders correctly on one and wrong on the other —
/// that was the "stretched/misaligned" bug. Per-monitor windows each get their
/// own correct DPI, and each displays a bitmap slice that matches its physical
/// pixel dimensions exactly.
///
/// Coordinate systems in play (getting these confused is what broke it before):
///   - MonitorInfo.PhysicalBounds : physical pixels, virtual-screen space
///   - WPF mouse positions        : DIPs, window-relative
///   - Composite bitmap indices   : physical pixels, offset by virtual origin
/// Conversions all live in ToVirtualPhysical() below; do not scatter them.
///
/// Lifecycle contract:
///  1. Constructed hidden, ShowActivated=false, THEN shown. Avoids focus-steal.
///  2. Positioned + raised via SetWindowPos in physical px on SourceInitialized.
///  3. On completion/cancel: release mouse capture FIRST, then hide, then close.
/// </summary>
public partial class FreezeOverlayWindow : Window
{
    private readonly MonitorInfo _monitor;
    private readonly Rectangle _virtualBounds;

    private readonly Polyline _lassoPolyline = new()
    {
        Stroke = (System.Windows.Media.Brush)Application.Current.Resources["Accent"],
        StrokeThickness = 2,
        StrokeDashArray = new DoubleCollection { 4, 2 }
    };

    private bool _isDrawing;
    private Point _dragStart;
    private SelectionShape _shape;

    /// <summary>
    /// Raised with the completed selection: bounding boxes in both bitmap and
    /// virtual-screen coordinates, plus the drawn lasso path. The orchestrator
    /// owns the composite bitmap and does the actual crop.
    /// </summary>
    public event Action<SelectionResult>? SelectionCompleted;
    public event Action? SelectionCancelled;

    public FreezeOverlayWindow(Bitmap monitorSlice, MonitorInfo monitor, Rectangle virtualBounds,
                               SelectionShape shape = SelectionShape.Lasso)
    {
        InitializeComponent();

        _monitor = monitor;
        _virtualBounds = virtualBounds;
        _shape = shape;

        ShowActivated = false; // must be set before Show()

        ShapeHint.Text = shape switch
        {
            SelectionShape.Rectangle => "Rectangle  ·  Tab to change",
            SelectionShape.Ellipse => "Ellipse  ·  Tab to change",
            _ => "Lasso  ·  Tab to change"
        };

        // Converted to a frozen BitmapImage immediately and the GDI bitmap
        // released. Holding it would leak a full-screen 32bpp bitmap PER MONITOR
        // on every capture — the largest allocation in the app, and one that
        // recurs every time the hotkey is pressed.
        FrozenScreenImage.Source = BitmapToImageSource(monitorSlice);
        monitorSlice.Dispose();
        LassoCanvas.Children.Add(_lassoPolyline);

        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        MouseRightButtonDown += (_, _) => Cancel();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Cancel(); return; }

            // Tab cycles the shape without leaving the overlay. Chosen over a
            // modifier key because it must work mid-drag as well as before one.
            if (e.Key == Key.Tab)
            {
                _shape = _shape switch
                {
                    SelectionShape.Lasso => SelectionShape.Rectangle,
                    SelectionShape.Rectangle => SelectionShape.Ellipse,
                    _ => SelectionShape.Lasso
                };
                ShapeHint.Text = _shape switch
                {
                    SelectionShape.Rectangle => "Rectangle  ·  Tab to change",
                    SelectionShape.Ellipse => "Ellipse  ·  Tab to change",
                    _ => "Lasso  ·  Tab to change"
                };
                if (_isDrawing) RebuildShape(Mouse.GetPosition(LassoCanvas));
                e.Handled = true;
            }
        };

        SourceInitialized += (_, _) => PositionOnMonitor();
    }

    /// <summary>
    /// Places the window using PHYSICAL pixels via SetWindowPos, bypassing WPF's
    /// Left/Top/Width/Height (which are DIPs and would land in the wrong place on
    /// a non-100% monitor). Also asserts HWND_TOPMOST explicitly, rather than
    /// relying only on the XAML Topmost flag, because multi-monitor z-order
    /// history can otherwise put other topmost windows above this one.
    /// </summary>
    private void PositionOnMonitor()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST,
            _monitor.PhysicalBounds.X, _monitor.PhysicalBounds.Y,
            _monitor.PhysicalBounds.Width, _monitor.PhysicalBounds.Height,
            NativeMethods.SWP_SHOWWINDOW);
    }

    /// <summary>
    /// Window-relative DIPs -> virtual-screen physical pixels.
    /// The single place DPI scaling is applied. Everything downstream works in
    /// physical pixels.
    /// </summary>
    private System.Drawing.Point ToVirtualPhysical(Point dipPoint)
    {
        return new System.Drawing.Point(
            _monitor.PhysicalBounds.X + (int)Math.Round(dipPoint.X * _monitor.Scale),
            _monitor.PhysicalBounds.Y + (int)Math.Round(dipPoint.Y * _monitor.Scale));
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDrawing = true;
        _dragStart = e.GetPosition(LassoCanvas);
        _lassoPolyline.Points.Clear();
        _lassoPolyline.Points.Add(_dragStart);
        CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDrawing) return;
        var current = e.GetPosition(LassoCanvas);

        if (_shape == SelectionShape.Lasso)
            _lassoPolyline.Points.Add(current);   // freehand accumulates
        else
            RebuildShape(current);                 // fixed shapes redraw from the anchor
    }

    /// <summary>
    /// Regenerates the outline for a fixed shape as a point list.
    ///
    /// Emitting points (rather than switching to a Rectangle/Ellipse control)
    /// means every downstream consumer — bounding box, crop, tether drawing —
    /// keeps working unchanged regardless of which shape produced them.
    /// </summary>
    private void RebuildShape(Point current)
    {
        _lassoPolyline.Points.Clear();

        double x1 = Math.Min(_dragStart.X, current.X), x2 = Math.Max(_dragStart.X, current.X);
        double y1 = Math.Min(_dragStart.Y, current.Y), y2 = Math.Max(_dragStart.Y, current.Y);

        if (_shape == SelectionShape.Rectangle)
        {
            _lassoPolyline.Points.Add(new Point(x1, y1));
            _lassoPolyline.Points.Add(new Point(x2, y1));
            _lassoPolyline.Points.Add(new Point(x2, y2));
            _lassoPolyline.Points.Add(new Point(x1, y2));
            _lassoPolyline.Points.Add(new Point(x1, y1));
            return;
        }

        // Ellipse inscribed in the drag box, sampled densely enough that the
        // redrawn tether stroke stays smooth at any size.
        double cx = (x1 + x2) / 2, cy = (y1 + y2) / 2;
        double rx = (x2 - x1) / 2, ry = (y2 - y1) / 2;
        const int steps = 64;
        for (int i = 0; i <= steps; i++)
        {
            double t = 2 * Math.PI * i / steps;
            _lassoPolyline.Points.Add(new Point(cx + rx * Math.Cos(t), cy + ry * Math.Sin(t)));
        }
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDrawing) return;
        _isDrawing = false;

        // Release capture BEFORE anything else — see lifecycle contract.
        ReleaseMouseCapture();

        if (_lassoPolyline.Points.Count < 3)
        {
            Cancel(); // treat as an accidental click, not a real selection
            return;
        }

        // Convert every lasso point to virtual physical space, then take the
        // bounding box there. Converting the box instead of the points would
        // be equivalent here, but doing it per-point keeps this correct if a
        // future change makes the mapping non-linear (e.g. true mask support).
        var path = new List<System.Drawing.Point>(_lassoPolyline.Points.Count);
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (Point p in _lassoPolyline.Points)
        {
            var v = ToVirtualPhysical(p);
            path.Add(v);
            minX = Math.Min(minX, v.X); minY = Math.Min(minY, v.Y);
            maxX = Math.Max(maxX, v.X); maxY = Math.Max(maxY, v.Y);
        }

        var virtualScreenRect = new Rectangle(minX, minY, maxX - minX, maxY - minY);

        // A click with no drag still yields a well-formed outline for the fixed
        // shapes (5 identical corners), so point count alone no longer separates
        // a real selection from a stray click — check the area instead.
        if (virtualScreenRect.Width < 6 || virtualScreenRect.Height < 6)
        {
            Cancel();
            return;
        }
        var bitmapRect = new Rectangle(
            virtualScreenRect.X - _virtualBounds.X,
            virtualScreenRect.Y - _virtualBounds.Y,
            virtualScreenRect.Width,
            virtualScreenRect.Height);

        Teardown();
        SelectionCompleted?.Invoke(new SelectionResult(bitmapRect, virtualScreenRect, path));
    }

    private void Cancel()
    {
        ReleaseMouseCapture();
        Teardown();
        SelectionCancelled?.Invoke();
    }

    /// <summary>
    /// Ordered teardown: capture already released by callers -> hide -> drop
    /// topmost -> close. This ordering avoids the "desktop stops responding to
    /// clicks after dismiss" class of bug.
    /// </summary>
    public void Teardown()
    {
        if (IsMouseCaptured) ReleaseMouseCapture();
        Hide();
        Topmost = false;
        Close();
    }

    private static BitmapImage BitmapToImageSource(Bitmap bitmap)
    {
        using var memory = new MemoryStream();
        bitmap.Save(memory, System.Drawing.Imaging.ImageFormat.Png);
        memory.Position = 0;
        var bitmapImage = new BitmapImage();
        bitmapImage.BeginInit();
        bitmapImage.StreamSource = memory;
        bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
        bitmapImage.EndInit();
        bitmapImage.Freeze();
        return bitmapImage;
    }
}

internal static class NativeMethods
{
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);
}

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Lukup.App.Overlay;
using Rectangle = System.Drawing.Rectangle;
using DrawingPoint = System.Drawing.Point;
using Point = System.Windows.Point;

namespace Lukup.App.Popup;

/// <summary>
/// Redraws the lasso stroke over the LIVE desktop after the freeze lifts, and
/// draws a leader line from it to the popup.
///
/// This is the signature of the ink-annotation direction: without it, the answer
/// is a card floating in space with no indication of what it refers to once the
/// frozen screenshot is gone.
///
/// Two properties make this safe to leave on top of a working desktop:
///   - WS_EX_TRANSPARENT: clicks pass straight through to whatever is beneath,
///     so this never intercepts input meant for another app.
///   - WS_EX_NOACTIVATE: it never takes focus, so it can't disturb the app the
///     user goes back to.
/// Both are set in code after the handle exists; the XAML IsHitTestVisible=False
/// only covers WPF-internal hit testing, not the Win32 layer.
/// </summary>
public partial class TetherWindow : Window
{
    private readonly IReadOnlyList<DrawingPoint> _lassoPath;
    private readonly Rectangle _selectionRect;
    private readonly Rectangle _popupRect;
    private readonly MonitorInfo _monitor;

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TOOLWINDOW = 0x80;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    public TetherWindow(IReadOnlyList<DrawingPoint> lassoPath, Rectangle selectionRect,
                        Rectangle popupRect, MonitorInfo monitor)
    {
        InitializeComponent();

        _lassoPath = lassoPath;
        _selectionRect = selectionRect;
        _popupRect = popupRect;
        _monitor = monitor;

        ShowActivated = false;
        SourceInitialized += (_, _) => { MakeClickThrough(); PositionAndDraw(); };
    }

    private void MakeClickThrough()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
    }

    /// <summary>
    /// Covers the whole monitor so both the stroke and the leader line fit,
    /// then converts every physical-pixel coordinate into window-local DIPs.
    /// </summary>
    private void PositionAndDraw()
    {
        var b = _monitor.PhysicalBounds;
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, b.X, b.Y, b.Width, b.Height,
            NativeMethods.SWP_SHOWWINDOW);

        var accent = (Brush)Application.Current.Resources["Accent"];

        var stroke = new Polyline
        {
            Stroke = accent,
            StrokeThickness = 2,
            StrokeDashArray = new DoubleCollection { 4, 2 },
            StrokeLineJoin = PenLineJoin.Round,
            Opacity = 0.9
        };
        foreach (var p in _lassoPath) stroke.Points.Add(ToLocalDip(p));
        InkCanvas.Children.Add(stroke);

        // Leader line: from the selection's vertical centre on the side facing
        // the popup, straight across to the popup's near edge.
        bool popupIsRight = _popupRect.X > _selectionRect.X;
        int fromX = popupIsRight ? _selectionRect.Right : _selectionRect.Left;
        int toX = popupIsRight ? _popupRect.Left : _popupRect.Right;
        int fromY = _selectionRect.Top + _selectionRect.Height / 2;
        int toY = _popupRect.Top + _popupRect.Height / 2;

        var start = ToLocalDip(new DrawingPoint(fromX, fromY));
        var end = ToLocalDip(new DrawingPoint(toX, toY));

        InkCanvas.Children.Add(new Line
        {
            X1 = start.X, Y1 = start.Y, X2 = end.X, Y2 = end.Y,
            Stroke = accent, StrokeThickness = 2, Opacity = 0.9
        });

        InkCanvas.Children.Add(new Ellipse
        {
            Width = 7, Height = 7, Fill = accent,
            Margin = new Thickness(start.X - 3.5, start.Y - 3.5, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            VerticalAlignment = System.Windows.VerticalAlignment.Top
        });
    }

    /// <summary>Virtual-screen physical px -> this window's local DIPs.</summary>
    private Point ToLocalDip(DrawingPoint p) => new(
        (p.X - _monitor.PhysicalBounds.X) / _monitor.Scale,
        (p.Y - _monitor.PhysicalBounds.Y) / _monitor.Scale);
}

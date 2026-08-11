using System;
using System.Collections.Generic;
using System.Linq;
using Lukup.App.Overlay;
using Rectangle = System.Drawing.Rectangle;

namespace Lukup.App.Popup;

/// <summary>
/// Where the popup goes, in physical pixels.
///
/// Extracted from the popup itself because the tether line has to be drawn from
/// the selection to the popup's edge — both need the same answer, and computing
/// it twice would let them drift apart.
/// </summary>
public static class PopupPlacement
{
    public const int PopupWidthDip = 340;
    public const int EstimatedHeightDip = 150;

    public sealed record Placement(Rectangle PhysicalRect, MonitorInfo Monitor, bool IsLeftOfSelection);

    public static Placement? Compute(Rectangle selectionScreenRect)
    {
        var monitors = MonitorEnumerator.GetMonitors();
        var host = monitors.FirstOrDefault(m => m.PhysicalBounds.IntersectsWith(selectionScreenRect))
                   ?? monitors.FirstOrDefault();
        if (host == null) return null;

        var bounds = host.PhysicalBounds;
        int widthPx = (int)System.Math.Round(PopupWidthDip * host.Scale);
        int heightPx = (int)System.Math.Round(EstimatedHeightDip * host.Scale);
        // Deliberately generous. The leader line is the signature of this UI,
        // and at a 16px gap it has no room to draw — the card reads as flush
        // against the selection and the tether disappears. 44 DIPs gives the
        // line enough length to be legible as a connection.
        int margin = (int)System.Math.Round(44 * host.Scale);
        // Screen-edge padding is a different concern from the tether gap and
        // should stay small — a 44px inset from the screen edge just wastes space.
        int edgePad = (int)System.Math.Round(12 * host.Scale);

        bool flipped = false;
        int left = selectionScreenRect.Right + margin;
        if (left + widthPx > bounds.Right)
        {
            left = selectionScreenRect.Left - widthPx - margin;
            flipped = true;
        }
        if (left < bounds.Left)
        {
            left = bounds.Left + edgePad;
            flipped = false;
        }

        // Vertically centre on the selection rather than top-aligning — the
        // tether reads as a leader line from the middle of the circled region,
        // which is where the eye already is.
        int top = selectionScreenRect.Top + (selectionScreenRect.Height / 2) - (heightPx / 2);
        if (top + heightPx > bounds.Bottom) top = bounds.Bottom - heightPx - edgePad;
        if (top < bounds.Top) top = bounds.Top + edgePad;

        return new Placement(new Rectangle(left, top, widthPx, heightPx), host, flipped);
    }
}

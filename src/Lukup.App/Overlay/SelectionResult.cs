using System.Collections.Generic;
using Rectangle = System.Drawing.Rectangle;
using DrawingPoint = System.Drawing.Point;

namespace Lukup.App.Overlay;

/// <summary>
/// Everything a completed lasso produces. All coordinates are PHYSICAL pixels.
///
/// The lasso path itself is carried, not just its bounding box, because the ink
/// annotation UI redraws the actual stroke over the live desktop after the
/// freeze lifts — a rectangle would lose the shape the user drew.
/// </summary>
/// <param name="BitmapRect">Bounding box in composite-bitmap coordinates (for cropping).</param>
/// <param name="ScreenRect">Bounding box in virtual-screen coordinates (for anchoring).</param>
/// <param name="LassoPath">The drawn stroke, in virtual-screen coordinates.</param>
public sealed record SelectionResult(
    Rectangle BitmapRect,
    Rectangle ScreenRect,
    IReadOnlyList<DrawingPoint> LassoPath);

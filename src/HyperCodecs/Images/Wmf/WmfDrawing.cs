// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>Applies supported WMF drawing records.</summary>
internal static class WmfDrawing
{
    /// <summary>Consumes drawing operations and current-position changes.</summary>
    /// <param name="type">The identified record type.</param>
    /// <param name="data">The record payload.</param>
    /// <param name="context">The active playback state.</param>
    /// <param name="canvas">The raster and drawing work budget.</param>
    /// <param name="cancellationToken">Cancels parsing and playback.</param>
    /// <returns>Whether the record was recognized and applied.</returns>
    internal static bool TryApply(WmfRecordType type, scoped ReadOnlySpan<byte> data, ref WmfContext context, scoped ref WmfCanvas canvas, CancellationToken cancellationToken)
    {
        switch (type)
        {
            case WmfRecordType.MoveTo:
            {
                context = context with { Current = WmfParameters.ReadReversedPoint(data) };
                return true;
            }

            case WmfRecordType.LineTo:
            {
                var end = WmfParameters.ReadReversedPoint(data);
                WmfLine.Draw(ref canvas, context.Clip, context.Mapping.Map(context.Current), context.Mapping.Map(end), context.Pen);
                context = context with { Current = end };
                return true;
            }

            case WmfRecordType.Rectangle:
            {
                WmfShapes.Rectangle(ref canvas, in context, context.Mapping.Map(WmfParameters.ReadRectangle(data)));
                return true;
            }

            case WmfRecordType.Ellipse:
            {
                WmfShapes.Ellipse(ref canvas, in context, context.Mapping.Map(WmfParameters.ReadRectangle(data)));
                return true;
            }

            case WmfRecordType.Polygon or WmfRecordType.Polyline:
            {
                WmfPolygon.Draw(ref canvas, in context, data, closed: type == WmfRecordType.Polygon);
                return true;
            }

            case WmfRecordType.SetPixel:
            {
                SetPixel(ref canvas, in context, data);
                return true;
            }

            case WmfRecordType.StretchDeviceIndependentBitmap:
            {
                WmfStretchDeviceIndependentBitmap.Draw(ref canvas, in context, data, cancellationToken);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Paints one mapped pixel if it lies within the device clipping rectangle.</summary>
    /// <param name="canvas">The raster and drawing work budget.</param>
    /// <param name="context">The active playback state.</param>
    /// <param name="data">The pixel record payload.</param>
    private static void SetPixel(scoped ref WmfCanvas canvas, in WmfContext context, scoped ReadOnlySpan<byte> data)
    {
        var point = context.Mapping.Map(WmfParameters.ReadPixelPoint(data));
        var clip = context.Clip;
        if (point.X < clip.Left || point.X >= clip.Right || point.Y < clip.Top || point.Y >= clip.Bottom)
        {
            return;
        }

        canvas.Spend(1);
        canvas.SetPixel(point.X, point.Y, WmfParameters.ReadColor(data));
    }
}
